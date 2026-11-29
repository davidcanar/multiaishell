using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using MultiAI.Controls;
using MultiAI.Helpers;
using MultiAI.Models;

namespace MultiAI;

/// <summary>
/// Interaction logic for MainWindow.xaml
/// </summary>
public partial class MainWindow : Window
{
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

    // Header agent combo state
    private string _toolbarAgent = "opencode";
    private ComboBoxItem? _addToolbarAgentItem;

    // Dictation state: the console the recording will insert into, captured at
    // recording start (clicking the 🎤 button itself moves WPF focus, so the
    // "focused console" must be resolved before that), plus its SessionControl
    // for the amber target tint.
    private ConsoleHost? _dictationTarget;
    private SessionControl? _dictationTargetControl;

    private static readonly System.Windows.Media.Brush DictateIdleBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x3d, 0x3d, 0x3d));
    private static readonly System.Windows.Media.Brush DictateBusyBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x6d, 0x2d, 0x2d));

    private static readonly System.Windows.Media.Brush TabSelectedBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2d, 0x5d, 0x8d));
    private static readonly System.Windows.Media.Brush TabIdleBrush =
        new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x2d, 0x2d, 0x2d));

    public MainWindow()
    {
        InitializeComponent();

        // Show the app version in the status bar center.
        VersionText.Text = "v" + (System.Reflection.Assembly.GetExecutingAssembly()
            .GetName().Version?.ToString(3) ?? "?");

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

        // Try to restore last saved layout, otherwise use default
        if (!TryLoadLayoutOnStartup())
        {
            TryApplyGridDimensions(2, 3);
        }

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
        // Clear leftovers from a previous update before checking for a new one.
        UpdateManager.CleanupStaleTemp();

        _pendingUpdate = await UpdateManager.CheckForUpdateAsync();
        if (_pendingUpdate == null)
            return;

        UpdateAvailableLink.Visibility = Visibility.Visible;
        UpdateAvailableLink.ToolTip =
            $"Version {_pendingUpdate.Version.ToString(3)} is available — click to see what's new";
    }

    private void UpdateAvailableLink_Click(object sender, RoutedEventArgs e)
    {
        if (_pendingUpdate != null)
            UpdateDialog.Show(this, _pendingUpdate);
    }

    // ——— Header agent combo ———

    private static TextBlock MakeAddEntryText() => new TextBlock
    {
        Text = "➕ Add new entry",
        Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x4e, 0xc9, 0xb0))
    };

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
        menu.Foreground = System.Windows.Media.Brushes.White;
        menu.Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(45, 45, 45));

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
                    ctrl.Session.Name = newEntry.Name;
                    ctrl.SetSessionNameDisplay(newEntry.Name);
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
    private bool TryApplyGridDimensions(int rows, int cols)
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

    /// <summary>
    /// Lays the sessions out as a single visible shell on the left with a tab
    /// strip listing every session on the right.
    /// </summary>
    private void ApplyTabsLayout()
    {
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
    /// Builds the right-hand tab strip (one tab per session, showing its name
    /// and status) and applies the current tab selection.
    /// </summary>
    private void BuildTabStrip()
    {
        RemoveTabStrip();

        _tabStripPanel = new Border
        {
            Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x25, 0x25, 0x25)),
            BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x44, 0x44, 0x44)),
            BorderThickness = new Thickness(1, 0, 0, 0),
        };
        Grid.SetRow(_tabStripPanel, 0);
        Grid.SetColumn(_tabStripPanel, 1);

        var tabsHost = new StackPanel();

        for (int i = 0; i < _sessionControls.Count; i++)
        {
            var session = _sessionControls[i].Session;
            int index = i;

            var dot = new Border { Style = (Style)FindResource("SessionStatusDot") };

            var label = new TextBlock
            {
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Margin = new Thickness(0, 0, 8, 0)
            };
            label.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding(nameof(SessionInfo.Name)));

            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(dot);
            content.Children.Add(label);

            var tab = new Button
            {
                Content = content,
                DataContext = session,
                Style = (Style)FindResource("TabStripItemStyle"),
                ToolTip = session.WorkingDirectory
            };
            tab.Click += (_, _) => SelectTab(index);

            _tabButtons.Add(tab);
            tabsHost.Children.Add(tab);
        }

        _tabStripPanel.Child = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Content = tabsHost
        };
        SessionsGrid.Children.Add(_tabStripPanel);

        UpdateTabSelection();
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
    private void SelectTab(int index)
    {
        if (!_tabsMode || _sessionControls.Count == 0) return;
        _selectedTabIndex = Math.Clamp(index, 0, _sessionControls.Count - 1);
        UpdateTabSelection();
        UpdateStatusBar($"Tabs: \"{_sessionControls[_selectedTabIndex].Session.Name}\" " +
                        $"({_selectedTabIndex + 1}/{_sessionControls.Count})");
    }

    /// <summary>
    /// Applies the selected tab's state: the selected SessionControl becomes
    /// visible at full size (like a 1×1 tile), the rest stay hidden but alive.
    /// </summary>
    private void UpdateTabSelection()
    {
        for (int i = 0; i < _sessionControls.Count; i++)
        {
            bool selected = i == _selectedTabIndex;
            var ctrl = _sessionControls[i];

            System.Windows.Controls.Panel.SetZIndex(ctrl, selected ? 1 : 0);
            ctrl.Visibility = selected ? Visibility.Visible : Visibility.Hidden;

            if (i < _tabButtons.Count)
                _tabButtons[i].Background = selected ? TabSelectedBrush : TabIdleBrush;
        }

        // The newly visible console kept its old size while hidden — resize it
        // to fill the container now, without waiting for a click.
        if (_selectedTabIndex >= 0 && _selectedTabIndex < _sessionControls.Count)
            ResizeControlConsole(_sessionControls[_selectedTabIndex]);
    }

    /// <summary>
    /// Handles the Tiles/Tabs toggle.
    /// </summary>
    private void OnViewModeChanged(bool tabs)
    {
        if (_tabsMode == tabs) return;
        _tabsMode = tabs;

        RefreshViewLayout();

        if (tabs && _sessionControls.Count > 0)
            UpdateStatusBar($"Tabs: \"{_sessionControls[_selectedTabIndex].Session.Name}\" " +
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
                Name = config.Name,
                WorkingDirectory = config.WorkingDirectory,
                AgentName = config.AgentName
            };

            AddSessionControl(session, row, col);
        }

        RefreshViewLayout();
        UpdateSessionCount();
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
            if (_tabsMode)
            {
                // Grow the remembered grid exactly like the tile path does, so
                // switching back to Tiles shows every session (a 1x2 base grid
                // with 3 tabs must become 1x3, not drop the third session).
                int tabCount = _sessionControls.Count + 1;
                int tabCols = Math.Min(4, tabCount);
                if (_currentCols > tabCols) tabCols = _currentCols; // keep wider applied layouts
                _currentCols = tabCols;
                _currentRows = (int)Math.Ceiling(tabCount / (double)tabCols);

                int index = tabCount - 1;
                var session = new SessionInfo
                {
                    Name = $"Session {tabCount}",
                    WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                };
                AddSessionControl(session, 0, 0);
                RefreshViewLayout();
                SelectTab(index);
                UpdateSessionCount();
                UpdateStatusBar($"Added tab {tabCount}");
                return;
            }

            int n = _sessionControls.Count + 1;
            int newCols = Math.Min(4, n);
            if (_currentCols > newCols) newCols = _currentCols; // keep wider applied layouts
            int newRows = (int)Math.Ceiling(n / (double)newCols);

            int i = _sessionControls.Count;
            var newSession = new SessionInfo
            {
                Name = $"Session {i / newCols + 1}-{i % newCols + 1}",
                WorkingDirectory = Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            };
            AddSessionControl(newSession, i / newCols, i % newCols);

            _currentCols = newCols;
            _currentRows = newRows;
            RefreshViewLayout();
            UpdateSessionCount();
            UpdateStatusBar($"Grid: {newRows}×{newCols} ({n} sessions)");
        }

        /// <summary>
        /// Handles the ✕ on a session: confirm, stop it if running, remove the cell
        /// and re-flow the grid (a fully empty row disappears).
        /// </summary>
        private async void OnSessionCloseRequested(object? sender, EventArgs e)
        {
            if (sender is not SessionControl ctrl) return;
            var session = ctrl.Session;

            var result = MessageBox.Show(
                session.IsRunning
                    ? $"\"{session.Name}\" is still running.\nStop it and close this session?"
                    : $"Close \"{session.Name}\"?",
                "Close Session",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);

            if (result != MessageBoxResult.Yes)
                return;

            if (session.IsRunning)
                await ctrl.StopSessionAsync();

            RemoveSessionControl(ctrl);
            ReflowGridAfterRemoval();
            UpdateStatusBar($"Session closed. Grid: {_currentRows}×{_currentCols} ({_sessionControls.Count} sessions)");
        }

    /// <summary>
    /// Unhooks a session's handlers and removes its control from the grid.
    /// Call ReflowGridAfterRemoval afterwards to close the gap.
    /// </summary>
    private void RemoveSessionControl(SessionControl ctrl)
    {
        ctrl.Session.PropertyChanged -= OnSessionStatusChanged;
        ctrl.CloseRequested -= OnSessionCloseRequested;
        _sessionControls.Remove(ctrl);
        SessionsGrid.Children.Remove(ctrl);
    }

    /// <summary>
    /// Re-flows the grid after session removal: columns collapse to the session
    /// count (rows follow), so e.g. closing one of three windows leaves two
    /// filling the whole row.
    /// </summary>
    private void ReflowGridAfterRemoval()
    {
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
        var closed = _sessionControls.Where(c => !c.Session.IsRunning).ToList();
        if (closed.Count == 0)
        {
            MessageBox.Show("No closed sessions to remove.", "Remove All Closed",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var result = MessageBox.Show(
            $"Remove {closed.Count} closed session(s)?\nRunning sessions are not affected.",
            "Remove All Closed",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
            return;

        foreach (var ctrl in closed)
            RemoveSessionControl(ctrl);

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
            SessionCountText.Foreground = System.Windows.Media.Brushes.LightGreen;
        }
        else
        {
            SessionCountText.Text = $"{total} sessions";
            SessionCountText.Foreground = System.Windows.Media.Brushes.Gray;
        }
    }

    // ——— Dictation ———

    /// <summary>
    /// 🎤 click: start dictation into the focused console, or stop recording and
    /// insert the transcription. The first click ever opens the model chooser.
    /// </summary>
    private async void DictateButton_Click(object sender, RoutedEventArgs e)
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
    /// Esc cancels whatever dictation work is in flight: the recording, a model
    /// download, or a transcription. Keystrokes typed into an embedded console
    /// never reach this handler — the ConsoleHost keyboard hook covers that case.
    /// </summary>
    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape &&
            (DictationManager.State == DictationState.Recording ||
             DictationManager.State == DictationState.Preparing ||
             DictationManager.State == DictationState.Transcribing))
        {
            DictationManager.Cancel();
            e.Handled = true;
        }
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
                    DictateButton.Background = DictateIdleBrush;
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

        ApplyLayout(data);
        UpdateStatusBar($"Layout loaded: {data.Rows}×{data.Columns} ({data.Sessions.Count} sessions).");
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

        var result = MessageBox.Show(
            $"{runningSessions.Count} session(s) are still running.\nStop all sessions and exit?",
            "Confirm Exit",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes)
            return;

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
    /// Final teardown once the window is really closed: unsubscribe the
    /// dictation events and release the recognizer.
    /// </summary>
    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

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
        if (_sessionControls.Count == 0)
            return;

        var sessions = _sessionControls.Select(c => c.Session).ToList();
        LayoutManager.SaveLayout(_currentRows, _currentCols, sessions,
            _tabsMode, _selectedTabIndex);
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
            if (data == null || data.Sessions.Count == 0)
                return false;

            // Set the view state BEFORE ApplyLayout — RefreshViewLayout branches
            // on _tabsMode. Initialize updates the toggle visuals without raising
            // ViewModeChanged, so the handler doesn't re-apply the layout.
            _tabsMode = string.Equals(data.ViewMode, "tabs", StringComparison.OrdinalIgnoreCase);
            _selectedTabIndex = data.SelectedTabIndex;
            ViewModeSelector.Initialize(_tabsMode);

            ApplyLayout(data);
            UpdateStatusBar($"Restored layout: {data.Rows}×{data.Columns} " +
                            $"({data.Sessions.Count} sessions, {(_tabsMode ? "Tabs" : "Tiles")}).");
            return true;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Event handler called when any session's status changes.
    /// </summary>
    private void OnSessionStatusChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SessionInfo.Status))
        {
            Dispatcher.BeginInvoke(() => UpdateSessionCount());
        }
    }
}
