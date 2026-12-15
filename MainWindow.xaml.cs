using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using MultiAI.Controls;
using MultiAI.Helpers;
using MultiAI.Models;

namespace MultiAI;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
    private const string TabDragDataFormat = "MultiAI.TabIndex";

    private readonly List<SessionControl> _sessionControls = new();
    private int _currentRows = 2;
    private int _currentCols = 3;
    private int _rebuildGeneration;
    private bool _closePending;
    private bool _closeConfirmed;

    // Tabs view state
    private bool _tabsMode;
    private int _selectedTabIndex;
    private Border? _tabStripPanel;
    private readonly List<Button> _tabButtons = new();

    // Focus mode: one tile maximized in Tiles view (double-click header /
    // Ctrl+1..9). null = normal grid.
    private int? _focusedSessionIndex;

    // The session the mouse last touched, used by F2 / palette session actions
    // when no tab is selected (Tiles view).
    private SessionInfo? _lastActiveSession;

    // Startup: when the behavior is "ask", defer the restore question to Loaded.
    private bool _askRestoreAtStartup;

    // Autosave guards: only write layout.json when the user actually changed
    // the workspace, and never overwrite a config that was just imported.
    private bool _layoutModified;
    private bool _viewStateModified;
    private bool _suppressAutoSave;

    // Sessions whose close flow (confirm → stop → remove) is already running.
    private readonly HashSet<SessionControl> _closingSessions = new();

    // Header agent combo state
    private string _toolbarAgent = "opencode";
    private ComboBoxItem? _addToolbarAgentItem;

    // Dictation state: the console the recording will insert into, captured at
    // recording start (clicking the 🎤 button itself moves WPF focus, so the
    // "focused console" must be resolved before that), plus its SessionControl
    // for the amber target tint.
    private ConsoleHost? _dictationTarget;
    private SessionControl? _dictationTargetControl;

    private static readonly System.Windows.Media.Brush DictateBusyBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6d, 0x2d, 0x2d));

    public MainWindow()
    {
        InitializeComponent();

        // Show the app version in the status bar center.
        VersionText.Text = "v" + UpdateManager.CurrentVersionText;

        // Check GitHub for a newer release once the window is up.
        Loaded += MainWindow_Loaded;

        // Handle Enter key in dimension text boxes
        RowsBox.KeyDown += DimensionBox_KeyDown;
        ColsBox.KeyDown += DimensionBox_KeyDown;

        // The closed presets box shows the display item; the first option in
        // the dropdown is the manual grid size entry.
        PresetsCombo.SelectedItem = GridDisplayItem;

        // Wire up the toolbar agent combo to the shared agent list
        InitToolbarAgentCombo();

        // Sync sessions when saved-folder entries or agents are edited globally
        PathManager.EntryEdited += OnPathEntryEdited;
        AgentManager.AgentRenamed += OnAgentRenamed;

        // Tiles/Tabs switch
        ViewModeSelector.ViewModeChanged += OnViewModeChanged;

        // Dictation (see DictationManager): state drives the 🎤 button, results
        // land in the console captured at recording start.
        DictationManager.StateChanged += DictationManager_StateChanged;
        DictationManager.DictationReady += DictationManager_DictationReady;
        DictationManager.DictationFailed += DictationManager_DictationFailed;
        DictationManager.DictationCancelled += DictationManager_DictationCancelled;

        // Shell shortcuts pressed while an embedded console has focus arrive
        // through ConsoleHost's low-level keyboard hook.
        ConsoleHost.ShellShortcutRequested += OnConsoleShellShortcut;
        ConsoleHost.FocusedHostChanged += OnConsoleFocused;

        // Re-apply theme/fonts/console fonts whenever settings are saved.
        AppSettings.Changed += OnAppSettingsChanged;

        // Try to restore last saved layout according to the startup setting.
        switch (AppSettings.Current.StartupBehavior)
        {
            case "blank":
                TryApplyGridDimensions(2, 3, markModified: false);
                break;
            case "ask":
                // Start with a usable grid; ask about restoring in Loaded so
                // the question appears after the window is visible.
                _askRestoreAtStartup = true;
                TryApplyGridDimensions(2, 3, markModified: false);
                break;
            default:
                if (!TryLoadLayoutOnStartup())
                    TryApplyGridDimensions(2, 3, markModified: false);
                break;
        }

        // Startup work (restore/default grid, combo realization) must never
        // count as a user edit.
        _layoutModified = false;
        _viewStateModified = false;

        // Handle window closing
        Closing += MainWindow_Closing;
    }

    /// <summary>
    /// Hooks the window procedure so maximizing the borderless window
    /// respects the taskbar (work area) instead of covering the full screen.
    /// </summary>
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        if (PresentationSource.FromVisual(this) is HwndSource source)
        {
            source.AddHook(WindowProc);
        }
    }

    private IntPtr WindowProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_GETMINMAXINFO)
        {
            NativeMethods.ApplyWorkAreaToMinMaxInfo(hwnd, lParam);
            handled = true;
        }
        return IntPtr.Zero;
    }

    // ——— Update available ———

    private UpdateInfo? _pendingUpdate;

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        // "Ask at every startup": offer to restore the saved layout once the
        // window is visible. The grid currently holds an empty default layout.
        if (_askRestoreAtStartup)
        {
            _askRestoreAtStartup = false;
            if (LayoutManager.HasSavedLayout)
            {
                var data = LayoutManager.LoadLayout();
                if (data != null)
                {
                    // Zero sessions is a valid saved state (an emptied
                    // workspace), so offer to restore it as well.
                    string detail = data.Sessions.Count == 0
                        ? "the last (empty) workspace"
                        : $"the last layout ({data.Rows}×{data.Columns}, {data.Sessions.Count} sessions)";
                    var answer = MessageBox.Show(this,
                        $"Restore {detail}?",
                        "MultiAI", MessageBoxButton.YesNo, MessageBoxImage.Question);
                    if (answer == MessageBoxResult.Yes)
                        ApplyRestoredLayout(data);
                }
            }
        }

        // Clear leftovers from a previous update before checking for a new one.
        UpdateManager.CleanupStaleTemp();

        if (!AppSettings.Current.CheckForUpdatesOnStartup)
            return;

        _pendingUpdate = await UpdateManager.CheckForUpdateAsync();
        if (_pendingUpdate == null || !IsLoaded)
            return;

        UpdateAvailableLink.Visibility = Visibility.Visible;
        UpdateAvailableLink.ToolTip =
            $"Version {_pendingUpdate.DisplayVersion} is available - click to see what's new";
    }

    private void UpdateAvailableLink_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate != null)
            UpdateDialog.Show(this, _pendingUpdate);
    }

    // ——— Header agent combo ———

    private static TextBlock MakeAddEntryText()
    {
        var text = new TextBlock { Text = "➕ Add new entry" };
        text.SetResourceReference(TextBlock.ForegroundProperty, "AccentForeground");
        return text;
    }

    private void InitToolbarAgentCombo()
    {
        _addToolbarAgentItem = new ComboBoxItem { Content = MakeAddEntryText() };
        var items = new System.Windows.Data.CompositeCollection();
        items.Add(_addToolbarAgentItem);
        items.Add(new System.Windows.Data.CollectionContainer { Collection = AgentManager.Agents });
        ToolbarAgentCombo.ItemsSource = items;

        ToolbarAgentCombo.SelectedItem = AgentManager.Agents.Contains(_toolbarAgent)
            ? _toolbarAgent
            : null;
    }

    /// <summary>
    /// "Add new entry" opens the agent dialog; picking an agent sets the one
    /// used by Launch All.
    /// </summary>
    private void ToolbarAgentCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (e.AddedItems.Count == 0) return;

        if (e.AddedItems[0] is ComboBoxItem item && ReferenceEquals(item, _addToolbarAgentItem))
        {
            var name = AddEntryDialogs.PromptForAgent(Window.GetWindow(this));
            if (name != null)
            {
                AgentManager.AddAgent(name); // no-op when it already exists
                _toolbarAgent = name;
                ToolbarAgentCombo.SelectedItem = AgentManager.Agents.FirstOrDefault(
                    a => a.Equals(name, StringComparison.OrdinalIgnoreCase));
            }
            else
            {
                ToolbarAgentCombo.SelectedItem = AgentManager.Agents.Contains(_toolbarAgent)
                    ? _toolbarAgent
                    : null;
            }
            return;
        }

        if (e.AddedItems[0] is string agent)
        {
            _toolbarAgent = agent;
        }
    }

    /// <summary>
    /// Right-click lists agents; each has Edit and Delete sub-options. Edits
    /// propagate to every session (and this combo) via AgentRenamed.
    /// </summary>
    private void ToolbarAgentCombo_RightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();
        menu.Foreground = ThemeService.Brush("ControlForeground");
        menu.Background = ThemeService.Brush("MenuBackground");
        menu.BorderBrush = ThemeService.Brush("MenuBorder");

        foreach (var agent in AgentManager.Agents)
        {
            var item = new MenuItem { Header = agent };

            var editItem = new MenuItem { Header = "✏  Edit…" };
            editItem.Click += (_, __) =>
            {
                var name = AddEntryDialogs.PromptForAgent(Window.GetWindow(this), agent, editMode: true);
                if (name != null && !name.Equals(agent, StringComparison.OrdinalIgnoreCase))
                {
                    if (!AgentManager.RenameAgent(agent, name))
                    {
                        MessageBox.Show(this, $"An agent named \"{name}\" already exists.", "Edit agent",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
            };

            var deleteItem = new MenuItem { Header = "🗑  Delete" };
            deleteItem.Click += (_, __) =>
            {
                AgentManager.RemoveAgent(agent);
                // sessions using the removed agent fall back to opencode
                foreach (var ctrl in _sessionControls)
                {
                    if (string.Equals(ctrl.Session.AgentName, agent, StringComparison.OrdinalIgnoreCase))
                    {
                        ctrl.Session.AgentName = "opencode";
                        ctrl.RefreshAgentSelection();
                    }
                }
                if (string.Equals(_toolbarAgent, agent, StringComparison.OrdinalIgnoreCase))
                {
                    _toolbarAgent = "opencode";
                    ToolbarAgentCombo.SelectedItem = AgentManager.Agents.Contains("opencode") ? "opencode" : null;
                }
            };

            item.Items.Add(editItem);
            item.Items.Add(deleteItem);
            menu.Items.Add(item);
        }

        ToolbarAgentCombo.ContextMenu = menu;
        menu.IsOpen = true;
        e.Handled = true;
    }

    /// <summary>
    /// A saved folder was edited: update every session that uses it (directory,
    /// label and dropdown selection).
    /// </summary>
    private void OnPathEntryEdited(SavedPathEntry oldEntry, SavedPathEntry newEntry)
    {
        Dispatcher.BeginInvoke(() =>
        {
            foreach (var ctrl in _sessionControls)
            {
                if (string.Equals(ctrl.Session.WorkingDirectory, oldEntry.Path, StringComparison.OrdinalIgnoreCase))
                {
                    ctrl.Session.WorkingDirectory = newEntry.Path;
                    if (!ctrl.Session.IsNameCustomized)
                        ctrl.Session.Name = newEntry.Name;
                    ctrl.RefreshHeader();
                    ctrl.RefreshPathSelection();
                }
            }
        });
    }

    /// <summary>
    /// An agent was renamed: update every session (and this combo) that used it.
    /// </summary>
    private void OnAgentRenamed(string oldName, string newName)
    {
        Dispatcher.BeginInvoke(() =>
        {
            foreach (var ctrl in _sessionControls)
            {
                if (string.Equals(ctrl.Session.AgentName, oldName, StringComparison.OrdinalIgnoreCase))
                {
                    ctrl.Session.AgentName = newName;
                    ctrl.RefreshAgentSelection();
                }
            }
            if (string.Equals(_toolbarAgent, oldName, StringComparison.OrdinalIgnoreCase))
            {
                _toolbarAgent = newName;
                ToolbarAgentCombo.SelectedItem = AgentManager.Agents.Contains(newName) ? newName : null;
            }
        });
    }

    /// <summary>
    /// Re-organizes the grid to rows×cols without closing the open sessions:
    /// every SessionControl keeps its console and is re-flowed into the new
    /// cells, and any leftover cells are filled with new (stopped) windows.
    /// Refuses when the new grid has fewer windows than open sessions.
    /// Returns true when the new dimensions were applied.
    /// </summary>
    private bool TryApplyGridDimensions(int rows, int cols, bool markModified = true)
    {
        int open = _sessionControls.Count;
        if (open > rows * cols)
        {
            MessageBox.Show(
                $"Can't apply a {rows}×{cols} grid: it only has {rows * cols} windows, " +
                $"but {open} sessions are open. Close some sessions first or choose a larger grid.",
                "Grid Too Small",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }

        // Applying a grid lays out every tile; leave focus mode so sessions
        // created to fill the new cells are visible.
        if (_focusedSessionIndex.HasValue)
        {
            _focusedSessionIndex = null;
            ConsoleHost.FocusModeActive = false;
        }

        _currentRows = rows;
        _currentCols = cols;
        RowsBox.Text = rows.ToString();
        ColsBox.Text = cols.ToString();
        GridDisplayItem.Content = $"{rows}×{cols}";

        // Fill the cells the open sessions leave over with new windows.
        int total = rows * cols;
        for (int i = open; i < total; i++)
        {
            var session = new SessionInfo
            {
                Name = $"Session {i / cols + 1}-{i % cols + 1}",
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };

            AddSessionControl(session, i / cols, i % cols);
        }

        RefreshViewLayout();
        UpdateSessionCount();
        UpdateStatusBar($"Grid: {rows}×{cols} ({total} sessions)");
        if (markModified) _layoutModified = true;
        return true;
    }

    /// <summary>
    /// Removes all session controls from the grid and unsubscribes their handlers.
    /// </summary>
    private void ClearGrid()
    {
        foreach (var ctrl in _sessionControls)
        {
            ctrl.Session.PropertyChanged -= OnSessionStatusChanged;
        }
        _sessionControls.Clear();
        _lastActiveSession = null;
        if (_focusedSessionIndex.HasValue)
        {
            _focusedSessionIndex = null;
            ConsoleHost.FocusModeActive = false;
        }

        _tabStripPanel = null;
        _tabButtons.Clear();

        SessionsGrid.Children.Clear();
        SessionsGrid.RowDefinitions.Clear();
        SessionsGrid.ColumnDefinitions.Clear();
    }

    /// <summary>
    /// Creates a SessionControl for the session and places it in the given grid cell.
    /// </summary>
    private void AddSessionControl(SessionInfo session, int row, int col)
    {
        session.PropertyChanged += OnSessionStatusChanged;

        var control = new SessionControl(session) { Margin = new Thickness(2) };
        control.CloseRequested += OnSessionCloseRequested;
        control.HeaderDoubleClicked += OnSessionHeaderDoubleClicked;
        control.PropertiesRequested += OnSessionPropertiesRequested;
        control.DuplicateRequested += OnSessionDuplicateRequested;
        control.MaximizeRequested += OnSessionHeaderDoubleClicked;
        control.FolderDropped += OnSessionFolderDropped;
        control.PreviewMouseDown += (_, _) => _lastActiveSession = control.Session;
        System.Windows.Automation.AutomationProperties.SetAutomationId(control, "SessionCell");
        Grid.SetRow(control, row);
        Grid.SetColumn(control, col);

        _sessionControls.Add(control);
        SessionsGrid.Children.Add(control);
    }

    /// <summary>
    /// Resizes a session's embedded console after layout settles. Needed when a
    /// session becomes visible again (tab switch / view switch): a hidden
    /// HwndHost doesn't track layout changes, so its console window would keep
    /// its old size until the user clicked into it.
    /// </summary>
    private void ResizeControlConsole(SessionControl ctrl)
    {
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
            new Action(() => ctrl.ResizeConsole()));
    }

    // ——— Tiles / Tabs view switching ———
    //
    // SessionControls are never moved between containers or removed from
    // SessionsGrid: doing that would unload their ConsoleHost (an HwndHost) and
    // destroy + rebuild the hosted console window, visibly detaching every shell.
    // Instead both modes only change the grid definitions and per-control
    // visibility — a Hidden HwndHost simply hides its HWND while the console
    // process keeps running and buffering output.

    /// <summary>
    /// Re-applies the layout for the current view mode (tiles grid or tabs).
    /// </summary>
    private void RefreshViewLayout()
    {
        if (_tabsMode)
            ApplyTabsLayout();
        else
            ApplyTilesLayout();
    }

    /// <summary>
    /// Lays the sessions out as a rows×cols grid, all visible.
    /// </summary>
    private void ApplyTilesLayout()
    {
        RemoveTabStrip();

        if (_focusedSessionIndex.HasValue)
        {
            if (_focusedSessionIndex.Value >= _sessionControls.Count)
            {
                _focusedSessionIndex = null;
                ConsoleHost.FocusModeActive = false;
            }
            else
            {
                ApplyFocusLayout();
                return;
            }
        }

        // Invariant: the grid must have room for every session, even if the
        // remembered dimensions went stale (e.g. tabs were added while the
        // tile grid wasn't rebuilt).
        _currentCols = Math.Max(1, _currentCols);
        int neededRows = (int)Math.Ceiling(_sessionControls.Count / (double)_currentCols);
        if (_currentRows < neededRows) _currentRows = neededRows;

        SessionsGrid.RowDefinitions.Clear();
        SessionsGrid.ColumnDefinitions.Clear();

        for (int r = 0; r < _currentRows; r++)
            SessionsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        for (int c = 0; c < _currentCols; c++)
            SessionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (int i = 0; i < _sessionControls.Count; i++)
        {
            var ctrl = _sessionControls[i];
            Grid.SetRow(ctrl, i / _currentCols);
            Grid.SetColumn(ctrl, i % _currentCols);
            System.Windows.Controls.Panel.SetZIndex(ctrl, 0);
            ctrl.Visibility = Visibility.Visible;
            ResizeControlConsole(ctrl);
        }
    }

    // ——— Focus mode (maximize one tile) ———

    private void OnSessionHeaderDoubleClicked(object? sender, EventArgs e)
    {
        if (sender is SessionControl ctrl)
            ToggleFocusMode(ctrl);
    }

    /// <summary>
    /// Maximizes one tile (Tiles view) or selects the tab (Tabs view).
    /// </summary>
    private void ToggleFocusMode(SessionControl ctrl)
    {
        if (_tabsMode)
        {
            int index = _sessionControls.IndexOf(ctrl);
            if (index >= 0) SelectTab(index);
            return;
        }

        if (_focusedSessionIndex.HasValue &&
            _focusedSessionIndex.Value < _sessionControls.Count &&
            _sessionControls[_focusedSessionIndex.Value] == ctrl)
        {
            ExitFocusMode();
        }
        else
        {
            EnterFocusMode(ctrl);
        }
    }

    private void EnterFocusMode(SessionControl ctrl)
    {
        int index = _sessionControls.IndexOf(ctrl);
        if (index < 0) return;

        _focusedSessionIndex = index;
        _lastActiveSession = ctrl.Session;
        ConsoleHost.FocusModeActive = true;
        ApplyFocusLayout(focusConsole: true);
        UpdateStatusBar($"Focus: \"{ctrl.Session.DisplayLabel}\" — Esc or double-click the header to restore");
    }

    /// <summary>Single visible tile filling the whole grid; the rest stay alive.</summary>
    private void ApplyFocusLayout(bool focusConsole = false)
    {
        int index = _focusedSessionIndex ?? -1;
        if (index < 0 || index >= _sessionControls.Count)
        {
            _focusedSessionIndex = null;
            ConsoleHost.FocusModeActive = false;
            RefreshViewLayout();
            return;
        }

        SessionsGrid.RowDefinitions.Clear();
        SessionsGrid.ColumnDefinitions.Clear();
        SessionsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        SessionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        for (int i = 0; i < _sessionControls.Count; i++)
        {
            var ctrl = _sessionControls[i];
            Grid.SetRow(ctrl, 0);
            Grid.SetColumn(ctrl, 0);
            System.Windows.Controls.Panel.SetZIndex(ctrl, i == index ? 1 : 0);
            ctrl.Visibility = i == index ? Visibility.Visible : Visibility.Hidden;
        }

        ResizeControlConsole(_sessionControls[index]);

        if (focusConsole)
        {
            var focused = _sessionControls[index];
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(() => focused.ConsoleHostControlInstance.FocusConsole()));
        }
    }

    private void ExitFocusMode()
    {
        if (!_focusedSessionIndex.HasValue) return;
        _focusedSessionIndex = null;
        ConsoleHost.FocusModeActive = false;
        RefreshViewLayout();
        UpdateStatusBar(_tabsMode
            ? $"Tabs ({_sessionControls.Count} sessions)"
            : $"Grid: {_currentRows}×{_currentCols} ({_sessionControls.Count} sessions)");
    }

    /// <summary>
    /// Lays the sessions out as a single visible shell on the left with a tab
    /// strip listing every session on the right.
    /// </summary>
    private void ApplyTabsLayout()
    {
        // Focus mode is a Tiles-view concept; leaving it when flipping views.
        _focusedSessionIndex = null;
        ConsoleHost.FocusModeActive = false;

        SessionsGrid.RowDefinitions.Clear();
        SessionsGrid.ColumnDefinitions.Clear();
        SessionsGrid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        SessionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SessionsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(210) });

        if (_sessionControls.Count == 0)
        {
            RemoveTabStrip();
            return;
        }

        _selectedTabIndex = Math.Clamp(_selectedTabIndex, 0, _sessionControls.Count - 1);

        // Every control shares the content cell; only the selected one is visible.
        for (int i = 0; i < _sessionControls.Count; i++)
        {
            var ctrl = _sessionControls[i];
            Grid.SetRow(ctrl, 0);
            Grid.SetColumn(ctrl, 0);
        }

        BuildTabStrip();
    }

    /// <summary>
    /// Builds the right-hand tab strip (one tab per session, showing its name,
    /// star/tag/color and status) and applies the current tab selection.
    /// Tabs can be dragged to reorder the sessions.
    /// </summary>
    private void BuildTabStrip()
    {
        RemoveTabStrip();

        _tabStripPanel = new Border
        {
            Background = ThemeService.Brush("PanelBackground"),
            BorderBrush = ThemeService.Brush("PanelBorder"),
            BorderThickness = new Thickness(1, 0, 0, 0),
        };
        Grid.SetRow(_tabStripPanel, 0);
        Grid.SetColumn(_tabStripPanel, 1);

        var tabsHost = new StackPanel { AllowDrop = true };

        for (int i = 0; i < _sessionControls.Count; i++)
        {
            var ctrl = _sessionControls[i];
            var session = ctrl.Session;

            var dot = new Border { Style = (Style)FindResource("SessionStatusDot") };

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(dot);

            if (session.HasColor)
            {
                try
                {
                    content.Children.Add(new Border
                    {
                        Width = 3,
                        Height = 16,
                        CornerRadius = new CornerRadius(1),
                        Margin = new Thickness(0, 0, 6, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(session.Color)!)
                    });
                }
                catch { /* ignore invalid color */ }
            }

            var label = new TextBlock
            {
                FontSize = AppSettings.Current.UiFontSize - 1,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0)
            };
            label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(SessionInfo.DisplayLabel)));

            content.Children.Add(label);

            var tab = new Button
            {
                Content = content,
                DataContext = session,
                Style = (Style)FindResource("TabStripItemStyle"),
                ToolTip = BuildSessionTooltip(session)
            };
            tab.Click += (_, _) => SelectTab(_sessionControls.IndexOf(ctrl));
            tab.PreviewMouseRightButtonUp += (_, e) =>
            {
                ShowTabMenu(tab, ctrl);
                e.Handled = true;
            };

            // Drag to reorder: press records the point, move past the threshold
            // starts a drag carrying the source index.
            Point dragStart = default;
            bool armed = false;
            tab.PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed) return;
                dragStart = e.GetPosition(tab);
                armed = true;
            };
            tab.PreviewMouseMove += (_, e) =>
            {
                if (!armed || e.LeftButton != MouseButtonState.Pressed) return;
                var position = e.GetPosition(tab);
                if (Math.Abs(position.X - dragStart.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(position.Y - dragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
                    return;
                armed = false;
                int from = _sessionControls.IndexOf(ctrl);
                if (from < 0) return;
                DragDrop.DoDragDrop(tab, new DataObject(TabDragDataFormat, from), DragDropEffects.Move);
            };

            _tabButtons.Add(tab);
            tabsHost.Children.Add(tab);
        }

        tabsHost.PreviewDragOver += (_, e) =>
        {
            if (e.Data.GetDataPresent(TabDragDataFormat))
            {
                e.Effects = DragDropEffects.Move;
                e.Handled = true;
            }
        };
        tabsHost.Drop += (sender, e) =>
        {
            if (!e.Data.GetDataPresent(TabDragDataFormat)) return;
            if (e.Data.GetData(TabDragDataFormat) is not int from) return;
            if (from < 0 || from >= _sessionControls.Count) return;

            var host = (StackPanel)sender;
            var dropPoint = e.GetPosition(host);
            int targetIndex = host.Children.Count - 1;
            bool insertBefore = true;
            for (int i = 0; i < host.Children.Count; i++)
            {
                if (host.Children[i] is not FrameworkElement child) continue;
                double top = child.TranslatePoint(new Point(0, 0), host).Y;
                double middle = top + child.ActualHeight / 2;
                if (dropPoint.Y < middle)
                {
                    targetIndex = i;
                    insertBefore = true;
                    break;
                }
                targetIndex = i;
                insertBefore = false;
            }

            // Keep the drop target's session as the anchor, then apply the
            // before/after intent on the list without the source.
            if (targetIndex < 0 || targetIndex >= _sessionControls.Count) return;
            var sourceCtrl = _sessionControls[from];
            var targetCtrl = _sessionControls[targetIndex];
            MoveSessionTo(sourceCtrl, targetCtrl, insertAfter: !insertBefore);
            e.Handled = true;
        };

        _tabStripPanel.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = tabsHost
        };
        SessionsGrid.Children.Add(_tabStripPanel);

        UpdateTabSelection();
    }

    private string BuildSessionTooltip(SessionInfo session)
    {
        var lines = new List<string> { session.DisplayLabel };
        if (!string.IsNullOrWhiteSpace(session.Notes)) lines.Add(session.Notes);
        if (!string.IsNullOrWhiteSpace(session.Tag)) lines.Add($"Tag: {session.Tag}");
        if (!string.IsNullOrWhiteSpace(session.WorkingDirectory)) lines.Add(session.WorkingDirectory);
        lines.Add($"{session.StatusText}");
        if (session.IsPinned) lines.Add("Pinned — kept by “Remove All Closed”.");
        return string.Join("\n", lines);
    }

    private void ShowTabMenu(Button tab, SessionControl ctrl)
    {
        var menu = new ContextMenu
        {
            Foreground = ThemeService.Brush("ControlForeground"),
            Background = ThemeService.Brush("MenuBackground")
        };

        var propertiesItem = new MenuItem { Header = "✏  Properties…", InputGestureText = "F2" };
        propertiesItem.Click += (_, _) => ShowSessionProperties(ctrl);
        menu.Items.Add(propertiesItem);

        var duplicateItem = new MenuItem { Header = "⧉  Duplicate session" };
        duplicateItem.Click += (_, _) => DuplicateSession(ctrl);
        menu.Items.Add(duplicateItem);

        var pinItem = new MenuItem
        {
            Header = ctrl.Session.IsPinned ? "☆  Unpin" : "★  Pin",
            IsCheckable = true,
            IsChecked = ctrl.Session.IsPinned
        };
        pinItem.Click += (_, _) =>
        {
            ctrl.Session.IsPinned = !ctrl.Session.IsPinned;
            BuildTabStrip();
        };
        menu.Items.Add(pinItem);

        menu.Items.Add(new Separator());

        var closeItem = new MenuItem { Header = "✕  Close session" };
        closeItem.Click += (_, _) => OnSessionCloseRequested(ctrl, EventArgs.Empty);
        menu.Items.Add(closeItem);

        tab.ContextMenu = menu;
        menu.IsOpen = true;
    }

    /// <summary>
    /// Moves one session next to another (drag reorder). Index bookkeeping is
    /// done on the control list, so grid cells re-flow afterwards.
    /// </summary>
    private void MoveSessionTo(SessionControl source, SessionControl target, bool insertAfter)
    {
        if (ReferenceEquals(source, target)) return;

        int from = _sessionControls.IndexOf(source);
        if (from < 0) return;

        // Remember which session is selected before the list is mutated, so a
        // drag of a non-selected tab does not change the displayed session.
        SessionControl? selectedCtrl = _tabsMode &&
            _selectedTabIndex >= 0 && _selectedTabIndex < _sessionControls.Count
            ? _sessionControls[_selectedTabIndex]
            : null;

        _sessionControls.RemoveAt(from);
        int targetIndex = _sessionControls.IndexOf(target);
        if (targetIndex < 0)
        {
            _sessionControls.Insert(Math.Min(from, _sessionControls.Count), source);
            return;
        }

        int insertIndex = insertAfter ? targetIndex + 1 : targetIndex;
        insertIndex = Math.Clamp(insertIndex, 0, _sessionControls.Count);
        _sessionControls.Insert(insertIndex, source);

        if (_tabsMode)
        {
            _selectedTabIndex = selectedCtrl == null
                ? 0
                : Math.Max(0, _sessionControls.IndexOf(selectedCtrl));
        }

        _layoutModified = true;
        RefreshViewLayout();
        UpdateStatusBar($"Moved \"{source.Session.DisplayLabel}\" (session {_sessionControls.IndexOf(source) + 1} of {_sessionControls.Count}).");
    }

    // ——— Tile drag-and-drop reorder ———

    private void SessionsGrid_PreviewDragOver(object sender, DragEventArgs e)
    {
        if (!_tabsMode && !_focusedSessionIndex.HasValue &&
            e.Data.GetDataPresent(SessionControl.DragDataFormat))
        {
            e.Effects = DragDropEffects.Move;
            e.Handled = true;
        }
    }

    private void SessionsGrid_PreviewDrop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(SessionControl.DragDataFormat)) return;
        if (e.Data.GetData(SessionControl.DragDataFormat) is not SessionControl source) return;

        e.Handled = true;
        if (_tabsMode || _focusedSessionIndex.HasValue) return;

        var target = FindSessionControlAt(e.GetPosition(SessionsGrid));
        if (target == null || ReferenceEquals(target, source)) return;

        // Dragging onto a lower tile lands after it; onto a higher tile, before it.
        bool insertAfter = _sessionControls.IndexOf(source) < _sessionControls.IndexOf(target);
        MoveSessionTo(source, target, insertAfter);
    }

    private SessionControl? FindSessionControlAt(Point point)
    {
        foreach (var ctrl in _sessionControls)
        {
            if (!ctrl.IsVisible) continue;
            var origin = ctrl.TranslatePoint(new Point(0, 0), SessionsGrid);
            var bounds = new Rect(origin, ctrl.RenderSize);
            if (bounds.Contains(point)) return ctrl;
        }
        return null;
    }

    private void RemoveTabStrip()
    {
        if (_tabStripPanel != null)
            SessionsGrid.Children.Remove(_tabStripPanel);
        _tabStripPanel = null;
        _tabButtons.Clear();
    }

    /// <summary>
    /// Selects the session at the given index in Tabs view: shows its shell,
    /// hides the others, highlights the tab.
    /// </summary>
    private void SelectTab(int index, bool focusConsole = true)
    {
        if (!_tabsMode || _sessionControls.Count == 0) return;
        _selectedTabIndex = Math.Clamp(index, 0, _sessionControls.Count - 1);
        _viewStateModified = true; // the selected tab is persisted
        UpdateTabSelection(focusConsole);
        UpdateStatusBar($"Tabs: \"{_sessionControls[_selectedTabIndex].Session.DisplayLabel}\" " +
                        $"({_selectedTabIndex + 1}/{_sessionControls.Count})");
    }

    /// <summary>
    /// Applies the selected tab's state: the selected SessionControl becomes
    /// visible at full size (like a 1×1 tile), the rest stay hidden but alive.
    /// When <paramref name="focusConsole"/> is set the console receives
    /// keyboard focus, so switching sessions with a shortcut is immediately
    /// typeable (the previous console was hidden and lost the focus).
    /// </summary>
    private void UpdateTabSelection(bool focusConsole = false)
    {
        for (int i = 0; i < _sessionControls.Count; i++)
        {
            bool selected = i == _selectedTabIndex;
            var ctrl = _sessionControls[i];

            System.Windows.Controls.Panel.SetZIndex(ctrl, selected ? 1 : 0);
            ctrl.Visibility = selected ? Visibility.Visible : Visibility.Hidden;

            if (i < _tabButtons.Count)
                _tabButtons[i].Background = selected
                    ? ThemeService.Brush("TabSelectedBackground")
                    : ThemeService.Brush("TabIdleBackground");
        }

        // The newly visible console kept its old size while hidden — resize it
        // to fill the container now, without waiting for a click.
        if (_selectedTabIndex >= 0 && _selectedTabIndex < _sessionControls.Count)
        {
            var selectedControl = _sessionControls[_selectedTabIndex];
            _lastActiveSession = selectedControl.Session;
            ResizeControlConsole(selectedControl);

            if (focusConsole)
            {
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                    new Action(() => selectedControl.ConsoleHostControlInstance.FocusConsole()));
            }
        }
    }

    /// <summary>
    /// Handles the Tiles/Tabs toggle.
    /// </summary>
    private void OnViewModeChanged(bool tabs)
    {
        if (_tabsMode == tabs) return;
        _tabsMode = tabs;
        _viewStateModified = true; // view mode + selected tab persist across restarts

        RefreshViewLayout();

        if (tabs && _sessionControls.Count > 0)
        {
            // The visible console should accept typing right away (the view
            // toggle itself holds WPF focus after the click).
            var selectedControl = _sessionControls[
                Math.Clamp(_selectedTabIndex, 0, _sessionControls.Count - 1)];
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(() => selectedControl.ConsoleHostControlInstance.FocusConsole()));
        }
        else if (!tabs && _sessionControls.Count > 0)
        {
            // Switching back to Tiles also hands typing focus to the tile the
            // user was last working in.
            var target = CurrentSessionControl() ?? _sessionControls[0];
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(() => target.ConsoleHostControlInstance.FocusConsole()));
        }

        if (tabs && _sessionControls.Count > 0)
            UpdateStatusBar($"Tabs: \"{_sessionControls[_selectedTabIndex].Session.DisplayLabel}\" " +
                            $"({_selectedTabIndex + 1}/{_sessionControls.Count})");
        else if (!tabs)
            UpdateStatusBar($"Grid: {_currentRows}×{_currentCols} ({_sessionControls.Count} sessions)");
    }

    /// <summary>
    /// Clears the grid and rebuilds it from saved layout data.
    /// </summary>
    private void ApplyLayout(LayoutData data)
    {
        int rows = Math.Max(1, data.Rows);
        int cols = Math.Max(1, data.Columns);

        ClearGrid();

        _currentRows = rows;
        _currentCols = cols;
        RowsBox.Text = rows.ToString();
        ColsBox.Text = cols.ToString();
        GridDisplayItem.Content = $"{rows}×{cols}";

        // A hand-edited or stale layout may hold more sessions than the grid has
        // cells for; extra ones would be placed in non-existent rows. Ignore them.
        int cellCount = Math.Min(data.Sessions.Count, rows * cols);
        for (int i = 0; i < cellCount; i++)
        {
            int row = i / cols;
            int col = i % cols;
            var config = data.Sessions[i];

            var session = new SessionInfo
            {
                Name = config.Name ?? "",
                WorkingDirectory = config.WorkingDirectory ?? "",
                AgentName = string.IsNullOrWhiteSpace(config.AgentName) ? "opencode" : config.AgentName,
                Notes = config.Notes ?? "",
                Tag = config.Tag ?? "",
                Color = config.Color ?? "",
                IsPinned = config.IsPinned,
                IsNameCustomized = config.IsNameCustomized
            };

            AddSessionControl(session, row, col);
        }

        RefreshViewLayout();
        UpdateSessionCount();

        // Loading a layout is not a user edit; callers that should make it
        // sticky (Load button) mark it explicitly. This also absorbs the
        // combo-box selection events raised while controls are realized.
        _layoutModified = false;
        _viewStateModified = false;
    }

    /// <summary>
    /// Handles the Apply button in the presets dropdown: validates the manual
    /// grid size, applies it, closes the dropdown and shows the active size
    /// in the closed box.
    /// </summary>
    private void ApplyGridButton_Click(object sender, RoutedEventArgs e)
    {
        if (!int.TryParse(RowsBox.Text, out int rows) || rows < 1 || rows > 10)
        {
            MessageBox.Show("Rows must be between 1 and 10.", "Invalid Input",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            RowsBox.Focus();
            return;
        }

        if (!int.TryParse(ColsBox.Text, out int cols) || cols < 1 || cols > 10)
        {
            MessageBox.Show("Columns must be between 1 and 10.", "Invalid Input",
                MessageBoxButton.OK, MessageBoxImage.Warning);
            ColsBox.Focus();
            return;
        }

        if (TryApplyGridDimensions(rows, cols))
        {
            PresetsCombo.IsDropDownOpen = false;
        }
    }

        private bool _updatingPresetSelection;

        /// <summary>
        /// Handles preset selection from the dropdown; resets to the display
        /// item. The first option is the manual entry row — selecting it is
        /// never meaningful, so it just restores the display selection.
        /// </summary>
        private void PresetsCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_updatingPresetSelection)
                return;
            if (PresetsCombo.SelectedItem == GridDisplayItem)
                return; // initial state or the reset after a pick

            _updatingPresetSelection = true;
            try
            {
                if (PresetsCombo.SelectedItem == CustomGridItem)
                {
                    PresetsCombo.SelectedItem = GridDisplayItem;
                    return;
                }

                if (PresetsCombo.SelectedItem is ComboBoxItem item && item.Tag is string tag)
                {
                    var parts = tag.Split(',');
                    if (parts.Length == 2 &&
                        int.TryParse(parts[0], out int rows) &&
                        int.TryParse(parts[1], out int cols))
                    {
                        TryApplyGridDimensions(rows, cols);
                    }
                }

                PresetsCombo.SelectedItem = GridDisplayItem; // back to display for the next pick
            }
            finally
            {
                _updatingPresetSelection = false;
            }
        }

        /// <summary>
        /// Clicks on the manual-entry row must not select its ComboBoxItem —
        /// that would close the dropdown before the user can type. Clicks on
        /// the text boxes and Apply are passed through so they work normally.
        /// </summary>
        private void CustomGridRow_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            DependencyObject? source = e.OriginalSource as DependencyObject;
            while (source != null && !ReferenceEquals(source, sender))
            {
                if (source is System.Windows.Controls.TextBox ||
                    source is System.Windows.Controls.Primitives.ButtonBase)
                    return;
                source = System.Windows.Media.VisualTreeHelper.GetParent(source);
            }
            e.Handled = true;
        }

        /// <summary>
        /// Adds a new session. In tile view, sessions flow left-to-right with up
        /// to 4 per row — adding one window appends it after the last filled
        /// cell, so the 5th window sits alone on the second row, the 9th alone
        /// on the third, etc. In tabs view it appends a new tab.
        /// </summary>
        private void NewWindowButton_Click(object sender, RoutedEventArgs e)
        {
            AddNewSession();
        }

        private void AddNewSession()
        {
            int n = _sessionControls.Count + 1;
            var session = new SessionInfo
            {
                Name = $"Session {n}",
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };

            if (!_tabsMode)
            {
                // Match the historic row-column naming (Session 1-1, 1-2, …).
                int cols = Math.Max(Math.Min(4, n), _currentCols);
                int index = _sessionControls.Count;
                session.Name = $"Session {index / cols + 1}-{index % cols + 1}";
            }

            AppendSession(session, selectNewTab: _tabsMode);
            UpdateStatusBar(_tabsMode
                ? $"Added tab {_sessionControls.Count}"
                : $"Grid: {_currentRows}×{_currentCols} ({_sessionControls.Count} sessions)");
        }

        /// <summary>
        /// Appends a session, growing the remembered grid so Tiles view can show
        /// it (up to 4 per row, or the wider applied layout). In Tabs view the
        /// new session becomes the selected tab.
        /// </summary>
        private void AppendSession(SessionInfo session, bool selectNewTab)
        {
            _layoutModified = true;
            int n = _sessionControls.Count + 1;

            // A focused tile hides every other session; adding one there would
            // look like nothing happened. Restore the grid so the new session
            // (or tab) is actually visible.
            if (!_tabsMode && _focusedSessionIndex.HasValue)
            {
                _focusedSessionIndex = null;
                ConsoleHost.FocusModeActive = false;
            }

            if (_tabsMode)
            {
                // Grow the remembered grid exactly like the tile path does, so
                // switching back to Tiles shows every session (a 1x2 base grid
                // with 3 tabs must become 1x3, not drop the third session).
                int tabCols = Math.Min(4, n);
                if (_currentCols > tabCols) tabCols = _currentCols; // keep wider applied layouts
                _currentCols = tabCols;
                _currentRows = (int)Math.Ceiling(n / (double)tabCols);

                AddSessionControl(session, 0, 0);
                RefreshViewLayout();
                if (selectNewTab) SelectTab(n - 1);
            }
            else
            {
                int newCols = Math.Min(4, n);
                if (_currentCols > newCols) newCols = _currentCols; // keep wider applied layouts
                int newRows = (int)Math.Ceiling(n / (double)newCols);

                int i = _sessionControls.Count;
                AddSessionControl(session, i / newCols, i % newCols);

                _currentCols = newCols;
                _currentRows = newRows;
                RefreshViewLayout();
            }

            UpdateSessionCount();
        }

        /// <summary>
        /// Handles the ✕ on a session: confirm, stop it if running, remove the cell
        /// and re-flow the grid (a fully empty row disappears).
        /// </summary>
        private async void OnSessionCloseRequested(object? sender, EventArgs e)
        {
            if (sender is not SessionControl ctrl) return;
            if (!_closingSessions.Add(ctrl)) return; // a close for this tile is already in flight

            try
            {
                var session = ctrl.Session;

                if (AppSettings.Current.ConfirmOnClose)
                {
                    var result = MessageBox.Show(
                        session.IsRunning
                            ? $"\"{session.DisplayLabel}\" is still running.\nStop it and close this session?"
                            : $"Close \"{session.DisplayLabel}\"?",
                        "Close Session",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (result != MessageBoxResult.Yes)
                        return;
                }

                if (session.IsRunning)
                    await ctrl.StopSessionAsync();

                RemoveSessionControl(ctrl);
                _layoutModified = true;
                ReflowGridAfterRemoval();
                UpdateStatusBar($"Session closed. Grid: {_currentRows}×{_currentCols} ({_sessionControls.Count} sessions)");
            }
            finally
            {
                _closingSessions.Remove(ctrl);
            }
        }

    /// <summary>
    /// Unhooks a session's handlers and removes its control from the grid.
    /// Call ReflowGridAfterRemoval afterwards to close the gap.
    /// </summary>
    private void RemoveSessionControl(SessionControl ctrl)
    {
        ctrl.Session.PropertyChanged -= OnSessionStatusChanged;
        ctrl.CloseRequested -= OnSessionCloseRequested;
        ctrl.HeaderDoubleClicked -= OnSessionHeaderDoubleClicked;
        ctrl.PropertiesRequested -= OnSessionPropertiesRequested;
        ctrl.DuplicateRequested -= OnSessionDuplicateRequested;
        ctrl.MaximizeRequested -= OnSessionHeaderDoubleClicked;
        ctrl.FolderDropped -= OnSessionFolderDropped;
        if (_lastActiveSession == ctrl.Session) _lastActiveSession = null;

        // Keep the same session selected in Tabs view when an earlier tab is
        // removed: removing before the selected tab shifts its index down.
        int removedIndex = _sessionControls.IndexOf(ctrl);
        _sessionControls.Remove(ctrl);
        if (_tabsMode && removedIndex >= 0)
        {
            if (removedIndex < _selectedTabIndex) _selectedTabIndex--;
            _selectedTabIndex = Math.Clamp(_selectedTabIndex, 0,
                Math.Max(0, _sessionControls.Count - 1));
        }

        SessionsGrid.Children.Remove(ctrl);
    }

    /// <summary>
    /// Re-flows the grid after session removal: columns collapse to the session
    /// count (rows follow), so e.g. closing one of three windows leaves two
    /// filling the whole row.
    /// </summary>
    private void ReflowGridAfterRemoval()
    {
        _focusedSessionIndex = null;
        ConsoleHost.FocusModeActive = false;

        _currentCols = Math.Max(1, Math.Min(_currentCols, _sessionControls.Count));
        _currentRows = Math.Max(1,
            (int)Math.Ceiling(_sessionControls.Count / (double)Math.Max(1, _currentCols)));

        if (_tabsMode && _selectedTabIndex >= _sessionControls.Count)
            _selectedTabIndex = Math.Max(0, _sessionControls.Count - 1);

        RefreshViewLayout();
        UpdateSessionCount();
    }

    /// <summary>
    /// Handles Enter key in dimension text boxes to apply grid.
    /// </summary>
    private void DimensionBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            ApplyGridButton_Click(sender, e);
            e.Handled = true;
        }
    }

    /// <summary>
    /// Launches all stopped sessions.
    /// </summary>
    private async void LaunchAllButton_Click(object sender, RoutedEventArgs e)
    {
        await LaunchAllSessionsAsync();
    }

    private async Task LaunchAllSessionsAsync()
    {
        string agent = string.IsNullOrWhiteSpace(_toolbarAgent) ? "opencode" : _toolbarAgent;

        int launched = 0;
        var tasks = new List<Task>();

        foreach (var control in _sessionControls)
        {
            if (control.Session.CanLaunch)
            {
                control.SetAgent(agent);
                tasks.Add(control.LaunchSessionAsync());
                launched++;
            }
        }

        if (launched == 0)
        {
            MessageBox.Show("No sessions available to launch.", "Launch All",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        UpdateStatusBar($"Launching {launched} session(s)...");
        await Task.WhenAll(tasks);
        UpdateStatusBar($"Launched {launched} session(s).");
    }

    /// <summary>
    /// Handles the Stop All button click.
    /// </summary>
    private async void ClearAllButton_Click(object sender, RoutedEventArgs e)
    {
        var running = _sessionControls.Where(c => c.Session.IsRunning).ToList();
        if (running.Count == 0)
        {
            MessageBox.Show("No running sessions to stop.", "Stop All",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        await StopAllSessionsAsync();
        UpdateStatusBar("All sessions stopped.");
    }

    /// <summary>
    /// Handles the Remove All Closed button click: removes every session that
    /// is not running (Stopped or Error). Running sessions are kept.
    /// </summary>
    private void RemoveClosedButton_Click(object sender, RoutedEventArgs e)
    {
        var closed = _sessionControls
            .Where(c => !c.Session.IsRunning && !c.Session.IsPinned)
            .ToList();
        if (closed.Count == 0)
        {
            MessageBox.Show("No closed sessions to remove.\nRunning and pinned sessions are kept.",
                "Remove All Closed", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            $"Remove {closed.Count} closed session(s)?\nRunning and pinned sessions are not affected.",
            "Remove All Closed",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
            return;

        foreach (var ctrl in closed)
            RemoveSessionControl(ctrl);

        _layoutModified = true;
        ReflowGridAfterRemoval();
        UpdateStatusBar($"Removed {closed.Count} session(s). " +
                        $"Grid: {_currentRows}×{_currentCols} ({_sessionControls.Count} sessions)");
    }

    /// <summary>
    /// Stops all running sessions.
    /// </summary>
    private async Task StopAllSessionsAsync()
    {
        var running = _sessionControls.Where(c => c.Session.IsRunning).ToList();
        if (running.Count == 0) return;

        var tasks = running.Select(c => c.StopSessionAsync()).ToList();
        UpdateStatusBar($"Stopping {tasks.Count} session(s)...");
        await Task.WhenAll(tasks);
    }

    /// <summary>
    /// Updates the session count in the status bar.
    /// </summary>
    private void UpdateSessionCount()
    {
        int running = _sessionControls.Count(c => c.Session.Status == SessionStatus.Running);
        int total = _sessionControls.Count;

        if (running > 0)
        {
            SessionCountText.Text = $"{running}/{total} sessions running";
            SessionCountText.Foreground = ThemeService.Brush("SuccessForeground");
        }
        else
        {
            SessionCountText.Text = $"{total} sessions";
            SessionCountText.Foreground = ThemeService.Brush("MutedForeground");
        }
    }

    // ——— Dictation ———

    /// <summary>
    /// 🎤 click: start dictation into the focused console, or stop recording and
    /// insert the transcription. The first click ever opens the model chooser.
    /// </summary>
    private async void DictateButton_Click(object sender, RoutedEventArgs e)
    {
        await ToggleDictationAsync();
    }

    private async Task ToggleDictationAsync()
    {
        if (DictationManager.State == DictationState.Recording)
        {
            DictationManager.StopAndTranscribe();
            return;
        }
        if (DictationManager.State == DictationState.Preparing)
        {
            // A model download is in flight — 🎤 acts as its cancel button.
            // The suspended EnsureReadyAsync await (below, in the click that
            // started it) throws and runs the cleanup in its catch block.
            DictationManager.Cancel();
            return;
        }
        if (DictationManager.State != DictationState.Idle)
            return; // transcribing — nothing to toggle

        try
        {
            if (!DictationManager.HasChosenModel &&
                DictationModelDialog.Show(this, switchMode: false) == null)
            {
                return; // chooser cancelled
            }

            var target = ConsoleHost.GetDictationTarget();
            if (target == null)
            {
                UpdateStatusBar("Dictation: click a console first, then press 🎤.");
                return;
            }
            _dictationTarget = target;
            _dictationTargetControl = _sessionControls.FirstOrDefault(c => c.ConsoleHostControl == target);
            _dictationTargetControl?.SetDictationTarget(true);

            await DictationManager.EnsureReadyAsync(DictationManager.SelectedModel!);
            DictationManager.StartRecording();
        }
        catch (OperationCanceledException)
        {
            ClearDictationTarget();
            UpdateStatusBar("Dictation model download cancelled.");
        }
        catch (Exception ex)
        {
            ClearDictationTarget();
            DictationManager.Cancel(); // make sure we end up back in Idle
            UpdateStatusBar($"Dictation: {ex.Message}");
        }
    }

    /// <summary>Right-click 🎤: switch the local speech model for future dictations.</summary>
    private void DictateButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        if (DictationManager.State != DictationState.Idle) return;
        var chosen = DictationModelDialog.Show(this, switchMode: true);
        if (chosen != null)
            UpdateStatusBar($"Dictation model: {chosen.DisplayName} — used on the next 🎤 click.");
    }

    /// <summary>
    /// Cancels a running transcription (result discarded) or model download —
    /// the status-bar link next to the "Dictation: …" message.
    /// </summary>
    private void DictationCancelButton_Click(object sender, RoutedEventArgs e)
        => DictationManager.Cancel();

    /// <summary>
    /// Window-level keyboard shortcuts. Keystrokes typed into an embedded
    /// console bypass WPF; those arrive through ConsoleHost's hook instead
    /// (see OnConsoleShellShortcut).
    /// </summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var mods = Keyboard.Modifiers;

        // Esc: cancelling dictation work wins, then focus-mode restore.
        if (key == Key.Escape)
        {
            if (DictationManager.State is DictationState.Recording
                or DictationState.Preparing or DictationState.Transcribing)
            {
                DictationManager.Cancel();
                e.Handled = true;
                return;
            }

            if (_focusedSessionIndex.HasValue && !IsComboBoxDropDownOpen())
            {
                ExitFocusMode();
                e.Handled = true;
            }
            return;
        }

        // Ctrl+1..9: focus (maximize) session N in Tiles view, select tab N in Tabs.
        if (mods == ModifierKeys.Control && key is >= Key.D1 and <= Key.D9)
        {
            FocusSession(key - Key.D1);
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Control && key is >= Key.NumPad1 and <= Key.NumPad9)
        {
            FocusSession(key - Key.NumPad1);
            e.Handled = true;
            return;
        }

        // Ctrl+Shift+N: new session.
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.N)
        {
            AddNewSession();
            e.Handled = true;
            return;
        }

        // Ctrl+Shift+B: broadcast one line to every running session.
        if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && key == Key.B)
        {
            BroadcastToRunningSessions();
            e.Handled = true;
            return;
        }

        // Ctrl+K: command palette.
        if (mods == ModifierKeys.Control && key == Key.K)
        {
            ShowCommandPalette();
            e.Handled = true;
            return;
        }

        // Ctrl+,: settings (a familiar shortcut, in addition to the ⚙ button).
        if (mods == ModifierKeys.Control && key == Key.OemComma)
        {
            OpenSettings();
            e.Handled = true;
            return;
        }

        // F2: rename / edit the current session.
        if (mods == ModifierKeys.None && key == Key.F2)
        {
            ShowSessionProperties(CurrentSessionControl());
            e.Handled = true;
            return;
        }

        // F1: shortcut reference.
        if (mods == ModifierKeys.None && key == Key.F1)
        {
            OpenHelp();
            e.Handled = true;
            return;
        }

        // Alt+Left/Right: switch tabs (or move focus in a focused tile).
        if (mods == ModifierKeys.Alt && key == Key.Left)
        {
            CycleTab(-1);
            e.Handled = true;
            return;
        }
        if (mods == ModifierKeys.Alt && key == Key.Right)
        {
            CycleTab(1);
            e.Handled = true;
            return;
        }
    }

    /// <summary>True while a combo-box dropdown is open (Esc should close it first).</summary>
    private static bool IsComboBoxDropDownOpen()
    {
        if (Keyboard.FocusedElement is ComboBoxItem) return true;

        var element = Keyboard.FocusedElement as DependencyObject;
        while (element != null)
        {
            if (element is ComboBox { IsDropDownOpen: true }) return true;
            element = element is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(element)
                : LogicalTreeHelper.GetParent(element);
        }
        return false;
    }

    /// <summary>Ctrl+1..9 target: maximize the tile (Tiles) or select the tab (Tabs).</summary>
    private void FocusSession(int index)
    {
        if (_sessionControls.Count == 0) return;
        if (index < 0 || index >= _sessionControls.Count) return;

        if (_tabsMode)
            SelectTab(index);
        else
            EnterFocusMode(_sessionControls[index]);
    }

    /// <summary>Alt+Left/Right: previous/next tab, or previous/next focused tile.</summary>
    private void CycleTab(int delta)
    {
        if (_sessionControls.Count == 0) return;

        if (_tabsMode)
        {
            int next = (_selectedTabIndex + delta) % _sessionControls.Count;
            if (next < 0) next += _sessionControls.Count;
            SelectTab(next);
        }
        else if (_focusedSessionIndex is int focused)
        {
            int next = (focused + delta) % _sessionControls.Count;
            if (next < 0) next += _sessionControls.Count;
            FocusSession(next);
        }
    }

    /// <summary>
    /// A console gained keyboard focus: make its session the most recent one
    /// for F2 / palette session commands (header clicks update the same field).
    /// </summary>
    private void OnConsoleFocused(ConsoleHost host)
    {
        var ctrl = _sessionControls.FirstOrDefault(c => c.ConsoleHostControlInstance == host);
        if (ctrl != null) _lastActiveSession = ctrl.Session;
    }

    /// <summary>Shortcuts pressed while typing into an embedded console.</summary>
    private void OnConsoleShellShortcut(ConsoleHost.ShellShortcut shortcut)
    {
        switch (shortcut.Kind)
        {
            case ConsoleHost.ShellShortcutKind.FocusSession:
                FocusSession(shortcut.Number - 1);
                break;
            case ConsoleHost.ShellShortcutKind.PreviousTab:
                CycleTab(-1);
                break;
            case ConsoleHost.ShellShortcutKind.NextTab:
                CycleTab(1);
                break;
            case ConsoleHost.ShellShortcutKind.NewSession:
                AddNewSession();
                break;
            case ConsoleHost.ShellShortcutKind.Broadcast:
                BroadcastToRunningSessions();
                break;
            case ConsoleHost.ShellShortcutKind.CommandPalette:
                ShowCommandPalette();
                break;
            case ConsoleHost.ShellShortcutKind.Rename:
                ShowSessionProperties(CurrentSessionControl());
                break;
            case ConsoleHost.ShellShortcutKind.Settings:
                OpenSettings();
                break;
            case ConsoleHost.ShellShortcutKind.Help:
                OpenHelp();
                break;
            case ConsoleHost.ShellShortcutKind.ExitFocusMode:
                ExitFocusMode();
                break;
        }
    }

    // ——— Broadcast ———

    private void BroadcastButton_Click(object sender, RoutedEventArgs e) => BroadcastToRunningSessions();

    /// <summary>
    /// Ctrl+Shift+B / 📣: one line of text submitted to every running session
    /// whose console is embedded (external sessions cannot receive input).
    /// </summary>
    private void BroadcastToRunningSessions()
    {
        var targets = _sessionControls
            .Where(c => c.Session.IsRunning && c.ConsoleHostControlInstance.IsEmbedded)
            .ToList();

        if (targets.Count == 0)
        {
            MessageBox.Show("No running sessions with an embedded console to broadcast to.",
                "Broadcast", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        string? text = BroadcastDialog.Show(this, targets.Count);
        if (text == null) return;

        foreach (var ctrl in targets)
            ctrl.SendToConsole(text);

        UpdateStatusBar($"Broadcast to {targets.Count} session(s).");
    }

    // ——— Session properties / duplicate ———

    private void OnSessionPropertiesRequested(object? sender, EventArgs e)
    {
        if (sender is SessionControl ctrl)
            ShowSessionProperties(ctrl);
    }

    private void OnSessionDuplicateRequested(object? sender, EventArgs e)
    {
        if (sender is SessionControl ctrl)
            DuplicateSession(ctrl);
    }

    private void OnSessionFolderDropped(object? sender, string folder)
    {
        UpdateStatusBar($"Folder applied: {folder}");
    }

    /// <summary>The session F2 / palette session commands act on.</summary>
    private SessionControl? CurrentSessionControl()
    {
        if (_sessionControls.Count == 0) return null;
        if (_tabsMode)
            return _sessionControls[Math.Clamp(_selectedTabIndex, 0, _sessionControls.Count - 1)];

        // Clicks into headers and into hosted consoles both update
        // _lastActiveSession, so it is the authoritative "most recent" target.
        if (_lastActiveSession != null)
        {
            var match = _sessionControls.FirstOrDefault(c => c.Session == _lastActiveSession);
            if (match != null) return match;
        }

        if (ConsoleHost.LastFocusedHost is { } focusedHost)
        {
            var live = _sessionControls.FirstOrDefault(
                c => c.ConsoleHostControlInstance == focusedHost);
            if (live != null) return live;
        }

        return _sessionControls[0];
    }

    /// <summary>F2 / header menu: edit name, tag, notes, color and pin state.</summary>
    private void ShowSessionProperties(SessionControl? ctrl)
    {
        if (ctrl == null)
        {
            UpdateStatusBar("No session selected.");
            return;
        }

        var session = ctrl.Session;
        var result = SessionPropertiesDialog.Show(this, session);
        if (result == null) return;

        session.IsNameCustomized = result.IsNameCustomized;
        session.Name = result.IsNameCustomized
            ? result.Name
            : PathManager.TryGetName(session.WorkingDirectory) ?? result.Name;
        session.Tag = result.Tag;
        session.Notes = result.Notes;
        session.Color = result.Color;
        session.IsPinned = result.IsPinned;

        ctrl.RefreshHeader();
        if (_tabsMode) BuildTabStrip();
        UpdateStatusBar($"Session updated: \"{session.DisplayLabel}\".");
    }

    /// <summary>Copies a session's folder, agent, tag, notes and color.</summary>
    private void DuplicateSession(SessionControl? source)
    {
        if (source == null) return;
        var s = source.Session;

        var copy = new SessionInfo
        {
            Name = s.Name + " copy",
            IsNameCustomized = true,
            WorkingDirectory = s.WorkingDirectory,
            AgentName = s.AgentName,
            Notes = s.Notes,
            Tag = s.Tag,
            Color = s.Color,
            IsPinned = false
        };

        AppendSession(copy, selectNewTab: _tabsMode);
        UpdateStatusBar($"Duplicated \"{s.DisplayLabel}\" as \"{copy.DisplayLabel}\".");
    }

    // ——— Settings ———

    private void SettingsButton_Click(object sender, RoutedEventArgs e) => OpenSettings();

    private void HelpButton_Click(object sender, RoutedEventArgs e) => OpenHelp();

    /// <summary>Shortcut reference (toolbar “?” / F1).</summary>
    private void OpenHelp()
    {
        // Remember which console had focus so typing can resume right after
        // closing the help screen (F1 is often pressed mid-session).
        var console = ConsoleHost.LastFocusedHost;
        HelpDialog.Show(this);
        console?.FocusConsole();
    }

    private void OpenSettings()
    {
        if (AppSettings.SuppressConfigWrites)
        {
            MessageBox.Show(this,
                "Configuration files are protected in this session after a config import attempt.\n" +
                "Restart MultiAI before changing settings, so the files are not overwritten.",
                "Settings", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = SettingsDialog.Show(this);
        if (result.ConfigImported || result.ImportFailed)
        {
            _suppressAutoSave = true;
            UpdateStatusBar(result.ImportFailed
                ? "Config import failed — restart MultiAI before saving."
                : "Config imported — restart MultiAI to apply it.");
            return;
        }

        if (!result.Saved) return;

        UpdateStatusBar("Settings saved.");
    }

    /// <summary>
    /// Settings were saved (AppSettings.Changed): apply the new theme/fonts to
    /// everything that caches brushes or console fonts, including running
    /// consoles.
    /// </summary>
    private void OnAppSettingsChanged()
    {
        Dispatcher.BeginInvoke(() =>
        {
            ThemeService.Apply(AppSettings.Current);
            ViewModeSelector.RefreshTheme();
            if (_tabsMode) BuildTabStrip();
            foreach (var ctrl in _sessionControls)
                ctrl.RefreshConsoleFont();
            DictationManager_StateChanged();
            UpdateSessionCount();
        });
    }

    // ——— Command palette ———

    /// <summary>Ctrl+K: launch/stop/layout/view/session actions.</summary>
    private void ShowCommandPalette()
    {
        var commands = new List<PaletteCommand>();

        void Add(string title, string detail, Action run, string shortcut = "") =>
            commands.Add(new PaletteCommand(title, detail, run, shortcut));

        Add("Launch all sessions", "Start every stopped session", () => _ = LaunchAllSessionsAsync(), "");
        Add("Stop all sessions", "Stop every running session", () => _ = StopAllSessionsAsync(), "");
        Add("New session", "Append a stopped session to the grid or tabs", AddNewSession, "Ctrl+Shift+N");

        if (CurrentSessionControl() is { } current)
        {
            Add($"Rename / properties — \"{current.Session.DisplayLabel}\"",
                "Name, tag, notes, color, pin", () => ShowSessionProperties(current), "F2");
            Add("Duplicate current session", "Copy folder, agent, tag, notes and color",
                () => DuplicateSession(current), "");
            Add(current.Session.IsPinned ? "Unpin current session" : "Pin current session",
                "Pinned sessions are kept by Remove All Closed",
                () =>
                {
                    current.Session.IsPinned = !current.Session.IsPinned;
                    if (_tabsMode) BuildTabStrip();
                    UpdateStatusBar(current.Session.IsPinned
                        ? $"Pinned \"{current.Session.DisplayLabel}\"."
                        : $"Unpinned \"{current.Session.DisplayLabel}\".");
                }, "");
            Add("Close current session", "Stop it and remove it from the grid",
                () => OnSessionCloseRequested(current, EventArgs.Empty), "");
        }

        Add("Broadcast to running sessions", "Send one line to every running session",
            BroadcastToRunningSessions, "Ctrl+Shift+B");
        Add(_tabsMode ? "Switch to Tiles view" : "Switch to Tabs view",
            "Change the top-bar view mode",
            () => ViewModeSelector.SetTabs(!_tabsMode), "");

        foreach (var (rows, cols) in new[] { (1, 1), (1, 2), (2, 2), (2, 3), (3, 2), (3, 3), (4, 4) })
        {
            Add($"Grid: {rows}×{cols}", "Apply this grid layout",
                () =>
                {
                    if (TryApplyGridDimensions(rows, cols))
                        UpdateStatusBar($"Grid: {rows}×{cols}");
                }, "");
        }

        Add("Save layout", "Write layout.json", () => SaveButton_Click(this, new RoutedEventArgs()), "");
        Add("Load layout", "Restore the saved layout", () => LoadButton_Click(this, new RoutedEventArgs()), "");
        Add("Remove all closed", "Delete stopped, unpinned sessions",
            () => RemoveClosedButton_Click(this, new RoutedEventArgs()), "");

        for (int i = 0; i < _sessionControls.Count; i++)
        {
            int target = i;
            var session = _sessionControls[i].Session;
            Add($"Focus session {i + 1}: {session.DisplayLabel}",
                session.WorkingDirectory,
                () => FocusSession(target),
                i < 9 ? $"Ctrl+{i + 1}" : "");
        }

        Add("Dictation: start / stop", "Record into the focused console", () => _ = ToggleDictationAsync(), "");
        Add("Settings…", "Theme, fonts, shell, startup, updates, dictation, config",
            OpenSettings, "Ctrl+,");
        Add("Keyboard shortcuts", "Reference for every shortcut and mouse gesture", OpenHelp, "F1");

        var chosen = CommandPaletteDialog.Show(this, commands);
        chosen?.Run();
    }

    /// <summary>Reflects the dictation state machine on the 🎤 button and status bar.</summary>
    private void DictationManager_StateChanged()
    {
        Dispatcher.BeginInvoke(() =>
        {
            var detail = DictationManager.StatusDetail;
            switch (DictationManager.State)
            {
                case DictationState.Recording:
                    DictateButton.Content = "⏹";
                    DictateButton.Foreground = System.Windows.Media.Brushes.White;
                    DictateButton.Background = DictateBusyBrush;
                    DictationCancelButton.Visibility = Visibility.Collapsed;
                    var name = _dictationTargetControl?.Session.Name;
                    UpdateStatusBar($"Recording{(string.IsNullOrEmpty(name) ? "" : $" into \"{name}\"")}" +
                                    " — click ⏹ to insert, Esc to cancel");
                    break;

                case DictationState.Preparing:
                case DictationState.Transcribing:
                    DictateButton.Content = "🎤";
                    DictateButton.Foreground = System.Windows.Media.Brushes.White;
                    DictateButton.Background = DictateBusyBrush;
                    DictationCancelButton.Content = DictationManager.State == DictationState.Transcribing
                        ? "Cancel transcription"
                        : "Cancel download";
                    DictationCancelButton.Visibility = Visibility.Visible;
                    UpdateStatusBar($"Dictation: {detail ?? "working…"}");
                    break;

                default:
                    DictateButton.Content = "🎤";
                    DictateButton.Foreground = System.Windows.Media.Brushes.White;
                    DictateButton.Background = ThemeService.Brush("ControlBackground");
                    DictationCancelButton.Visibility = Visibility.Collapsed;
                    break;
            }
        });
    }

    /// <summary>Transcription finished: insert into the console captured at recording start.</summary>
    private void DictationManager_DictationReady(string text)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var target = _dictationTarget;
            ClearDictationTarget();
            if (target == null)
            {
                UpdateStatusBar("Dictation finished, but its console is gone.");
                return;
            }
            target.PasteDictatedText(text);
            target.FocusConsole();
            UpdateStatusBar("Dictation inserted.");
        });
    }

    private void DictationManager_DictationFailed(string message)
    {
        Dispatcher.BeginInvoke(() =>
        {
            ClearDictationTarget();
            UpdateStatusBar($"Dictation: {message}");
        });
    }

    /// <summary>An active recording was cancelled (Esc, ⏹ during download, hook, window close).</summary>
    private void DictationManager_DictationCancelled()
    {
        Dispatcher.BeginInvoke(() =>
        {
            ClearDictationTarget();
            UpdateStatusBar("Dictation cancelled.");
        });
    }

    /// <summary>Drops the amber tint and forgets the recording target.</summary>
    private void ClearDictationTarget()
    {
        _dictationTargetControl?.SetDictationTarget(false);
        _dictationTargetControl = null;
        _dictationTarget = null;
    }

    /// <summary>
    /// Updates the status bar text.
    /// </summary>
    private void UpdateStatusBar(string text)
    {
        StatusBarText.Text = text;
    }

    /// <summary>
    /// Saves the current layout.
    /// </summary>
    private void SaveButton_Click(object sender, RoutedEventArgs e)
    {
        if (AppSettings.SuppressConfigWrites)
        {
            UpdateStatusBar("Restart MultiAI before saving — imported config is protected until then.");
            return;
        }

        var sessions = _sessionControls.Select(c => c.Session).ToList();
        LayoutManager.SaveLayout(_currentRows, _currentCols, sessions,
            _tabsMode, _selectedTabIndex);
        UpdateStatusBar($"Layout saved ({_currentRows}×{_currentCols}, {sessions.Count} sessions).");
    }

    /// <summary>
    /// Loads a saved layout.
    /// </summary>
    private async void LoadButton_Click(object sender, RoutedEventArgs e)
    {
        var data = LayoutManager.LoadLayout();
        if (data == null)
        {
            MessageBox.Show("No saved layout found.", "Load Layout",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            $"Load saved layout ({data.Rows}×{data.Columns}, {data.Sessions.Count} sessions)?\n" +
            "This will stop all running sessions.",
            "Load Layout",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
            return;

        int generation = ++_rebuildGeneration;

        await StopAllSessionsAsync();

        if (generation != _rebuildGeneration)
            return;

        // Apply the saved Tiles/Tabs mode and selected tab too, not just the
        // grid and sessions.
        ApplyRestoredLayout(data);
        _layoutModified = true;
        UpdateStatusBar($"Layout loaded: {data.Rows}×{data.Columns} " +
                        $"({data.Sessions.Count} sessions, {(_tabsMode ? "Tabs" : "Tiles")}).");
    }

    /// <summary>
    /// Enables window dragging from the toolbar.
    /// </summary>
    private void Toolbar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState != MouseButtonState.Pressed) return;
        try
        {
            DragMove();
        }
        catch (InvalidOperationException)
        {
            // The button was released before the drag started; nothing to do.
        }
    }

    /// <summary>
    /// Double-click on the toolbar toggles maximize/restore.
    /// </summary>
    private void Toolbar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton == MouseButton.Left && e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }

    /// <summary>
    /// Minimize the window.
    /// </summary>
    private void MinimizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState.Minimized;
    }

    /// <summary>
    /// Toggle maximize/restore.
    /// </summary>
    private void MaximizeButton_Click(object sender, RoutedEventArgs e)
    {
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;
    }

    /// <summary>
    /// Close the window.
    /// </summary>
    private void CloseButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }

    /// <summary>
    /// Updates the maximize button icon and window border when window state changes.
    /// </summary>
    private void MainWindow_StateChanged(object? sender, EventArgs e)
    {
        if (WindowState == WindowState.Maximized)
        {
            MaximizeButton.Content = "❐";
            MaximizeButton.ToolTip = "Restore";
            WindowBorder.BorderThickness = new Thickness(0);
        }
        else
        {
            MaximizeButton.Content = "□";
            MaximizeButton.ToolTip = "Maximize";
            WindowBorder.BorderThickness = new Thickness(1);
        }
    }

    /// <summary>
    /// Handles window closing - confirm if sessions are running, stop them, and auto-save the layout.
    /// </summary>
    private async void MainWindow_Closing(object? sender, CancelEventArgs e)
    {
        if (_closeConfirmed)
            return;

        // Release the microphone / stop a download when closing. A running
        // *transcription* is left alone: if the user then cancels the exit,
        // its result still inserts into the captured console.
        if (DictationManager.State is DictationState.Preparing or DictationState.Recording)
        {
            DictationManager.Cancel();
            ClearDictationTarget();
        }

        if (_closePending)
        {
            // An earlier close is still stopping sessions and will re-close when done.
            e.Cancel = true;
            return;
        }

        var runningSessions = _sessionControls.Where(c => c.Session.IsRunning).ToList();
        if (runningSessions.Count == 0)
        {
            AutoSaveLayout();
            return;
        }

        // Cancel this close: stopping sessions is asynchronous, and the Closing event
        // has already returned by the time it finishes. Close() is called again below.
        e.Cancel = true;

        if (AppSettings.Current.ConfirmOnClose)
        {
            var result = MessageBox.Show(
                $"{runningSessions.Count} session(s) are still running.\nStop all sessions and exit?",
                "Confirm Exit",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
                return;
        }

        _closePending = true;
        UpdateStatusBar($"Stopping {runningSessions.Count} session(s)...");
        try
        {
            await StopAllSessionsAsync();
            AutoSaveLayout();

            _closeConfirmed = true;
            Close();
        }
        catch (Exception ex)
        {
            // If stopping fails, report it and let the user try again — never
            // leave the app in a state where Closing is permanently cancelled.
            MessageBox.Show($"Failed to stop sessions: {ex.Message}", "Exit",
                MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _closePending = false;
        }
    }

    /// <summary>
    /// Stops running sessions and saves the layout before the updater swaps the
    /// executable and restarts. <see cref="Application.Shutdown"/> does not run
    /// the async <see cref="MainWindow_Closing"/> path, so the update dialog
    /// must call this first. Returns false when the user declines or stopping
    /// fails; in that case the app stays open and the download can be retried.
    /// </summary>
    public async Task<bool> PrepareForUpdateAsync(Window? messageOwner = null)
    {
        if (_closeConfirmed)
            return true;
        if (_closePending)
            return false;

        // Release the microphone before the console processes go away.
        if (DictationManager.State is DictationState.Preparing or DictationState.Recording)
        {
            DictationManager.Cancel();
            ClearDictationTarget();
        }

        var runningSessions = _sessionControls.Where(c => c.Session.IsRunning).ToList();
        if (runningSessions.Count > 0 && AppSettings.Current.ConfirmOnClose)
        {
            var result = MessageBox.Show(
                messageOwner ?? this,
                $"{runningSessions.Count} session(s) are still running.\n" +
                "Stop all sessions, save the layout and restart to update?",
                "Confirm Update",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
                return false;
        }

        _closePending = true;
        UpdateStatusBar(runningSessions.Count > 0
            ? $"Stopping {runningSessions.Count} session(s) before update..."
            : "Saving layout before update...");
        try
        {
            if (runningSessions.Count > 0)
                await StopAllSessionsAsync();

            AutoSaveLayout();
            _closeConfirmed = true;
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(messageOwner ?? this,
                $"Failed to stop sessions before the update: {ex.Message}\n" +
                "The app was left open; the downloaded update can be retried.",
                "Update", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        finally
        {
            _closePending = false;
        }
    }

    /// <summary>
    /// Undoes <see cref="PrepareForUpdateAsync"/> when arming the updater
    /// failed, so a later normal exit still runs the confirmation/save flow.
    /// </summary>
    public void AbortUpdatePreparation() => _closeConfirmed = false;

    /// <summary>
    /// Final teardown once the window is really closed: unsubscribe the
    /// dictation events and release the recognizer.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        ConsoleHost.ShellShortcutRequested -= OnConsoleShellShortcut;
        ConsoleHost.FocusedHostChanged -= OnConsoleFocused;
        ConsoleHost.FocusModeActive = false;
        AppSettings.Changed -= OnAppSettingsChanged;

        DictationManager.StateChanged -= DictationManager_StateChanged;
        DictationManager.DictationReady -= DictationManager_DictationReady;
        DictationManager.DictationFailed -= DictationManager_DictationFailed;
        DictationManager.DictationCancelled -= DictationManager_DictationCancelled;
        DictationManager.Shutdown();
    }

    /// <summary>
    /// Saves the current layout so it can be restored on next startup.
    /// </summary>
    private void AutoSaveLayout()
    {
        // An untouched workspace must not overwrite an imported layout or the
        // layout the user declined to restore at startup.
        if (_suppressAutoSave || AppSettings.SuppressConfigWrites)
            return;

        // An emptied workspace is a real state: persist it so closing every
        // session does not bring the old sessions back on restart.
        if (_sessionControls.Count == 0)
        {
            if (_layoutModified || _viewStateModified)
            {
                LayoutManager.SaveLayout(_currentRows, _currentCols,
                    Array.Empty<SessionInfo>(), _tabsMode, 0);
            }
            return;
        }

        if (_layoutModified)
        {
            var sessions = _sessionControls.Select(c => c.Session).ToList();
            LayoutManager.SaveLayout(_currentRows, _currentCols, sessions,
                _tabsMode, _selectedTabIndex);
            return;
        }

        // Only the view changed: patch view mode/tab on the existing file so
        // its session list is preserved. On a first run there is no file yet,
        // so write the full layout instead of silently losing the selection.
        if (_viewStateModified)
        {
            if (!LayoutManager.HasSavedLayout)
            {
                var sessions = _sessionControls.Select(c => c.Session).ToList();
                LayoutManager.SaveLayout(_currentRows, _currentCols, sessions,
                    _tabsMode, _selectedTabIndex);
            }
            else
            {
                LayoutManager.UpdateViewState(_tabsMode,
                    Math.Max(0, Math.Min(_selectedTabIndex, Math.Max(0, _sessionControls.Count - 1))));
            }
        }
    }

    /// <summary>
    /// Tries to restore the last saved layout on startup, including which view
    /// mode (Tiles/Tabs) and tab selection were active at save time.
    /// </summary>
    private bool TryLoadLayoutOnStartup()
    {
        if (!LayoutManager.HasSavedLayout)
            return false;

        try
        {
            var data = LayoutManager.LoadLayout();
            if (data == null)
                return false;

            // Zero sessions is a valid saved state (the user closed every
            // session); apply its grid dimensions instead of reviving the old
            // layout on the next startup.
            ApplyRestoredLayout(data);
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Applies a saved layout including its view mode. The view state is set
    /// BEFORE ApplyLayout — RefreshViewLayout branches on _tabsMode. Initialize
    /// updates the toggle visuals without raising ViewModeChanged, so the
    /// handler doesn't re-apply the layout.
    /// </summary>
    private void ApplyRestoredLayout(LayoutData data)
    {
        _tabsMode = string.Equals(data.ViewMode, "tabs", StringComparison.OrdinalIgnoreCase);
        _selectedTabIndex = data.SelectedTabIndex;
        ViewModeSelector.Initialize(_tabsMode);

        ApplyLayout(data);
        UpdateStatusBar($"Restored layout: {data.Rows}×{data.Columns} " +
                        $"({data.Sessions.Count} sessions, {(_tabsMode ? "Tabs" : "Tiles")}).");
    }

    /// <summary>
    /// Event handler called when any session's status changes.
    /// </summary>
    private void OnSessionStatusChanged(object? sender, PropertyChangedEventArgs e)
    {
        // Any user-visible configuration change means the layout is worth
        // saving on exit (status/process churn is not).
        if (e.PropertyName is nameof(SessionInfo.Name)
            or nameof(SessionInfo.WorkingDirectory)
            or nameof(SessionInfo.AgentName)
            or nameof(SessionInfo.Notes)
            or nameof(SessionInfo.Tag)
            or nameof(SessionInfo.Color)
            or nameof(SessionInfo.IsPinned)
            or nameof(SessionInfo.IsNameCustomized))
        {
            _layoutModified = true;
        }

        if (e.PropertyName == nameof(SessionInfo.Status))
        {
            Dispatcher.BeginInvoke(() =>
            {
                UpdateSessionCount();

                // Only the tooltip carries the status text; update it in place
                // instead of recreating the whole tab strip on every launch.
                if (_tabsMode && sender is SessionInfo session)
                {
                    int index = _sessionControls.FindIndex(c => c.Session == session);
                    if (index >= 0 && index < _tabButtons.Count)
                        _tabButtons[index].ToolTip = BuildSessionTooltip(session);
                }
            });
            return;
        }

        // Tabs show a color marker and a rich tooltip built at creation time;
        // rebuild the strip when one of those inputs changes.
        if (_tabsMode && e.PropertyName is nameof(SessionInfo.Name)
            or nameof(SessionInfo.WorkingDirectory)
            or nameof(SessionInfo.IsPinned)
            or nameof(SessionInfo.Tag)
            or nameof(SessionInfo.Color)
            or nameof(SessionInfo.Notes))
        {
            Dispatcher.BeginInvoke(() =>
            {
                if (_tabsMode) BuildTabStrip();
            });
        }
    }
}
