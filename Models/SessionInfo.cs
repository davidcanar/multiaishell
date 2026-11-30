using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Diagnostics;

namespace MultiAI.Models;

public enum SessionStatus
{
    Stopped,
    Starting,
    Running,
    Error
}

public class SessionInfo : INotifyPropertyChanged
{
    private string _name = string.Empty;
    private string _workingDirectory = string.Empty;
    private SessionStatus _status = SessionStatus.Stopped;
    private IntPtr _consoleHandle = IntPtr.Zero;
    private Process? _process;
    private string _errorMessage = string.Empty;
    private bool _isExternal;
    private string _agentName = "opencode";
    private string _notes = string.Empty;
    private string _tag = string.Empty;
    private string _color = string.Empty;
    private bool _isPinned;
    private bool _isNameCustomized;

    public Guid Id { get; set; } = Guid.NewGuid();

    public string Name
    {
        get => _name;
        set
        {
            if (_name == value) return;
            _name = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayLabel));
        }
    }

    /// <summary>
    /// True once the user renamed the session explicitly. Auto-named sessions
    /// follow the selected saved-folder label; a custom name is never
    /// overwritten by a folder change.
    /// </summary>
    public bool IsNameCustomized
    {
        get => _isNameCustomized;
        set
        {
            if (_isNameCustomized == value) return;
            _isNameCustomized = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Free-form notes / current task, shown in the tile and tab tooltips.</summary>
    public string Notes
    {
        get => _notes;
        set
        {
            if (_notes == value) return;
            _notes = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Short tag such as "bugfix" or "review", shown next to the name.</summary>
    public string Tag
    {
        get => _tag;
        set
        {
            if (_tag == value) return;
            _tag = value;
            OnPropertyChanged();
        }
    }

    /// <summary>Accent color as #rrggbb, or empty for none.</summary>
    public string Color
    {
        get => _color;
        set
        {
            if (_color == value) return;
            _color = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasColor));
        }
    }

    public bool HasColor => !string.IsNullOrWhiteSpace(_color);

    /// <summary>Pinned sessions show a star and survive "Remove All Closed".</summary>
    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (_isPinned == value) return;
            _isPinned = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayLabel));
        }
    }

    /// <summary>Label shown in the tile header and tab list (★ prefix when pinned).</summary>
    public string DisplayLabel => (IsPinned ? "★ " : "") +
        (string.IsNullOrWhiteSpace(_name) ? "Session" : _name);

    public string WorkingDirectory
    {
        get => _workingDirectory;
        set
        {
            if (_workingDirectory == value) return;
            _workingDirectory = value;
            OnPropertyChanged();
        }
    }

    public SessionStatus Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); }
    }

    public IntPtr ConsoleHandle
    {
        get => _consoleHandle;
        set { _consoleHandle = value; OnPropertyChanged(); }
    }

    public Process? Process
    {
        get => _process;
        set { _process = value; OnPropertyChanged(); }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        set { _errorMessage = value; OnPropertyChanged(); }
    }

    /// <summary>
    /// The coding agent to launch (e.g. "opencode", "claude", "pi").
    /// </summary>
    public string AgentName
    {
        get => _agentName;
        set
        {
            if (_agentName == value) return;
            _agentName = value;
            OnPropertyChanged();
        }
    }

    public bool IsExternal
    {
        get => _isExternal;
        set { _isExternal = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusText)); }
    }

    public string StatusText
    {
        get
        {
            if (_isExternal && _status == SessionStatus.Running)
                return "Running (external)";
            return _status switch
            {
                SessionStatus.Stopped => "Stopped",
                SessionStatus.Starting => "Starting...",
                SessionStatus.Running => "Running",
                SessionStatus.Error => $"Error: {ErrorMessage}",
                _ => "Unknown"
            };
        }
    }

    public bool IsRunning => Status == SessionStatus.Running || Status == SessionStatus.Starting;
    public bool CanLaunch => Status == SessionStatus.Stopped || Status == SessionStatus.Error;

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
