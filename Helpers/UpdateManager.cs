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

    /// <summary>Scratch folder under %TEMP% for the downloaded zip and staged files.</summary>
    public static string TempDir => Path.Combine(Path.GetTempPath(), "MultiAIUpdate");

    private static readonly HttpClient Http = CreateHttpClient();

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        // GitHub rejects API requests without a User-Agent.
        client.DefaultRequestHeaders.UserAgent.ParseAdd($"MultiAI-Shell/{CurrentVersion.ToString(3)}");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return client;
    }

    /// <summary>
    /// Asks GitHub for the latest release. Returns null when offline, rate
    /// limited, malformed, already up to date, or when the release has no
    /// portable zip we can apply.
    /// </summary>
    public static async Task<UpdateInfo?> CheckForUpdateAsync(CancellationToken ct = default)
    {
        try
        {
            using var response = await Http.GetAsync(
                $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases/latest", ct);
            if (!response.IsSuccessStatusCode)
            {
                App.Log($"Update check: GitHub returned {(int)response.StatusCode}");
                return null;
            }

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);

            if (!json.RootElement.TryGetProperty("tag_name", out var tagElement) ||
                !TryParseVersion(tagElement.GetString(), out var latest))
            {
                App.Log("Update check: no usable tag_name in latest release");
                return null;
            }

            if (latest <= CurrentVersion)
            {
                App.Log($"Update check: up to date (current v{CurrentVersion.ToString(3)}, latest v{latest.ToString(3)})");
                return null;
            }

            var asset = FindZipAsset(json.RootElement);
            if (asset == null)
            {
                App.Log($"Update check: release v{latest.ToString(3)} has no portable zip asset");
                return null;
            }

            App.Log($"Update check: v{latest.ToString(3)} available (current v{CurrentVersion.ToString(3)})");
            return new UpdateInfo
            {
                Version = latest,
                ReleaseName = json.RootElement.TryGetProperty("name", out var name) && name.ValueKind == JsonValueKind.String
                    ? name.GetString() ?? ""
                    : $"Version {latest.ToString(3)}",
                Notes = json.RootElement.TryGetProperty("body", out var body) && body.ValueKind == JsonValueKind.String
                    ? body.GetString() ?? ""
                    : "",
                ReleaseUrl = json.RootElement.TryGetProperty("html_url", out var url)
                    ? url.GetString() ?? ""
                    : $"https://github.com/{RepoOwner}/{RepoName}/releases",
                AssetUrl = asset.Value.url,
                AssetSizeBytes = asset.Value.size,
            };
        }
        catch (Exception ex)
        {
            App.Log($"Update check failed: {ex.Message}");
            return null;
        }
    }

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

    private static bool TryParseVersion(string? tag, out Version version)
    {
        version = new Version();
        if (string.IsNullOrWhiteSpace(tag))
            return false;

        // Tags look like v0.0.5; tolerate build suffixes like v0.0.5-beta.1.
        string core = tag.Trim().TrimStart('v', 'V').Split('-')[0];
        return Version.TryParse(core, out version!);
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
