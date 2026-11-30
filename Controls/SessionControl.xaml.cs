using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using MultiAI.Helpers;
using MultiAI.Models;

namespace MultiAI.Controls;

/// <summary>
/// Interaction logic for SessionControl.xaml
/// </summary>
public partial class SessionControl : System.Windows.Controls.UserControl, INotifyPropertyChanged
{
    /// <summary>Drag-and-drop data format carrying a SessionControl (tile reorder).</summary>
    public const string DragDataFormat = "MultiAI.SessionControl";

    /// <summary>Preset session accent colors offered in the header menu / properties dialog.</summary>
    public static readonly (string Name, string Hex)[] AccentColors =
    {
        ("Red", "#e06c75"),
        ("Amber", "#e5c07b"),
        ("Green", "#98c379"),
        ("Cyan", "#56b6c2"),
        ("Blue", "#61afef"),
        ("Purple", "#c678dd"),
        ("Orange", "#ff9e64"),
        ("Gray", "#8a94a6")
    };

    private SessionInfo _session;
    private CancellationTokenSource? _cts;

    // The "Add new entry" item and the last real selection (to restore on cancel)
    private ComboBoxItem? _addPathItem;
    private SavedPathEntry? _lastPathEntry;

    // Header drag-to-reorder state
    private Point _dragStartPoint;
    private bool _dragArmed;

    // Whether this session has a tag (density decides when it is shown).
    private bool _hasTag;

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>
    /// Raised when the user clicks the session's ✕ button; MainWindow asks for
    /// confirmation, stops the session if running, and removes the cell.
    /// </summary>
    public event EventHandler? CloseRequested;

    /// <summary>Double-click on the tile header: maximize/restore this session.</summary>
    public event EventHandler? HeaderDoubleClicked;

    /// <summary>Open the session properties dialog (F2 / header menu).</summary>
    public event EventHandler? PropertiesRequested;

    /// <summary>Duplicate this session (header menu / command palette).</summary>
    public event EventHandler? DuplicateRequested;

    /// <summary>Toggle focus/maximize for this session (header menu).</summary>
    public event EventHandler? MaximizeRequested;

    /// <summary>A folder was dropped onto this tile and applied.</summary>
    public event EventHandler<string>? FolderDropped;

