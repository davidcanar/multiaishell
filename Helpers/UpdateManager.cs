using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Reflection;
using System.Text.Json;

namespace MultiAI.Helpers;

/// <summary>Details of a newer GitHub release that can be applied.</summary>
public class UpdateInfo
{
    public required Version Version { get; init; }

    /// <summary>The release tag, e.g. v0.0.9-beta.1, for display.</summary>
    public string TagName { get; init; } = "";

    /// <summary>Version for UI text, including the prerelease suffix.</summary>
    public string DisplayVersion => string.IsNullOrWhiteSpace(TagName)
        ? Version.ToString(3)
        : TagName.TrimStart('v', 'V');

    public string ReleaseName { get; init; } = "";
    public string Notes { get; init; } = "";
    public string ReleaseUrl { get; init; } = "";
    public string AssetUrl { get; init; } = "";
    public long AssetSizeBytes { get; init; }
}

/// <summary>
/// Checks GitHub for a newer release, downloads its portable zip and swaps the
/// running executable for the new one. The swap itself is done by a PowerShell
/// helper that waits for this process to exit, so it works no matter how the
/// app was deployed (portable folder or the Inno Setup installer).
/// </summary>
public static class UpdateManager
{
    private const string RepoOwner = "davidcanar";
    private const string RepoName = "multiaishell";

    public static Version CurrentVersion { get; } =
        Assembly.GetExecutingAssembly().GetName().Version ?? new Version(0, 0, 0);

    /// <summary>
    /// Prerelease suffix of this build from its informational version
    /// (0.0.9-beta.1+commit → "beta.1"), or null for a stable build. This
    /// survives manual installs, unlike the tag recorded by the updater.
    /// </summary>
    private static readonly string? CurrentPrerelease = ReadCurrentPrerelease();

    /// <summary>Version for UI text, including this build's prerelease suffix.</summary>
    public static string CurrentVersionText => CurrentPrerelease == null
        ? CurrentVersion.ToString(3)
        : $"{CurrentVersion.ToString(3)}-{CurrentPrerelease}";

    private static string? ReadCurrentPrerelease()
    {
        string? informational = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrEmpty(informational))
            return null;

        int plus = informational.IndexOf('+');
        if (plus >= 0) informational = informational[..plus];

