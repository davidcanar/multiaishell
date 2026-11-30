using System.IO;
using System.IO.Compression;
using System.Text.Json;

namespace MultiAI.Helpers;

/// <summary>Outcome of importing a configuration archive.</summary>
/// <param name="Written">Number of config files written or attempted (the failed one counts).</param>
/// <param name="Reverted">Number of files restored from the pre-import backup.</param>
/// <param name="Total">Number of files the import would have written.</param>
/// <param name="Error">The write error, or null when every file was restored.</param>
public sealed record ConfigImportResult(int Written, int Reverted, int Total, Exception? Error)
{
    public bool Failed => Error != null;

    /// <summary>True when at least one target could not be rolled back.</summary>
    public bool FilesMayHaveChanged => Failed && Reverted < Total;
}

/// <summary>
/// Exports every JSON config file in the config directory to a zip and imports
/// them back. Dictation model weights are deliberately not included: they are
/// ~460 MB of machine-specific binaries and re-download on demand.
/// </summary>
public static class ConfigExport
{
    /// <summary>Known config files, exported when present.</summary>
    private static readonly string[] KnownFiles =
    {
        "settings.json",
        "layout.json",
        "paths.json",
        "recent-paths.json",
        "agents.json",
        "dictation.json"
    };

    /// <summary>Writes a zip with all known config files. Returns the number of files zipped.</summary>
    public static int Export(string zipPath)
    {
        // Refuse to overwrite a live config file: the save dialog lets the
        // user type any name, and deleting settings.json would lose it.
        string fullZip = Path.GetFullPath(zipPath);
        foreach (string name in KnownFiles)
        {
            string configFile = Path.GetFullPath(
                Path.Combine(AppSettings.ConfigDirectory, name));
            if (string.Equals(fullZip, configFile, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    "Choose a different archive name: this is a live configuration file.");
            }
        }

        if (File.Exists(zipPath)) File.Delete(zipPath);

        int count = 0;
        using (var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            foreach (string name in KnownFiles)
            {
                string path = Path.Combine(AppSettings.ConfigDirectory, name);
                if (File.Exists(path))
                {
                    zip.CreateEntryFromFile(path, name, CompressionLevel.Optimal);
                    count++;
                }
            }
        }
        return count;
    }

    /// <summary>
    /// Reads and validates the known config files in an archive without writing
    /// anything. Throws when the file is not a zip or one of the known entries
    /// is not valid JSON. Returns 0 when the archive has no recognized config.
    /// </summary>
    public static int CountImportable(string zipPath) => ReadEntries(zipPath).Count;

    /// <summary>
    /// Reads and validates every known entry before writing any file, snapshots
    /// the current files, then overwrites the matching config files. On a write
    /// failure the snapshot is restored and the result reports how many files
    /// could not be rolled back. Archive paths can never escape the config
    /// folder: only the bare file name is used and only known names accepted.
    /// </summary>
    public static ConfigImportResult Import(string zipPath)
    {
        // ReadEntries throws before any write, so a corrupt archive (or one
        // whose JSON is malformed) leaves the existing config untouched.
        var entries = ReadEntries(zipPath);

        string configDir = AppSettings.ConfigDirectory;
        CleanupStaleStaging(configDir);
        string stagingDir = Path.Combine(configDir,
            ".import-staging-" + Guid.NewGuid().ToString("N"));

        // Snapshot every target and stage the new contents before touching
        // any live file. A crash while staging leaves the configuration
        // untouched; a crash while swapping can only mix complete files.
        var backups = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        var staged = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            Directory.CreateDirectory(stagingDir);
            foreach (var (name, text) in entries)
            {
                string target = Path.Combine(configDir, name);
                backups[name] = File.Exists(target) ? File.ReadAllText(target) : null;

                string stagedPath = Path.Combine(stagingDir, name);
                File.WriteAllText(stagedPath, text);
                staged[name] = stagedPath;
            }
        }
        catch
        {
            // Nothing in the config folder was changed yet.
            TryDeleteDirectory(stagingDir);
            throw;
        }

        // Swapping a staged file into place is atomic per file; only the
        // files that were attempted are rolled back if a swap fails.
        int written = 0;
        var touched = new List<string>();
        try
        {
            foreach (var (name, _) in entries)
            {
                written++;
                touched.Add(name);
                File.Move(staged[name], Path.Combine(configDir, name), overwrite: true);
            }
            return new ConfigImportResult(entries.Count, 0, entries.Count, null);
        }
        catch (Exception ex)
        {
            int reverted = 0;
            foreach (string name in touched)
            {
                try
                {
                    string target = Path.Combine(configDir, name);
                    if (backups[name] is { } previous)
                    {
                        // Restore through a staged file too: a crash while
                        // writing the backup must not truncate the live file.
                        string restorePath = Path.Combine(stagingDir, name + ".restore");
                        File.WriteAllText(restorePath, previous);
                        File.Move(restorePath, target, overwrite: true);
                    }
                    else if (File.Exists(target))
                    {
                        File.Delete(target);
                    }
                    reverted++;
                }
                catch
                {
                    // Keep the original error; the caller warns that the
                    // configuration may be a mix of old and new files.
                }
            }
            return new ConfigImportResult(written, reverted, written, ex);
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }
    }

    /// <summary>Removes staging folders left behind by a crashed import.</summary>
    private static void CleanupStaleStaging(string configDir)
    {
        try
        {
            foreach (string dir in Directory.GetDirectories(configDir, ".import-staging-*"))
            {
                // Only removes folders old enough that no import can own them.
                if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(dir) > TimeSpan.FromHours(1))
                    TryDeleteDirectory(dir);
            }
        }
        catch { /* best effort */ }
    }

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch { /* best effort */ }
    }

    private static List<(string Name, string Text)> ReadEntries(string zipPath)
    {
        var result = new List<(string Name, string Text)>();
        using var zip = ZipFile.OpenRead(zipPath);
        foreach (var entry in zip.Entries)
        {
            string name = Path.GetFileName(entry.FullName);
            if (!KnownFiles.Contains(name, StringComparer.OrdinalIgnoreCase))
                continue;

            using var reader = new StreamReader(entry.Open());
            string text = reader.ReadToEnd();

            // A config file must be valid JSON; this rejects truncated or
            // hand-edited archives before they can replace a working config.
            using var _ = JsonDocument.Parse(text);
            result.Add((name, text));
        }
        return result;
    }
}
