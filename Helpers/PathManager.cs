using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MultiAI.Helpers;

public static class PathManager
{
    private static readonly string ConfigPath;
    private static readonly string RecentConfigPath;
    private static readonly ObservableCollection<SavedPathEntry> _entries = new();
    private static readonly ObservableCollection<SavedPathEntry> _recent = new();
    private static bool _loaded;

    private const int MaxRecent = 8;

    public static ObservableCollection<SavedPathEntry> Entries
    {
        get
        {
            if (!_loaded) Load();
            return _entries;
        }
    }

    /// <summary>
    /// Folders used recently that are not in the saved list. Shown above the
    /// saved entries in every folder dropdown so a one-off folder is one click
    /// away without being curated into the permanent list.
    /// </summary>
    public static ObservableCollection<SavedPathEntry> RecentEntries
    {
        get
        {
            if (!_loaded) Load();
            return _recent;
        }
    }

    static PathManager()
    {
        ConfigPath = Path.Combine(AppSettings.ConfigDirectory, "paths.json");
        RecentConfigPath = Path.Combine(AppSettings.ConfigDirectory, "recent-paths.json");
    }

    public static bool AddEntry(string path, string name)
    {
        path = path.Trim();
        if (string.IsNullOrWhiteSpace(path)) return false;

        // Update name if entry already exists
        var existing = _entries.FirstOrDefault(e =>
            e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            existing.Name = name;
            Save();
            return true;
        }

        _entries.Add(new SavedPathEntry { Path = path, Name = name });

        // A folder that just became a saved entry no longer belongs in recents.
        var recent = _recent.FirstOrDefault(e =>
            e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (recent != null)
        {
            _recent.Remove(recent);
            SaveRecent();
        }

        Save();
        return true;
    }

    public static bool RemoveEntry(string path)
    {
        var entry = _entries.FirstOrDefault(e =>
            e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (entry == null) return false;

        bool removed = _entries.Remove(entry);
        if (removed) Save();
        return removed;
    }

    /// <summary>
    /// Remembers a folder that was used (selected or launched). Folders that are
    /// already saved entries are skipped — they are always one click away.
    /// </summary>
    public static void AddRecent(string path, string? name = null)
    {
        path = path.Trim();
        if (string.IsNullOrWhiteSpace(path)) return;
        if (!Directory.Exists(path)) return;

        if (_entries.Any(e => e.Path.Equals(path, StringComparison.OrdinalIgnoreCase)))
            return;

        var existing = _recent.FirstOrDefault(e =>
            e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (existing != null)
        {
            if (!string.IsNullOrWhiteSpace(name)) existing.Name = name;
            int index = _recent.IndexOf(existing);
            if (index > 0) _recent.Move(index, 0);
            SaveRecent();
            return;
        }

        _recent.Insert(0, new SavedPathEntry
        {
            Path = path,
            Name = string.IsNullOrWhiteSpace(name) ? Path.GetFileName(path.TrimEnd('\\')) : name
        });
        while (_recent.Count > MaxRecent) _recent.RemoveAt(_recent.Count - 1);
        SaveRecent();
    }

    /// <summary>
    /// Raised after an entry was edited: (snapshot of the old entry, the updated entry).
    /// </summary>
    public static event Action<SavedPathEntry, SavedPathEntry>? EntryEdited;

    /// <summary>
    /// Updates an entry's label and folder (matched by its old path).
    /// </summary>
    public static bool UpdateEntry(string oldPath, string newLabel, string newFolder)
    {
        newLabel = newLabel.Trim();
        newFolder = newFolder.Trim();
        var entry = _entries.FirstOrDefault(e =>
            e.Path.Equals(oldPath, StringComparison.OrdinalIgnoreCase));
        if (entry == null || newLabel.Length == 0 || newFolder.Length == 0) return false;

        var oldSnapshot = new SavedPathEntry { Name = entry.Name, Path = entry.Path };
        entry.Name = newLabel;
        entry.Path = newFolder;
        EntryEdited?.Invoke(oldSnapshot, entry);
        Save();
        return true;
    }

    public static string? TryGetName(string path)
    {
        return _entries.FirstOrDefault(e =>
            e.Path.Equals(path, StringComparison.OrdinalIgnoreCase))?.Name;
    }

    public static void UpdateName(string path, string newName)
    {
        var entry = _entries.FirstOrDefault(e =>
            e.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        if (entry != null)
        {
            entry.Name = newName;
            Save();
        }
    }

    public static void Load()
    {
        _loaded = true;
        _entries.Clear();
        _recent.Clear();

        try
        {
            if (File.Exists(ConfigPath))
            {
                string json = File.ReadAllText(ConfigPath);
                var list = JsonSerializer.Deserialize<List<SavedPathEntry>>(json);
                if (list != null && list.Count > 0)
                {
                    foreach (var e in list)
                    {
                        // Imported/hand-edited files can contain nulls; a null
                        // entry would otherwise crash every dropdown lookup.
                        if (e is null || string.IsNullOrWhiteSpace(e.Path)) continue;
                        if (string.IsNullOrWhiteSpace(e.Name))
                            e.Name = Path.GetFileName(e.Path.TrimEnd('\\'));
                        _entries.Add(e);
                    }
                }
            }
        }
        catch
        {
            // If deserialization fails (e.g. old string[] format), start fresh —
            // but keep a copy so the next Save() can't silently destroy the file.
            ConfigBackup.BackupCorruptFile(ConfigPath);
        }

        try
        {
            if (File.Exists(RecentConfigPath))
            {
                var recent = JsonSerializer.Deserialize<List<SavedPathEntry>>(
                    File.ReadAllText(RecentConfigPath));
                if (recent != null)
                {
                    foreach (var e in recent.Take(MaxRecent))
                    {
                        if (e is null || string.IsNullOrWhiteSpace(e.Path)) continue;
                        if (string.IsNullOrWhiteSpace(e.Name))
                            e.Name = Path.GetFileName(e.Path.TrimEnd('\\'));
                        // Saved entries are always shown; never duplicate them.
                        if (_entries.Any(saved => saved.Path.Equals(e.Path, StringComparison.OrdinalIgnoreCase)))
                            continue;
                        _recent.Add(e);
                    }
                }
            }
        }
        catch
        {
            ConfigBackup.BackupCorruptFile(RecentConfigPath);
        }
    }

    public static void Save()
    {
        if (AppSettings.SuppressConfigWrites) return;

        try
        {
            var dir = Path.GetDirectoryName(ConfigPath);
            if (dir != null) Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(_entries.ToList(),
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(ConfigPath, json);
        }
        catch { /* best effort */ }
    }

    private static void SaveRecent()
    {
        if (AppSettings.SuppressConfigWrites) return;

        try
        {
            var dir = Path.GetDirectoryName(RecentConfigPath);
            if (dir != null) Directory.CreateDirectory(dir);
            string json = JsonSerializer.Serialize(_recent.ToList(),
                new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(RecentConfigPath, json);
        }
        catch { /* best effort */ }
    }
}
