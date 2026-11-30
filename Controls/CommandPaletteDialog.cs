using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>A single command offered by the palette.</summary>
public sealed record PaletteCommand(string Title, string Detail, Action Run, string Shortcut = "");

/// <summary>
/// Ctrl+K command palette: filterable list of launch/stop/layout/view/session
/// actions. Type to filter, Up/Down to move, Enter to run, Esc to cancel.
/// </summary>
public static class CommandPaletteDialog
{
    /// <summary>Shows the palette. Returns the chosen command, or null when cancelled.</summary>
    public static PaletteCommand? Show(Window owner, IReadOnlyList<PaletteCommand> commands)
    {
        var dlg = DialogUi.MakeWindow(owner, "Command palette", 560, sizeToHeight: false);
        dlg.Height = 430;
        dlg.ResizeMode = ResizeMode.CanResize;
        dlg.ShowInTaskbar = false;

        var root = new Grid { Margin = new Thickness(12) };
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var search = DialogUi.Field("PaletteSearch");
        search.FontSize = AppSettings.Current.UiFontSize + 1;
        search.Margin = new Thickness(0, 0, 0, 8);
        Grid.SetRow(search, 0);
        root.Children.Add(search);

        var list = new ListBox
        {
            Background = ThemeService.Brush("ControlBackground"),
            Foreground = ThemeService.Brush("ControlForeground"),
            BorderBrush = ThemeService.Brush("ControlBorder"),
            BorderThickness = new Thickness(1),
            FontSize = AppSettings.Current.UiFontSize
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(list, "PaletteList");
        Grid.SetRow(list, 1);
        root.Children.Add(list);

        var hint = DialogUi.Hint("↑↓ move · Enter run · Esc cancel");
        Grid.SetRow(hint, 2);
        root.Children.Add(hint);

        dlg.Content = root;

        var filtered = new List<PaletteCommand>(commands);

        void Rebuild(string query)
        {
            filtered = string.IsNullOrWhiteSpace(query)
                ? commands.ToList()
                : commands.Where(c =>
                        c.Title.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        c.Detail.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        c.Shortcut.Contains(query, StringComparison.OrdinalIgnoreCase))
                    .ToList();

            list.Items.Clear();
            foreach (var command in filtered)
            {
                var title = new TextBlock
                {
                    Text = command.Title,
                    Foreground = ThemeService.Brush("ControlForeground"),
                    FontWeight = FontWeights.SemiBold
                };

                var row = new StackPanel();
                var titleRow = new DockPanel { LastChildFill = true };
                var shortcut = new TextBlock
                {
                    Text = command.Shortcut,
                    Foreground = ThemeService.Brush("FaintForeground"),
                    FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 2),
                    Margin = new Thickness(10, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                DockPanel.SetDock(shortcut, Dock.Right);
                titleRow.Children.Add(shortcut);
                titleRow.Children.Add(title);
                row.Children.Add(titleRow);

                if (!string.IsNullOrWhiteSpace(command.Detail))
                    row.Children.Add(new TextBlock
                    {
                        Text = command.Detail,
                        Foreground = ThemeService.Brush("MutedForeground"),
                        FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 2),
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        Margin = new Thickness(0, 1, 0, 0)
                    });

                list.Items.Add(new ListBoxItem
                {
                    Content = row,
                    Tag = command,
                    Padding = new Thickness(8, 5, 8, 5),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch
                });
            }

            if (list.Items.Count > 0)
                list.SelectedIndex = 0;
        }

        PaletteCommand? chosen = null;

        void Accept()
        {
            if (list.SelectedItem is ListBoxItem { Tag: PaletteCommand command })
            {
                chosen = command;
                dlg.DialogResult = true;
                dlg.Close();
            }
        }

        search.TextChanged += (_, _) => Rebuild(search.Text);
        search.PreviewKeyDown += (_, e) =>
        {
            switch (e.Key)
            {
                case Key.Down:
                    if (list.Items.Count > 0)
                        list.SelectedIndex = Math.Min(list.Items.Count - 1, list.SelectedIndex + 1);
                    e.Handled = true;
                    break;
                case Key.Up:
                    if (list.Items.Count > 0)
                        list.SelectedIndex = Math.Max(0, list.SelectedIndex - 1);
                    e.Handled = true;
                    break;
                case Key.Enter:
                    Accept();
                    e.Handled = true;
                    break;
            }
        };

        list.MouseDoubleClick += (_, _) => Accept();
        dlg.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
            {
                dlg.Close();
                e.Handled = true;
            }
        };

        Rebuild("");
        dlg.Loaded += (_, _) => search.Focus();
        dlg.ShowDialog();
        return chosen;
    }
}
