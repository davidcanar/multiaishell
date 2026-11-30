using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MultiAI.Helpers;

/// <summary>
/// All user-configurable options, persisted to settings.json in the app's
/// config directory. Portability: the config directory is %LOCALAPPDATA%\MultiAI
/// by default, or — in portable mode — a "config" folder next to the executable.
/// Portable mode is enabled by passing --portable on the command line or by
/// placing a file named "portable" (or "portable.txt") next to MultiAI.exe.
/// </summary>
public sealed class AppSettingsData
{
    [JsonPropertyName("theme")]
    public string Theme { get; set; } = "Dark";

    [JsonPropertyName("uiFontFamily")]
    public string UiFontFamily { get; set; } = "Segoe UI";

    [JsonPropertyName("uiFontSize")]
    public double UiFontSize { get; set; } = 13;

    [JsonPropertyName("consoleFontFamily")]
    public string ConsoleFontFamily { get; set; } = "Consolas";

    [JsonPropertyName("consoleFontSize")]
    public double ConsoleFontSize { get; set; } = 16;

    /// <summary>"cmd", "powershell" or "wsl".</summary>
    [JsonPropertyName("defaultShell")]
    public string DefaultShell { get; set; } = "cmd";

    /// <summary>"restore", "blank" or "ask".</summary>
    [JsonPropertyName("startupBehavior")]
    public string StartupBehavior { get; set; } = "restore";

    [JsonPropertyName("confirmOnClose")]
    public bool ConfirmOnClose { get; set; } = true;

    [JsonPropertyName("checkForUpdatesOnStartup")]
    public bool CheckForUpdatesOnStartup { get; set; } = true;

    /// <summary>"stable" or "prerelease".</summary>
    [JsonPropertyName("updateChannel")]
    public string UpdateChannel { get; set; } = "stable";

    public AppSettingsData Clone() => (AppSettingsData)MemberwiseClone();

    /// <summary>Clamps and normalizes values that came from an edited file.</summary>
    public void Normalize()
    {
        Theme = Theme is "Dark" or "Light" or "Midnight" ? Theme : "Dark";
        if (string.IsNullOrWhiteSpace(UiFontFamily)) UiFontFamily = "Segoe UI";
        // JSON can carry NaN/Infinity; WPF and serialization reject them.
        if (!double.IsFinite(UiFontSize)) UiFontSize = 13;
        UiFontSize = Math.Clamp(UiFontSize, 9, 16);
        if (string.IsNullOrWhiteSpace(ConsoleFontFamily)) ConsoleFontFamily = "Consolas";
        if (!double.IsFinite(ConsoleFontSize)) ConsoleFontSize = 16;
        ConsoleFontSize = Math.Clamp(ConsoleFontSize, 8, 36);
        DefaultShell = DefaultShell is "cmd" or "powershell" or "wsl" ? DefaultShell : "cmd";
        StartupBehavior = StartupBehavior is "restore" or "blank" or "ask" ? StartupBehavior : "restore";
        UpdateChannel = UpdateChannel is "stable" or "prerelease" ? UpdateChannel : "stable";
    }
}

public static class AppSettings
{
    /// <summary>Directory holding settings.json, layout.json, paths.json, agents.json, dictation.json.</summary>
    public static string ConfigDirectory { get; }

    /// <summary>True when config lives next to the executable instead of %LOCALAPPDATA%.</summary>
    public static bool IsPortable { get; }

    private static readonly string SettingsFilePath;
    private static AppSettingsData _current;
    private static bool _loaded;

    /// <summary>Raised after settings were saved (theme/font consumers re-apply).</summary>
    public static event Action? Changed;

    /// <summary>
    /// Set after a config import: in-memory state is stale relative to the
    /// imported files, so autosave must not overwrite them before a restart.
    /// </summary>
    public static bool SuppressConfigWrites { get; set; }

    static AppSettings()
    {
        string exeDir = AppContext.BaseDirectory;

        bool portableFlag = false;
        try
        {
            portableFlag = Environment.GetCommandLineArgs().Any(a =>
                a.Equals("--portable", StringComparison.OrdinalIgnoreCase));
        }
        catch { /* command line unavailable (rare) — fall back to the marker file */ }

        bool portableMarker =
            File.Exists(Path.Combine(exeDir, "portable")) ||
            File.Exists(Path.Combine(exeDir, "portable.txt"));

        IsPortable = portableFlag || portableMarker;

        ConfigDirectory = IsPortable
            ? Path.Combine(exeDir, "config")
            : Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MultiAI");

        SettingsFilePath = Path.Combine(ConfigDirectory, "settings.json");

        try { Directory.CreateDirectory(ConfigDirectory); } catch { /* best effort */ }

        _current = new AppSettingsData();
    }

    /// <summary>Live settings object. Treat as read-only; use <see cref="Save"/> to persist.</summary>
    public static AppSettingsData Current
    {
        get
        {
            if (!_loaded) Load();
            return _current;
        }
    }

    public static string ConfigFilePath => SettingsFilePath;

    /// <summary>Loads settings from disk, falling back to defaults.</summary>
    public static void Load()
    {
        _loaded = true;
        try
        {
            if (!File.Exists(SettingsFilePath)) return;
            var data = JsonSerializer.Deserialize<AppSettingsData>(File.ReadAllText(SettingsFilePath));
            if (data == null) return;
            data.Normalize();
            _current = data;
        }
        catch
        {
            ConfigBackup.BackupCorruptFile(SettingsFilePath);
            _current = new AppSettingsData();
        }
    }

    /// <summary>Persists the given settings object and makes it current.</summary>
    public static void Save(AppSettingsData data)
    {
        // Imported config is protected until restart (see SuppressConfigWrites).
        if (SuppressConfigWrites)
            return;

        data.Normalize();
        _current = data;
        _loaded = true;
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            File.WriteAllText(SettingsFilePath, JsonSerializer.Serialize(data,
                new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to save settings: {ex.Message}");
        }
        Changed?.Invoke();
    }

    /// <summary>Persists the current live object (in-place edits).</summary>
    public static void Save() => Save(_current);
}
