using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>
/// Reference sheet for every keyboard shortcut and mouse gesture. Opened from
/// the toolbar's “?” button or F1. Grouped by task, scrollable, themed, and
/// sized from the current interface font settings.
/// </summary>
public static class HelpDialog
{
    private sealed record Shortcut(string Keys, string Description);

    private sealed record Group(string Title, IReadOnlyList<Shortcut> Items);

    private static readonly Group[] Groups =
    {
        new("Sessions", new[]
        {
            new Shortcut("Ctrl+Shift+N", "New session (adds a tile or a tab)"),
            new Shortcut("Ctrl+Shift+B", "Broadcast one line to every running session"),
            new Shortcut("Ctrl+1 … Ctrl+9", "Focus session N — maximize the tile, or select the tab"),
            new Shortcut("F2", "Session properties: name, tag, notes, color, pin"),
            new Shortcut("Double-click header", "Maximize / restore that session"),
            new Shortcut("Double-click name", "Session properties (same as F2)"),
            new Shortcut("Right-click header", "Properties, duplicate, folder, agent, launch/stop, explorer/terminal, detach, color, pin, maximize/restore, close"),
            new Shortcut("Right-click tab", "Properties, duplicate, pin, close"),
            new Shortcut("Right-click folder list", "Edit or remove saved folders"),
            new Shortcut("Drag a header", "Reorder tiles (Tiles view)"),
            new Shortcut("Drag a tab", "Reorder sessions (Tabs view)"),
            new Shortcut("Drop a folder on a header", "Set the working directory (stopped sessions only)"),
            new Shortcut("▶ ■ 📂 🖥️ 🔗 ✕ (per tile)", "Launch · stop · explorer/terminal/detach · close (⋯ groups the last three on narrow tiles)"),
        }),

        new("View & navigation", new[]
        {
            new Shortcut("Esc", "Restore the grid from focus mode"),
            new Shortcut("Alt+← / Alt+→", "Previous / next tab (or focused tile)"),
            new Shortcut("Ctrl+K", "Command palette: launch, stop, layouts, view, sessions"),
            new Shortcut("Ctrl+,", "Settings"),
            new Shortcut("F1", "This shortcut list"),
        }),

        new("Console", new[]
        {
            new Shortcut("Ctrl+V", "Paste into the focused console (text, or a screenshot as a PNG)"),
            new Shortcut("Right-click console", "Paste / detach the console to its own window"),
            new Shortcut("Esc", "Cancel dictation: recording, model download, or transcription"),
            new Shortcut("Ctrl+1…9, Ctrl+K, Ctrl+, …", "Shell shortcuts also work while a console has focus (plus Ctrl+Shift+N, Ctrl+Shift+B, Alt+←/→, Esc)"),
            new Shortcut("F1 / F2", "Help / session properties while a console has focus"),
        }),

        new("Dictation", new[]
        {
            new Shortcut("🎤 (toolbar)", "Start recording into the focused console; click again to insert"),
            new Shortcut("Right-click 🎤", "Switch the local speech model"),
            new Shortcut("Esc", "Cancel a recording, a model download, or a transcription"),
        }),

        new("Toolbar", new[]
        {
            new Shortcut("＋ New Window", "Append a session"),
            new Shortcut("Presets", "Grid size presets, or a custom R × C"),
            new Shortcut("Tiles / Tabs", "Switch between the tile grid and the tabbed view"),
            new Shortcut("▶ Launch All", "Start every stopped session with the toolbar agent"),
            new Shortcut("■ Stop All", "Stop every running session"),
            new Shortcut("🗑 Remove All Closed", "Delete stopped, unpinned sessions"),
            new Shortcut("Agent list", "Choose the Launch All agent; right-click to edit or remove"),
            new Shortcut("💾 Save / 📂 Load", "Save or restore the grid layout"),
            new Shortcut("📣", "Broadcast to running sessions"),
            new Shortcut("⚙", "Settings"),
            new Shortcut("?", "This help screen"),
        }),
    };

    /// <summary>Shows the shortcut reference owned by <paramref name="owner"/>.</summary>
    public static void Show(Window owner)
    {
        var dlg = DialogUi.MakeWindow(owner, "MultiAI — Keyboard shortcuts", 620, sizeToHeight: false);
        dlg.Height = 640;
        dlg.MinWidth = 520;
        dlg.ResizeMode = ResizeMode.CanResize;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        root.Children.Add(new TextBlock
        {
            Text = "Keyboard shortcuts",
            Foreground = ThemeService.Brush("AccentForeground"),
            FontSize = AppSettings.Current.UiFontSize + 3,
            FontWeight = FontWeights.Bold,
            Margin = new Thickness(0, 0, 0, 4)
        });

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Margin = new Thickness(0, 8, 0, 0),
            IsTabStop = true,
            Focusable = true
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(scroll, "HelpScroll");

        var panel = new StackPanel();
        // One key-column width shared by every group: the longest chip (a key
        // name at the current font size) sets it, so chips never overlap the
        // descriptions at any font size.
        Grid.SetIsSharedSizeScope(panel, true);
        scroll.Content = panel;
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        foreach (var group in Groups)
            panel.Children.Add(BuildGroup(group));

        panel.Children.Add(DialogUi.Hint(
            "Shortcuts are intercepted only while MultiAI is the foreground window and one of " +
            "its embedded consoles has keyboard focus. While a tile is maximized, Esc restores " +
            "the grid instead of reaching the agent."));

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var closeButton = DialogUi.MakeButton("Close", "HelpCloseButton",
            ThemeService.Brush("AccentBackground"), isDefault: true, isCancel: true);
        closeButton.Click += (_, _) => dlg.Close();
        buttonRow.Children.Add(closeButton);
        Grid.SetRow(buttonRow, 2);
        root.Children.Add(buttonRow);

        dlg.Content = root;
        dlg.Loaded += (_, _) => scroll.Focus();
        dlg.ShowDialog();
    }

    private static UIElement BuildGroup(Group group)
    {
        var host = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };

        host.Children.Add(new TextBlock
        {
            Text = group.Title,
            Foreground = ThemeService.Brush("AccentForeground"),
            FontSize = AppSettings.Current.UiFontSize,
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 6, 0, 4)
        });

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition
        {
            Width = GridLength.Auto,
            SharedSizeGroup = "HelpKeys"
        });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int row = 0;
        foreach (var item in group.Items)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var keyChip = new Border
            {
                Background = ThemeService.Brush("ControlBackground"),
                BorderBrush = ThemeService.Brush("ControlBorder"),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 6, 2),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(0, 2, 10, 2),
                Child = new TextBlock
                {
                    Text = item.Keys,
                    Foreground = ThemeService.Brush("ControlForeground"),
                    FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
                    FontFamily = new FontFamily("Consolas, Cascadia Mono, Courier New")
                }
            };
            Grid.SetRow(keyChip, row);
            Grid.SetColumn(keyChip, 0);
            grid.Children.Add(keyChip);

            var description = new TextBlock
            {
                Text = item.Description,
                Foreground = ThemeService.Brush("MutedForeground"),
                FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 2, 0, 2)
            };
            Grid.SetRow(description, row);
            Grid.SetColumn(description, 1);
            grid.Children.Add(description);

            row++;
        }

        host.Children.Add(grid);
        return host;
    }
}