        int dash = informational.IndexOf('-');
        return dash >= 0 && dash + 1 < informational.Length
            ? informational[(dash + 1)..]
            : null;
    }

    /// <summary>Scratch folder under %TEMP% for the downloaded zip and staged files.</summary>
    public static string TempDir => Path.Combine(Path.GetTempPath(), "MultiAIUpdate");

    private static readonly HttpClient Http = CreateHttpClient();

    /// <summary>
    /// Human-readable reason the last check could not complete (offline, rate
    /// limited, bad response), or null when the check succeeded (including
    /// "already up to date"). The settings dialog uses this to avoid claiming
    /// "up to date" after a failed check.
    /// </summary>
    public static string? LastCheckError { get; private set; }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // GitHub rejects API requests without a User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MultiAI-Shell/{CurrentVersion.ToString(3)}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>
    /// Asks GitHub for the latest release on the configured channel. Returns
    /// null when offline, rate limited, malformed, already up to date, or when
    /// the release has no portable zip we can apply.
    /// </summary>
    public static Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default) =>
        CheckForUpdateAsync(AppSettings.Current.UpdateChannel, ct);

    /// <summary>Checks a specific channel: "stable" (releases/latest) or "prerelease" (all releases).</summary>
    public static async Task<UpdateInfo?> CheckForUpdateAsync(string channel, CancellationToken ct = default)
    {
        LastCheckError = null;
        try
        {
            return string.Equals(channel, "prerelease", StringComparison.OrdinalIgnoreCase)
                ? await CheckPrereleaseAsync(ct)
                : await CheckStableAsync(ct);
        }
        catch (Exception ex)
        {
            App.Log($"Update check failed: {ex.Message}");
            LastCheckError = ex.Message;
            return null;
        }
    }

    private static async Task<UpdateInfo?> CheckStableAsync(CancellationToken ct)
    {
        using var response = await Http.GetAsync(
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest", ct);
        if (!response.IsSuccessStatusCode)
        {
            LastCheckError = $"GitHub returned {(int)response.StatusCode}.";
            App.Log($"Update check: GitHub returned {(int)response.StatusCode}");
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

        string tag = json.RootElement.TryGetProperty("tag_name", out var tagElement)
            ? tagElement.GetString() ?? ""
            : "";
        if (!TryParseTag(tag, out var latest, out string? prerelease))
        {
            LastCheckError = "Unexpected response from GitHub.";
            App.Log("Update check: no usable tag_name in latest release");
            return null;
        }

        if (!IsNewerThanInstalled(latest, prerelease))
        {
            App.Log($"Update check: up to date (current v{CurrentVersion.ToString(3)}, latest {tag})");
            return null;
        }

        var asset = FindZipAsset(json.RootElement);
        if (asset == null)
        {
            LastCheckError = "The newer release has no portable Windows build yet.";
            App.Log($"Update check: release {tag} has no portable zip asset");
            return null;
        }

        App.Log($"Update check: {tag} available (current v{CurrentVersion.ToString(3)})");
        return BuildInfo(json.RootElement, latest, tag, asset.Value);
    }

    /// <summary>
    /// Newest release on the prerelease channel: walks the recent releases
    /// (GitHub returns them newest first, drafts excluded) and takes the first
    /// that is newer than this build and not the tag we last installed.
    /// </summary>
    private static async Task<UpdateInfo?> CheckPrereleaseAsync(CancellationToken ct)
    {
        using var response = await Http.GetAsync(
            $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=15", ct);
        if (!response.IsSuccessStatusCode)
        {
            LastCheckError = $"GitHub returned {(int)response.StatusCode}.";
            App.Log($"Update check: GitHub returned {(int)response.StatusCode}");
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        if (json.RootElement.ValueKind != JsonValueKind.Array)
        {
            LastCheckError = "Unexpected response from GitHub.";
            return null;
        }

        foreach (var release in json.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True)
                continue;

            string tag = release.TryGetProperty("tag_name", out var tagElement)
                ? tagElement.GetString() ?? ""
                : "";
            if (!TryParseTag(tag, out var version, out string? prerelease))
                continue;

            // Semver comparison against the installed build (including its own
            // prerelease suffix from the assembly informational version):
            // stable > its own prereleases, so an rc of the current version is
            // never offered as an "update" to the stable release (and older
            // rcs are skipped). The exact installed tag compares equal.
            if (!IsNewerThanInstalled(version, prerelease))
                continue;

            var asset = FindZipAsset(release);
            if (asset == null)
                continue;

            App.Log($"Update check: prerelease {tag} available");
            return BuildInfo(release, version, tag, asset.Value);
        }

        App.Log("Update check: no newer prerelease found");
        return null;
    }

    /// <summary>
    /// True when the release (core version + optional prerelease suffix) is
    /// newer than this build, using SemVer ordering for the suffix. The
    /// installed prerelease comes from this assembly's informational version,
    /// so a stale updater tag cannot hide or invent an update.
    /// </summary>
    private static bool IsNewerThanInstalled(Version core, string? prerelease) =>
        CompareVersions(core, prerelease, CurrentVersion, CurrentPrerelease) > 0;

    /// <summary>
    /// Release tags carry three components, while the assembly version carries
    /// four (0.0.8.0). Normalizing both to three components makes them
    /// comparable and lets the prerelease suffix decide same-core ordering.
    /// </summary>
    private static Version NormalizeCore(Version version) =>
        new(version.Major, version.Minor, Math.Max(version.Build, 0));

    private static int CompareVersions(Version a, string? preA, Version b, string? preB)
    {
        int core = NormalizeCore(a).CompareTo(NormalizeCore(b));
        if (core != 0) return core;

        // Same core: a release (no suffix) sorts after any of its prereleases.
        if (preA == null && preB == null) return 0;
        if (preA == null) return 1;
        if (preB == null) return -1;
        return ComparePrerelease(preA, preB);
    }

    /// <summary>SemVer prerelease ordering: numeric identifiers sort first and numerically.</summary>
    private static int ComparePrerelease(string a, string b)
    {
        string[] left = a.Split('.');
        string[] right = b.Split('.');
        int count = Math.Max(left.Length, right.Length);
        for (int i = 0; i < count; i++)
        {
            if (i >= left.Length) return -1;
            if (i >= right.Length) return 1;

            bool leftNumeric = long.TryParse(left[i], out long leftValue);
            bool rightNumeric = long.TryParse(right[i], out long rightValue);
            int cmp = leftNumeric && rightNumeric ? leftValue.CompareTo(rightValue)
                : leftNumeric ? -1
                : rightNumeric ? 1
                : string.Compare(left[i], right[i], StringComparison.OrdinalIgnoreCase);
            if (cmp != 0) return cmp;
        }
        return 0;
    }

    private static UpdateInfo BuildInfo(JsonElement release, Version version, string tag,
        (string url, long size) asset) => new()
    {
        Version = version,
        TagName = tag,
        ReleaseName = release.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
            ? name.GetString() ?? ""
            : $"Version {tag.TrimStart('v', 'V')}",
        Notes = release.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
            ? body.GetString() ?? ""
            : "",
        ReleaseUrl = release.TryGetProperty("html_url", out var url)
            ? url.GetString() ?? ""
            : $"https://github.com/{RepoOwner}/{RepoName}/releases",
        AssetUrl = asset.url,
        AssetSizeBytes = asset.size,
    };

    /// <summary>
    /// Picks the portable zip from the release assets; prefers the win-x64 zip
    /// over any other zip that might be attached.
    /// </summary>
    private static (string url, long size)? FindZipAsset(JsonElement release)
    {
        (string url, long size)? fallback = null;
        if (!release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        foreach (var asset in assets.EnumerateArray())
        {
            string name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            string url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
            long size = asset.TryGetProperty("size", out var s) && s.ValueKind == JsonValueKind.Number
                ? s.GetInt64() : 0;
            if (url.Length == 0)
                continue;

            if (name.Contains("win-x64.zip", StringComparison.OrdinalIgnoreCase))
                return (url, size);
            if (fallback == null && name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                fallback = (url, size);
        }
        return fallback;
    }

    /// <summary>
    /// Splits a release tag into its core version and optional prerelease
    /// suffix. Tags look like v0.0.5 or v0.0.5-beta.1.
    /// </summary>
    private static bool TryParseTag(string? tag, out Version core, out string? prerelease)
    {
        core = new Version();
        prerelease = null;
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        string trimmed = tag.Trim().TrimStart('v', 'V');
        int dash = trimmed.IndexOf('-');
        string corePart = dash >= 0 ? trimmed[..dash] : trimmed;
        if (dash >= 0 && dash + 1 < trimmed.Length)
            prerelease = trimmed[(dash + 1)..];

        return Version.TryParse(corePart, out core!);
    }

    /// <summary>
    /// Downloads the release zip to <see cref="TempDir"/>, reporting percent
    /// (0-100) through <paramref name="progress"/>. Returns the zip path.
    /// </summary>
    public static async Task<string> DownloadUpdateAsync(UpdateInfo info,
        IProgress<double> progress, CancellationToken ct)
    {
        Directory.CreateDirectory(TempDir);
        string zipPath = Path.Combine(TempDir, $"MultiAI-{info.Version.ToString(3)}.zip");

        using var response = await Http.GetAsync(info.AssetUrl, HttpCompletionOption.ResponseHeadersRead, ct);
        response.EnsureSuccessStatusCode();

        long? total = response.Content.Headers.ContentLength;
        await using var httpStream = await response.Content.ReadAsStreamAsync(ct);
        await using var file = new FileStream(zipPath, FileMode.Create, FileAccess.Write,
            FileShare.None, 81920, useAsync: true);

        var buffer = new byte[81920];
        long downloaded = 0;
        double lastReported = 0;
        int read;
        while ((read = await httpStream.ReadAsync(buffer, ct)) > 0)
        {
            await file.WriteAsync(buffer.AsMemory(0, read), ct);
            downloaded += read;
            if (total > 0)
            {
                double percent = Math.Min(100.0, 100.0 * downloaded / total.Value);
                if (percent - lastReported >= 1)
                {
                    lastReported = percent;
                    progress.Report(percent);
                }
            }
        }
        progress.Report(100);
        return zipPath;
    }

    /// <summary>
    /// Extracts the downloaded zip, arms the swap-and-restart script and returns
    /// true when the caller should shut the app down. The script waits for this
    /// process to exit, copies the staged files over the install folder and
    /// starts the new version. Returns false when anything went wrong before the
    /// app must close (e.g. the user declined the UAC prompt on a protected
    /// install folder) — the download stays in <see cref="TempDir"/>.
    /// </summary>
    public static bool ApplyUpdateAndRestart(string zipPath, UpdateInfo info)
    {
        try
        {
            string? exePath = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exePath))
            {
                App.Log("Apply update failed: process path unknown");
                return false;
            }

            string stagingDir = Path.Combine(TempDir, "staged");
            if (Directory.Exists(stagingDir))
                Directory.Delete(stagingDir, recursive: true);
            ZipFile.ExtractToDirectory(zipPath, stagingDir, overwriteFiles: true);

            // If the zip wraps everything in one folder level, lift the contents up
            // so the swap script can copy the staging dir straight onto the app dir.
            string[] entries = Directory.GetFileSystemEntries(stagingDir);
            if (entries.Length == 1 && Directory.Exists(entries[0]))
            {
                string inner = entries[0];
                foreach (string child in Directory.GetFileSystemEntries(inner))
                    Directory.Move(child, Path.Combine(stagingDir, Path.GetFileName(child)));
                Directory.Delete(inner, recursive: true);
            }

            if (!File.Exists(Path.Combine(stagingDir, "MultiAI.exe")))
            {
                App.Log("Apply update failed: MultiAI.exe missing from the release zip");
                return false;
            }

            string scriptPath = Path.Combine(TempDir, "apply-update.ps1");
            File.WriteAllText(scriptPath, BuildUpdateScript());

            // An installer copy lives in Program Files where this process cannot
            // write; route the swap through an elevated helper (UAC prompt) there.
            bool needsElevation = !IsDirectoryWritable(Path.GetDirectoryName(exePath)!);

            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                Arguments = $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden " +
                             $"-File \"{scriptPath}\" " +
                             $"-ExePath \"{exePath}\" " +
                             $"-StagingDir \"{stagingDir}\" " +
                             $"-TempDir \"{TempDir}\" " +
                             $"-OldPid {Environment.ProcessId}"
            };
            if (needsElevation)
                psi.Verb = "runas";

            try
            {
                using var process = Process.Start(psi);
                if (process == null)
                {
                    App.Log("Apply update failed: could not launch the update script");
                    return false;
                }
            }
            catch (Exception ex) // user declined the UAC prompt, or launch refused
            {
                App.Log($"Apply update failed: {ex.Message}");
                return false;
            }

            App.Log($"Update to v{info.Version.ToString(3)} armed; restarting");
            return true;
        }
        catch (Exception ex)
        {
            App.Log($"Apply update failed: {ex.Message}");
            return false;
        }
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, ".multiai-update-probe");
            File.WriteAllText(probe, "");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Removes leftovers from a previous (failed or finished) update.</summary>
    public static void CleanupStaleTemp()
    {
        try
        {
            if (Directory.Exists(TempDir))
                Directory.Delete(TempDir, recursive: true);
        }
        catch { }

        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath + ".old"))
                File.Delete(exePath + ".old");
        }
        catch { }
    }

    private static string BuildUpdateScript() => """
param(
    [Parameter(Mandatory = $true)][string]$ExePath,
    [Parameter(Mandatory = $true)][string]$StagingDir,
    [Parameter(Mandatory = $true)][string]$TempDir,
    [int]$OldPid = 0
)
$ErrorActionPreference = 'Stop'

# Wait for this MultiAI instance to exit (up to 30 s) so the exe is unlocked.
if ($OldPid -gt 0) {
    for ($i = 0; $i -lt 60; $i++) {
        if (-not (Get-Process -Id $OldPid -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Milliseconds 500
    }
} else {
    Start-Sleep -Seconds 2
}

$backup = "$ExePath.old"
$backupMade = $false
try {
    if (Test-Path $backup) { Remove-Item $backup -Force }
    if (Test-Path $ExePath) { Move-Item $ExePath $backup -Force; $backupMade = $true }

    # Copy every staged file over the install folder; a single-file publish
    # ships just MultiAI.exe, any other payload files come along as-is.
    Copy-Item (Join-Path $StagingDir '*') (Split-Path $ExePath) -Recurse -Force

    Start-Process -FilePath $ExePath
    Start-Sleep -Seconds 2
    Remove-Item $backup -Force -ErrorAction SilentlyContinue
} catch {
    if ($backupMade -and -not (Test-Path $ExePath)) {
        Move-Item $backup $ExePath -Force -ErrorAction SilentlyContinue
    }
    exit 1
}

# Best effort: the temp dir holds the zip, the staged copy and this script.
Remove-Item $TempDir -Recurse -Force -ErrorAction SilentlyContinue
""";
}