    public SessionInfo Session
    {
        get => _session;
        private set
        {
            _session = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Session)));
        }
    }

    public ConsoleHost ConsoleHostControlInstance => ConsoleHostControl;

    /// <summary>
    /// Selects the agent for this session (used by Launch All to sync from toolbar).
    /// </summary>
    public void SetAgent(string agentName)
    {
        _session.AgentName = agentName;
        SelectAgent(agentName);
    }

    public SessionControl()
    {
        InitializeComponent();

        _session = new SessionInfo
        {
            Name = "Session",
            WorkingDirectory = Environment.CurrentDirectory
        };

        DataContext = _session;

        InitComboItems();

        // Compact mode: hide secondary buttons when the cell gets narrow
        SizeChanged += SessionControl_SizeChanged;

        // A header drag only starts while the button is held; release resets
        // the armed flag so a later drag from elsewhere can never reorder.
        HeaderBorder.PreviewMouseLeftButtonUp += (_, _) => _dragArmed = false;

        SelectAgent(_session.AgentName);
        SelectPathFor(_session.WorkingDirectory);

        _session.PropertyChanged += Session_PropertyChanged;
        RefreshHeader();
        UpdateUI();
    }

    /// <summary>
    /// Cells shrink horizontally to share the row (there is no horizontal
    /// scrolling), so when a cell gets narrow, hide the convenience buttons
    /// first and keep Launch / Stop / ✕ usable.
    /// </summary>
    private void SessionControl_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        ApplyHeaderDensity();
    }

    /// <summary>
    /// Drops optional header pieces as the tile narrows, keeping the folder
    /// picker, launch/stop and ✕ inside the cell at every width. In compact
    /// mode the three helper buttons collapse into one “⋯” menu so no action
    /// is lost; the header menu always offers folder, agent, launch and stop
    /// as a fallback when a control is hidden.
    /// </summary>
    private void ApplyHeaderDensity()
    {
        double w = ActualWidth;
        bool compact = w < 600;
        bool ultraNarrow = w < 200;
        bool microNarrow = w < 150;

        TagText.Visibility = _hasTag && w >= 620 ? Visibility.Visible : Visibility.Collapsed;

        TerminalButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
        DetachButton.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;

        ExplorerButton.Content = compact ? "⋯" : "📂";
        ExplorerButton.ToolTip = compact
            ? "More: open the folder in Explorer, open a terminal, or detach the console"
            : "Open the working directory in Windows Explorer";
        ExplorerButton.Visibility = microNarrow ? Visibility.Collapsed : Visibility.Visible;
        if (!compact) ExplorerButton.ContextMenu = null;

        AgentCombo.Visibility = w < 430 ? Visibility.Collapsed : Visibility.Visible;
        LaunchButton.Visibility = microNarrow ? Visibility.Collapsed : Visibility.Visible;
        AccentBar.Visibility = microNarrow ? Visibility.Collapsed : Visibility.Visible;

        // Star columns keep their share even when their content is collapsed,
        // so hidden ones are zeroed explicitly to reclaim the space.
        bool showPath = w >= 300;
        PathBox.Visibility = showPath ? Visibility.Visible : Visibility.Collapsed;
        PathColumn.Width = showPath ? new GridLength(1.6, GridUnitType.Star) : new GridLength(0);

        bool showName = !ultraNarrow;
        SessionNameBox.Visibility = showName ? Visibility.Visible : Visibility.Collapsed;
        if (showName)
        {
            NameColumn.MinWidth = 50;
            NameColumn.Width = new GridLength(1, GridUnitType.Star);
        }
        else
        {
            NameColumn.MinWidth = 0;
            NameColumn.Width = new GridLength(0);
        }
    }

    public SessionControl(SessionInfo session) : this()
    {
        SetSession(session);
    }

    /// <summary>
    /// Sets the session data and updates the UI.
    /// </summary>
    public void SetSession(SessionInfo session)
    {
        _session.PropertyChanged -= Session_PropertyChanged;

        _session = session;
        DataContext = _session;
        _session.PropertyChanged += Session_PropertyChanged;

        // Selecting the saved folder can rename the session to its label; that
        // only applies to auto-named sessions (see PathBox_SelectionChanged).
        SelectPathFor(session.WorkingDirectory);
        SelectAgent(session.AgentName);
        RefreshHeader();
        UpdateUI();
    }

    /// <summary>Refreshes name/tag/star/accent/tooltip when the model changes.</summary>
    private void Session_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(SessionInfo.Name):
            case nameof(SessionInfo.DisplayLabel):
            case nameof(SessionInfo.IsPinned):
            case nameof(SessionInfo.Tag):
            case nameof(SessionInfo.Color):
            case nameof(SessionInfo.Notes):
            case nameof(SessionInfo.Status):
            case nameof(SessionInfo.WorkingDirectory):
            case nameof(SessionInfo.AgentName):
                RefreshHeader();
                break;
        }
    }

    /// <summary>
    /// Populates the dropdowns. The folder dropdown starts with an "Add new
    /// entry" item, then recently used folders, then the saved label+folder
    /// pairs (both kept live via observable collections); the agent dropdown
    /// shows the shared agent list.
    /// </summary>
    private void InitComboItems()
    {
        _addPathItem = new ComboBoxItem { Content = MakeAddEntryText() };
        var pathItems = new System.Windows.Data.CompositeCollection();
        pathItems.Add(_addPathItem);
        pathItems.Add(new System.Windows.Data.CollectionContainer { Collection = PathManager.RecentEntries });
        pathItems.Add(new System.Windows.Data.CollectionContainer { Collection = PathManager.Entries });
        PathBox.ItemsSource = pathItems;

        AgentCombo.ItemsSource = AgentManager.Agents;
    }

    private static TextBlock MakeAddEntryText()
    {
        var text = new TextBlock { Text = "➕ Add new entry" };
        // Dynamic resource reference so a theme switch re-colors it in place.
        text.SetResourceReference(TextBlock.ForegroundProperty, "AccentForeground");
        return text;
    }

    /// <summary>
    /// Selects the saved (or recent) entry matching the session's folder, or
    /// clears the selection. The combo's tooltip always shows the actual folder.
    /// </summary>
    private void SelectPathFor(string? workingDirectory)
    {
        var match = PathManager.Entries.FirstOrDefault(e =>
            string.Equals(e.Path, workingDirectory, StringComparison.OrdinalIgnoreCase))
            ?? PathManager.RecentEntries.FirstOrDefault(e =>
                string.Equals(e.Path, workingDirectory, StringComparison.OrdinalIgnoreCase));
        _lastPathEntry = match;
        PathBox.SelectedItem = match;
        PathBox.ToolTip = string.IsNullOrWhiteSpace(workingDirectory)
            ? "Select a saved folder (or drop a folder onto this tile)"
            : workingDirectory;
    }

    /// <summary>
    /// Selects the session's agent in the dropdown, or clears the selection
    /// when the agent is not in the list.
    /// </summary>
    private void SelectAgent(string? agentName)
    {
        var match = AgentManager.Agents.FirstOrDefault(a =>
            string.Equals(a, agentName, StringComparison.OrdinalIgnoreCase));
        AgentCombo.SelectedItem = match;
    }

    /// <summary>
    /// Re-applies the session's saved folder selection (after an entry was
    /// edited elsewhere).
    /// </summary>
    public void RefreshPathSelection() => SelectPathFor(_session.WorkingDirectory);

    /// <summary>
    /// Re-applies the session's agent selection (after an agent was renamed or
    /// removed elsewhere).
    /// </summary>
    public void RefreshAgentSelection() => SelectAgent(_session.AgentName);

    /// <summary>
    /// Updates the header from the session model (label, star, tag, accent,
    /// tooltip).
    /// </summary>
    public void RefreshHeader()
    {
        SessionNameBox.Text = _session.DisplayLabel;

        _hasTag = !string.IsNullOrWhiteSpace(_session.Tag);
        TagText.Text = _hasTag ? "• " + _session.Tag : string.Empty;
        ApplyHeaderDensity();

        if (_session.HasColor)
        {
            try { AccentBar.Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(_session.Color)!); }
            catch { AccentBar.Background = Brushes.Transparent; }
        }
        else
        {
            AccentBar.Background = Brushes.Transparent;
        }

        HeaderBorder.ToolTip = BuildHeaderTooltip();
    }

    private string BuildHeaderTooltip()
    {
        var lines = new List<string> { _session.DisplayLabel };

        if (!string.IsNullOrWhiteSpace(_session.Notes))
            lines.Add(_session.Notes);
        if (!string.IsNullOrWhiteSpace(_session.Tag))
            lines.Add($"Tag: {_session.Tag}");
        if (!string.IsNullOrWhiteSpace(_session.WorkingDirectory))
            lines.Add(_session.WorkingDirectory);
        lines.Add($"Agent: {_session.AgentName} · {_session.StatusText}");
        if (_session.IsPinned)
            lines.Add("Pinned — kept by “Remove All Closed”.");
        if (!_session.IsRunning)
            lines.Add("Drop a folder on this header to set the working directory.");

        return string.Join("\n", lines);
    }

    /// <summary>
    /// Updates the UI elements to reflect the current session state.
    /// </summary>
    private void UpdateUI()
    {
        var isRunning = _session.Status == SessionStatus.Running || _session.Status == SessionStatus.Starting;

        LaunchButton.IsEnabled = !isRunning && !string.IsNullOrWhiteSpace(_session.WorkingDirectory);
        StopButton.IsEnabled = isRunning;
        PathBox.IsEnabled = !isRunning;

        StatusIndicator.Background = _isDictationTarget ? DictationTargetBrush : ComputeStatusBrush();

        StatusIndicator.ToolTip = string.IsNullOrEmpty(_session.ErrorMessage)
            ? _session.StatusText
            : $"{_session.StatusText}\n{_session.ErrorMessage}";

        // Enable Detach button when running and the console handle is valid
        DetachButton.IsEnabled = isRunning && ConsoleHostControl.ConsoleHandle != IntPtr.Zero;
    }

    private static readonly Brush DictationTargetBrush =
        new SolidColorBrush(Color.FromRgb(0xE5, 0xC0, 0x7B));

    private bool _isDictationTarget;

    /// <summary>
    /// Marks (or unmarks) this session as the dictation target by tinting the
    /// status dot amber, so it stays obvious which console dictated text will
    /// land in. <see cref="UpdateUI"/> keeps the tint while the mark is set.
    /// </summary>
    public void SetDictationTarget(bool isTarget)
    {
        _isDictationTarget = isTarget;
        StatusIndicator.Background = isTarget ? DictationTargetBrush : ComputeStatusBrush();
    }

    private Brush ComputeStatusBrush() => _session.Status switch
    {
        SessionStatus.Running => new SolidColorBrush(Color.FromRgb(80, 200, 80)),
        SessionStatus.Starting => new SolidColorBrush(Color.FromRgb(200, 200, 80)),
        SessionStatus.Error => new SolidColorBrush(Color.FromRgb(200, 80, 80)),
        _ => new SolidColorBrush(Color.FromRgb(100, 100, 100))
    };

    /// <summary>
    /// Handles dropdown selections: a saved folder sets the session's directory
    /// and (for auto-named sessions) its label; the "Add new entry" item opens
    /// the add dialog instead.
    /// </summary>
    private void PathBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0) return;

        if (e.AddedItems[0] is ComboBoxItem item && ReferenceEquals(item, _addPathItem))
        {
            var entry = AddEntryDialogs.PromptForFolder(Window.GetWindow(this), _session.Name);
            if (entry != null)
            {
                PathManager.AddEntry(entry.Path, entry.Name);
                ApplyFolder(entry.Path, entry.Name, markRecent: false);
            }
            else
            {
                PathBox.SelectedItem = _lastPathEntry;
            }
            return;
        }

        if (e.AddedItems[0] is SavedPathEntry entrySel)
        {
            _lastPathEntry = entrySel;
            ApplyFolder(entrySel.Path, entrySel.Name, markRecent: false);
        }
    }

    /// <summary>
    /// Applies a working directory to the session. Auto-named sessions follow
    /// the folder label; sessions renamed by the user keep their name.
    /// </summary>
    private void ApplyFolder(string folder, string? label, bool markRecent)
    {
        _session.WorkingDirectory = folder;

        if (!_session.IsNameCustomized)
        {
            string autoName = label
                ?? PathManager.TryGetName(folder)
                ?? FallbackFolderName(folder);
            if (!string.IsNullOrWhiteSpace(autoName))
                _session.Name = autoName;
        }

        if (markRecent)
            PathManager.AddRecent(folder, label ?? PathManager.TryGetName(folder));

        SelectPathFor(folder);
        RefreshHeader();
        UpdateUI();
    }

    private static string FallbackFolderName(string folder)
    {
        string trimmed = folder.TrimEnd('\\', '/');
        string name = Path.GetFileName(trimmed);
        return string.IsNullOrWhiteSpace(name) ? trimmed : name;
    }

    /// <summary>
    /// Right-click lists saved folders; each entry has Edit and Delete
    /// sub-options. Editing opens the folder dialog pre-filled with the pair.
    /// </summary>
    private void PathBox_RightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = BuildThemedMenu();

        foreach (var entry in PathManager.Entries)
        {
            string oldPath = entry.Path;
            var entryItem = new MenuItem { Header = entry.Name, ToolTip = entry.Path };

            var editItem = new MenuItem { Header = "✏  Edit…" };
            editItem.Click += (_, __) =>
            {
                var updated = AddEntryDialogs.PromptForFolder(Window.GetWindow(this), entry.Name, entry.Path, editMode: true);
                if (updated != null)
                    PathManager.UpdateEntry(oldPath, updated.Name, updated.Path);
            };

            var deleteItem = new MenuItem { Header = "🗑  Delete" };
            deleteItem.Click += (_, __) => PathManager.RemoveEntry(oldPath);

            entryItem.Items.Add(editItem);
            entryItem.Items.Add(deleteItem);
            menu.Items.Add(entryItem);
        }

        if (PathManager.Entries.Count == 0)
        {
            menu.Items.Add(new MenuItem { Header = "No saved folders", IsEnabled = false });
        }

        PathBox.ContextMenu = menu;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private static ContextMenu BuildThemedMenu() => new()
    {
        Foreground = ThemeService.Brush("ControlForeground"),
        Background = ThemeService.Brush("MenuBackground")
    };

    /// <summary>
    /// Handles the Launch button click to start the selected coding agent.
    /// </summary>
    private async void LaunchButton_Click(object sender, RoutedEventArgs e)
    {
        await LaunchSessionAsync();
    }

    /// <summary>
    /// Starts the session: launches opencode in the specified directory.
    /// </summary>
    public async Task LaunchSessionAsync()
    {
        if (_session.Status == SessionStatus.Running || _session.Status == SessionStatus.Starting)
            return;

        string directory = _session.WorkingDirectory.Trim();
        if (string.IsNullOrWhiteSpace(directory))
        {
            MessageBox.Show("Please select a working directory first.", "No Directory", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        if (!Directory.Exists(directory))
        {
            var result = MessageBox.Show(
                $"Directory does not exist:\n{directory}\n\nCreate it now?",
                "Directory Not Found",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                try
                {
                    Directory.CreateDirectory(directory);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Failed to create directory:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }
            }
            else
            {
                return;
            }
        }

        // Default the agent if the session has none
        if (string.IsNullOrWhiteSpace(_session.AgentName)) _session.AgentName = "opencode";

        // Remember the folder in the dropdown's recent list.
        PathManager.AddRecent(directory, PathManager.TryGetName(directory));

        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        _session.Status = SessionStatus.Starting;
        _session.ErrorMessage = string.Empty;
        UpdateUI();

        try
        {
            var result = await ConsoleWindowManager.StartConsoleProcessAsync(
                directory,
                _session.Id.ToString("N"),
                _session.AgentName,
                _cts.Token);

            if (!result.Success)
            {
                // The shell started but no console window appeared to embed —
                // this is what happens when Windows Terminal hosts the console
                // (its windows can't be hosted via SetParent). Keep the process
                // running as an external session instead of erroring out and
                // orphaning the shell.
                if (result.Process != null && result.ConsoleHandle == IntPtr.Zero)
                {
                    _session.Process = result.Process;
                    _session.ConsoleHandle = IntPtr.Zero;
                    _session.IsExternal = true;
                    _session.Status = SessionStatus.Running;
                    _session.ErrorMessage =
                        "Opened in a separate window: the console window did not appear in time to be " +
                        "embedded. Stop this session and relaunch it; if it keeps happening, it may be " +
                        "a Windows update changing how consoles are hosted.";
                    UpdateUI();
                    _ = MonitorProcessAsync(result.Process);
                    return;
                }

                _session.Status = SessionStatus.Error;
                _session.ErrorMessage = result.ErrorMessage ?? "Unknown error";
                UpdateUI();
                return;
            }

            _session.Process = result.Process;
            _session.ConsoleHandle = result.ConsoleHandle;
            _session.Status = SessionStatus.Running;
            _session.IsExternal = false;

            // Embed the console window in our host
            if (result.ConsoleHandle != IntPtr.Zero)
            {
                ConsoleHostControl.ConsoleHandle = result.ConsoleHandle;
                ConsoleHostControl.ProcessId = result.ConsoleClientProcessId;
                ConsoleHostControl.ResizeConsole();
            }

            UpdateUI();

            // Monitor the process for exit
            if (result.Process != null)
            {
                _ = MonitorProcessAsync(result.Process);
            }
        }
        catch (OperationCanceledException)
        {
            _session.Status = SessionStatus.Stopped;
            UpdateUI();
        }
        catch (Exception ex)
        {
            _session.Status = SessionStatus.Error;
            _session.ErrorMessage = ex.Message;
            UpdateUI();
        }
    }

    /// <summary>
    /// Monitors the process and updates status when it exits. The wait is
    /// event-based (a blocking WaitForExit can't be cancelled, it would just
    /// leak a parked thread); it completes naturally when Stop kills the
    /// process, and this task is the sole owner of disposing the Process.
    /// </summary>
    private async Task MonitorProcessAsync(Process process)
    {
        try
        {
            await process.WaitForExitAsync(CancellationToken.None);

            await Dispatcher.InvokeAsync(() =>
            {
                if (_session.Status == SessionStatus.Running || _session.Status == SessionStatus.Starting)
                {
                    _session.Status = SessionStatus.Stopped;
                    _session.Process = null;

                    // Detach the console handle
                    ConsoleHostControl.ConsoleHandle = IntPtr.Zero;
                    ConsoleHostControl.ProcessId = 0;

                    UpdateUI();
                }
            });
        }
        catch (Exception ex)
        {
            try
            {
                await Dispatcher.InvokeAsync(() =>
                {
                    _session.Status = SessionStatus.Error;
                    _session.ErrorMessage = $"Monitor error: {ex.Message}";
                    UpdateUI();
                });
            }
            catch { /* dispatcher may be shutting down */ }
        }
        finally
        {
            process.Dispose();
        }
    }

    /// <summary>
    /// Handles the Stop button click to terminate the session.
    /// </summary>
    private async void StopButton_Click(object sender, RoutedEventArgs e)
    {
        await StopSessionAsync();
    }

    /// <summary>
    /// Stops the running session.
    /// </summary>
    public async Task StopSessionAsync()
    {
        if (_session.Status != SessionStatus.Running && _session.Status != SessionStatus.Starting)
            return;

        _cts?.Cancel();

        _session.Status = SessionStatus.Stopped;
        UpdateUI();

        await ConsoleWindowManager.StopProcessAsync(_session.Process, CancellationToken.None);

        // The Process object itself is disposed by MonitorProcessAsync once it
        // observes the exit our stop just caused; disposing it here would race.
        _session.Process = null;
        _session.ConsoleHandle = IntPtr.Zero;
        ConsoleHostControl.ConsoleHandle = IntPtr.Zero;
        ConsoleHostControl.ProcessId = 0;

        UpdateUI();
    }

    /// <summary>
    /// Handles the Explorer button click. In compact headers the same button
    /// is “⋯” and offers all three helper actions.
    /// </summary>
    private void ExplorerButton_Click(object sender, RoutedEventArgs e)
    {
        if (ActualWidth < 600)
        {
            var menu = BuildThemedMenu();

            var exploreItem = new MenuItem { Header = "📂  Open in Explorer" };
            exploreItem.Click += (_, _) => OpenInExplorer();
            menu.Items.Add(exploreItem);

            var terminalItem = new MenuItem { Header = "🖥️  Open terminal here" };
            terminalItem.Click += (_, _) => OpenInTerminal();
            menu.Items.Add(terminalItem);

            var detachItem = new MenuItem
            {
                Header = "🔗  Detach console",
                IsEnabled = DetachButton.IsEnabled
            };
            detachItem.Click += (_, _) => DetachConsole();
            menu.Items.Add(detachItem);

            ExplorerButton.ContextMenu = menu;
            menu.IsOpen = true;
            return;
        }

        OpenInExplorer();
    }

    private void OpenInExplorer()
    {
        string directory = _session.WorkingDirectory.Trim();
        if (string.IsNullOrWhiteSpace(directory))
        {
            MessageBox.Show("No directory selected.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!Directory.Exists(directory))
        {
            MessageBox.Show($"Directory does not exist:\n{directory}", "Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = $"\"{directory}\"",
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open Explorer:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void TerminalButton_Click(object sender, RoutedEventArgs e) => OpenInTerminal();

    private void OpenInTerminal()
    {
        string directory = _session.WorkingDirectory.Trim();
        if (string.IsNullOrWhiteSpace(directory))
        {
            MessageBox.Show("No directory selected.", "Information", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (!Directory.Exists(directory))
        {
            MessageBox.Show($"Directory does not exist:\n{directory}", "Not Found", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            ConsoleWindowManager.OpenShellWindow(directory);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Failed to open terminal:\n{ex.Message}", "Error", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    /// <summary>
    /// Handles the Detach button click to pop out the embedded console to a separate window.
    /// </summary>
    private void DetachButton_Click(object sender, RoutedEventArgs e) => DetachConsole();

    private void DetachConsole()
    {
        // Go through the setter so DetachConsole (window restore + bookkeeping)
        // runs exactly once, and keep the model in sync with the host.
        ConsoleHostControl.ConsoleHandle = IntPtr.Zero;
        ConsoleHostControl.ProcessId = 0;
        _session.ConsoleHandle = IntPtr.Zero;
        DetachButton.IsEnabled = false;
        UpdateUI();
    }

    /// <summary>
    /// Handles dropdown selections: picking an agent sets it for this session.
    /// Agents are added, edited and removed from the header combo.
    /// </summary>
    private void AgentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0) return;

        if (e.AddedItems[0] is string agent)
        {
            _session.AgentName = agent;
        }
    }

    /// <summary>
    /// Resizes the embedded console to fill this control (used after the control
    /// becomes visible again — a hidden HwndHost doesn't track layout changes).
    /// </summary>
    public void ResizeConsole()
    {
        ConsoleHostControl.ResizeConsole();
    }

    /// <summary>Re-applies the configured console font (Settings → console font).</summary>
    public void RefreshConsoleFont() => ConsoleHostControl.ConfigureConsoleFont();

    /// <summary>Sends one submitted line to this session's console (broadcast).</summary>
    public void SendToConsole(string line) => ConsoleHostControl.SendLine(line);

    private void CloseSessionButton_Click(object sender, RoutedEventArgs e)
    {
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    // ——— Header interactions: maximize, drag-reorder, context menu ———

    private void Header_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            // Double-clicking the read-only name is a rename gesture; the rest
            // of the header maximizes the tile.
            if (ReferenceEquals(FindAncestor<TextBox>(e.OriginalSource), SessionNameBox))
            {
                PropertiesRequested?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }

            if (!IsButtonSource(e.OriginalSource) && !IsComboSource(e.OriginalSource))
            {
                HeaderDoubleClicked?.Invoke(this, EventArgs.Empty);
                e.Handled = true;
                return;
            }
        }

        if (e.ButtonState == MouseButtonState.Pressed)
        {
            _dragStartPoint = e.GetPosition(this);
            _dragArmed = !IsButtonSource(e.OriginalSource) && !IsComboSource(e.OriginalSource);
        }
    }

    private void Header_PreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (!_dragArmed || e.LeftButton != MouseButtonState.Pressed) return;

        var position = e.GetPosition(this);
        if (Math.Abs(position.X - _dragStartPoint.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(position.Y - _dragStartPoint.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;

        _dragArmed = false;
        DragDrop.DoDragDrop(this, new DataObject(DragDataFormat, this), DragDropEffects.Move);
    }

    private static bool IsButtonSource(object source) =>
        FindAncestor<ButtonBase>(source) != null;

    private static bool IsComboSource(object source) =>
        FindAncestor<ComboBox>(source) != null;

    private static T? FindAncestor<T>(object source) where T : DependencyObject
    {
        var current = source as DependencyObject;
        while (current != null)
        {
            if (current is T match) return match;
            current = current is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(current)
                : LogicalTreeHelper.GetParent(current);
        }
        return null;
    }

    private void Header_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
    {
        if (e.Handled) return;

        var menu = BuildThemedMenu();

        var propertiesItem = new MenuItem { Header = "✏  Properties…", InputGestureText = "F2" };
        propertiesItem.Click += (_, _) => PropertiesRequested?.Invoke(this, EventArgs.Empty);
        menu.Items.Add(propertiesItem);

        var duplicateItem = new MenuItem { Header = "⧉  Duplicate session" };
        duplicateItem.Click += (_, _) => DuplicateRequested?.Invoke(this, EventArgs.Empty);
        menu.Items.Add(duplicateItem);

        // Folder / agent pickers stay reachable from this menu even when the
        // header is too narrow to show their combo boxes.
        var folderItem = new MenuItem { Header = "📁  Set folder" };
        var folderChoices = PathManager.Entries.Concat(PathManager.RecentEntries).ToList();
        if (folderChoices.Count == 0)
        {
            folderItem.Items.Add(new MenuItem { Header = "No saved folders", IsEnabled = false });
        }
        foreach (var entry in folderChoices)
        {
            var choice = new MenuItem { Header = entry.Name, ToolTip = entry.Path };
            choice.Click += (_, _) => ApplyFolder(entry.Path, entry.Name, markRecent: false);
            folderItem.Items.Add(choice);
        }
        folderItem.Items.Add(new Separator());
        var addFolderItem = new MenuItem { Header = "➕  Add new saved folder…" };
        addFolderItem.Click += (_, _) =>
        {
            var entry = AddEntryDialogs.PromptForFolder(Window.GetWindow(this), _session.Name);
            if (entry == null) return;
            PathManager.AddEntry(entry.Path, entry.Name);
            ApplyFolder(entry.Path, entry.Name, markRecent: false);
        };
        folderItem.Items.Add(addFolderItem);
        menu.Items.Add(folderItem);

        var agentItem = new MenuItem { Header = "🤖  Set agent" };
        foreach (var agent in AgentManager.Agents)
        {
            string choice = agent;
            var agentChoice = new MenuItem
            {
                Header = agent,
                IsCheckable = true,
                IsChecked = string.Equals(_session.AgentName, agent, StringComparison.OrdinalIgnoreCase)
            };
            agentChoice.Click += (_, _) =>
            {
                _session.AgentName = choice;
                SelectAgent(choice);
            };
            agentItem.Items.Add(agentChoice);
        }
        if (agentItem.Items.Count == 0)
            agentItem.Items.Add(new MenuItem { Header = "No agents", IsEnabled = false });
        menu.Items.Add(agentItem);

        menu.Items.Add(new Separator());

        var launchItem = new MenuItem
        {
            Header = "▶  Launch session",
            IsEnabled = _session.CanLaunch && !string.IsNullOrWhiteSpace(_session.WorkingDirectory)
        };
        launchItem.Click += async (_, _) => await LaunchSessionAsync();
        menu.Items.Add(launchItem);

        var stopItem = new MenuItem
        {
            Header = "■  Stop session",
            IsEnabled = _session.IsRunning
        };
        stopItem.Click += async (_, _) => await StopSessionAsync();
        menu.Items.Add(stopItem);

        // Helper actions stay reachable even when the header is too narrow for
        // the per-tile buttons (or their ⋯ menu).
        var exploreItem = new MenuItem { Header = "📂  Open in Explorer" };
        exploreItem.Click += (_, _) => OpenInExplorer();
        menu.Items.Add(exploreItem);

        var terminalItem = new MenuItem { Header = "🖥️  Open terminal here" };
        terminalItem.Click += (_, _) => OpenInTerminal();
        menu.Items.Add(terminalItem);

        var detachItem = new MenuItem
        {
            Header = "🔗  Detach console",
            IsEnabled = DetachButton.IsEnabled
        };
        detachItem.Click += (_, _) => DetachConsole();
        menu.Items.Add(detachItem);

        menu.Items.Add(new Separator());

        var pinItem = new MenuItem
        {
            Header = _session.IsPinned ? "☆  Unpin" : "★  Pin",
            IsCheckable = true,
            IsChecked = _session.IsPinned
        };
        pinItem.Click += (_, _) =>
        {
            _session.IsPinned = !_session.IsPinned;
            RefreshHeader();
        };
        menu.Items.Add(pinItem);

        var colorItem = new MenuItem { Header = "🎨  Color" };
        var noneItem = new MenuItem { Header = "None", IsCheckable = true, IsChecked = !_session.HasColor };
        noneItem.Click += (_, _) => { _session.Color = ""; RefreshHeader(); };
        colorItem.Items.Add(noneItem);
        colorItem.Items.Add(new Separator());
        foreach (var (name, hex) in AccentColors)
        {
            var swatch = new StackPanel { Orientation = Orientation.Horizontal };
            swatch.Children.Add(new Border
            {
                Width = 10,
                Height = 10,
                Margin = new Thickness(0, 0, 6, 0),
                CornerRadius = new CornerRadius(2),
                Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)!)
            });
            swatch.Children.Add(new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center });

            var colorChoice = new MenuItem
            {
                Header = swatch,
                IsCheckable = true,
                IsChecked = string.Equals(_session.Color, hex, StringComparison.OrdinalIgnoreCase)
            };
            colorChoice.Click += (_, _) => { _session.Color = hex; RefreshHeader(); };
            colorItem.Items.Add(colorChoice);
        }
        menu.Items.Add(colorItem);

        menu.Items.Add(new Separator());

        var maximizeItem = new MenuItem { Header = "🔍  Maximize / restore" };
        maximizeItem.Click += (_, _) => MaximizeRequested?.Invoke(this, EventArgs.Empty);
        menu.Items.Add(maximizeItem);

        var closeItem = new MenuItem { Header = "✕  Close session" };
        closeItem.Click += (_, _) => CloseRequested?.Invoke(this, EventArgs.Empty);
        menu.Items.Add(closeItem);

        HeaderBorder.ContextMenu = menu;
        menu.IsOpen = true;
        e.Handled = true;
    }

    // ——— Folder drag-and-drop onto a tile ———

    private void SessionControl_DragOver(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop) && !_session.IsRunning)
        {
            e.Effects = DragDropEffects.Copy;
            HeaderBorder.BorderBrush = ThemeService.Brush("AccentForeground");
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private void SessionControl_DragLeave(object sender, DragEventArgs e)
    {
        HeaderBorder.BorderBrush = Brushes.Transparent;
    }

    private void SessionControl_Drop(object sender, DragEventArgs e)
    {
        HeaderBorder.BorderBrush = Brushes.Transparent;

        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        if (_session.IsRunning) return;

        if (e.Data.GetData(DataFormats.FileDrop) is string[] paths)
        {
            string? folder = paths.FirstOrDefault(Directory.Exists);
            if (folder == null) return;

            ApplyFolder(folder, PathManager.TryGetName(folder), markRecent: true);
            FolderDropped?.Invoke(this, folder);
            e.Handled = true;
        }
    }
}
