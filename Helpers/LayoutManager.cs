using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using MultiAI.Models;

namespace MultiAI.Helpers;

/// <summary>
/// Manages saving and loading of grid layouts (session configurations).
/// </summary>
public static class LayoutManager
{
    private static readonly string ConfigFolder;
    private static readonly string ConfigFilePath;

    static LayoutManager()
    {
        // Central config directory: %LOCALAPPDATA%\MultiAI, or a config folder
        // next to the executable in portable mode (see AppSettings).
        ConfigFolder = AppSettings.ConfigDirectory;
        ConfigFilePath = Path.Combine(ConfigFolder, "layout.json");

        try { Directory.CreateDirectory(ConfigFolder); } catch { /* best effort */ }
    }

    /// <summary>
    /// Saves the current grid layout to disk.
    /// </summary>
    public static void SaveLayout(int rows, int cols, IReadOnlyList<SessionInfo> sessions,
        bool tabsMode = false, int selectedTabIndex = 0)
    {
        // Imported config must survive until the app restarts (see
        // AppSettings.SuppressConfigWrites).
        if (AppSettings.SuppressConfigWrites)
            return;

        try
        {
            var data = new LayoutData
            {
                Rows = rows,
                Columns = cols,
                ViewMode = tabsMode ? "tabs" : "tiles",
                SelectedTabIndex = selectedTabIndex,
                Sessions = sessions.Select(s => new SessionConfig
                {
                    Name = s.Name ?? "",
                    WorkingDirectory = s.WorkingDirectory ?? "",
                    AgentName = s.AgentName ?? "opencode",
                    Notes = s.Notes ?? "",
                    Tag = s.Tag ?? "",
                    Color = s.Color ?? "",
                    IsPinned = s.IsPinned,
                    IsNameCustomized = s.IsNameCustomized
                }).ToList()
            };

            WriteLayout(data);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save layout: {ex.Message}");
        }
    }

    /// <summary>
    /// Persists only the view mode / selected tab on an existing layout file,
    /// leaving the saved session list untouched. Used when the user changed
    /// nothing but the view — a view toggle must not overwrite a layout the
    /// user declined to restore at startup.
    /// </summary>
    public static void UpdateViewState(bool tabsMode, int selectedTabIndex)
    {
        if (AppSettings.SuppressConfigWrites)
            return;

        try
        {
            var data = LoadLayout();
            if (data == null)
                return;

            data.ViewMode = tabsMode ? "tabs" : "tiles";
            // Clamp against the file's session count: the live window may be
            // showing a different (e.g. declined) layout.
            data.SelectedTabIndex = Math.Clamp(selectedTabIndex, 0,
                Math.Max(0, data.Sessions.Count - 1));
            WriteLayout(data);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save view state: {ex.Message}");
        }
    }

    private static void WriteLayout(LayoutData data)
    {
        var options = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        };

        string json = JsonSerializer.Serialize(data, options);
        File.WriteAllText(ConfigFilePath, json);
    }

    /// <summary>
    /// Loads the grid layout from disk.
    /// </summary>
    public static LayoutData? LoadLayout()
    {
        try
        {
            if (!File.Exists(ConfigFilePath))
                return null;

            string json = File.ReadAllText(ConfigFilePath);
            var data = JsonSerializer.Deserialize<LayoutData>(json);
            return data == null ? null : Sanitize(data);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load layout: {ex.Message}");
            // Keep a copy of the unreadable file so the next save (auto-save on
            // exit) can't silently destroy whatever was in it.
            ConfigBackup.BackupCorruptFile(ConfigFilePath);
            return null;
        }
    }

    /// <summary>
    /// Repairs layout data from an imported or hand-edited file: null session
    /// lists/elements would otherwise crash the grid and tab builders.
    /// </summary>
    private static LayoutData Sanitize(LayoutData data)
    {
        data.Rows = Math.Clamp(data.Rows, 1, 10);
        data.Columns = Math.Clamp(data.Columns, 1, 10);
        data.SelectedTabIndex = Math.Max(0, data.SelectedTabIndex);
        data.Sessions ??= new List<SessionConfig>();
        data.Sessions.RemoveAll(s => s == null);

        foreach (var session in data.Sessions)
        {
            session.Name = string.IsNullOrWhiteSpace(session.Name) ? "Session" : session.Name;
            session.WorkingDirectory ??= "";
            session.AgentName = string.IsNullOrWhiteSpace(session.AgentName)
                ? "opencode"
                : session.AgentName;
            session.Notes ??= "";
            session.Tag ??= "";
            session.Color ??= "";
        }

        return data;
    }

    /// <summary>
    /// Checks if a saved layout exists.
    /// </summary>
    public static bool HasSavedLayout => File.Exists(ConfigFilePath);
}

/// <summary>
/// Serializable layout configuration.
/// </summary>
public class LayoutData
{
    [JsonPropertyName("rows")]
    public int Rows { get; set; } = 2;

    [JsonPropertyName("columns")]
    public int Columns { get; set; } = 3;

    // "tabs" or "tiles" — which top-bar mode was active at save time.
    // Missing (older layout.json) falls back to tiles, the old behavior.
    [JsonPropertyName("viewMode")]
    public string ViewMode { get; set; } = "tiles";

    // Which tab was selected (only meaningful when ViewMode is "tabs").
    [JsonPropertyName("selectedTab")]
    public int SelectedTabIndex { get; set; } = 0;

    [JsonPropertyName("sessions")]
    public List<SessionConfig> Sessions { get; set; } = new();
}

/// <summary>
/// Serializable session configuration.
/// </summary>
public class SessionConfig
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "Session";

    [JsonPropertyName("workingDirectory")]
    public string WorkingDirectory { get; set; } = "";

    [JsonPropertyName("agent")]
    public string AgentName { get; set; } = "opencode";

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";

    [JsonPropertyName("tag")]
    public string Tag { get; set; } = "";

    /// <summary>Accent color as #rrggbb, or empty for none.</summary>
    [JsonPropertyName("color")]
    public string Color { get; set; } = "";

    [JsonPropertyName("pinned")]
    public bool IsPinned { get; set; }

    /// <summary>
    /// True when the user renamed the session explicitly. Auto-named sessions
    /// follow the selected folder label; custom names are never overwritten.
    /// Old layout files have names taken from folder labels, so false is right.
    /// </summary>
    [JsonPropertyName("nameCustomized")]
    public bool IsNameCustomized { get; set; }
}
