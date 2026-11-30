using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>
/// Lets the user pick the local dictation model. Shown on the first 🎤 click
/// (nothing downloaded yet) and on right-click of the 🎤 button (switching).
/// Selection is persisted by <see cref="DictationManager.SelectModel"/>; the
/// download itself happens afterwards, when dictation actually starts.
/// </summary>
public static class DictationModelDialog
{
    private static Brush CardBackground => ThemeService.Brush("ControlBackground");
    private static Brush CardSelectedBorder => ThemeService.Brush("AccentForeground");
    private static Brush CardBorder => ThemeService.Brush("ControlBorder");
    private static Brush TextForeground => ThemeService.Brush("ControlForeground");
    private static Brush MutedForeground => ThemeService.Brush("MutedForeground");
    private static Brush AccentBackground => ThemeService.Brush("AccentBackground");

    /// <summary>Returns the chosen model, or null when cancelled.</summary>
    public static DictationModel? Show(Window owner, bool switchMode)
    {
        var dlg = new Window
        {
            Title = switchMode ? "Switch dictation model" : "Choose dictation model",
            Owner = owner,
            Width = 560,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Background = ThemeService.Brush("WindowBackground"),
            Foreground = ThemeService.Brush("ControlForeground"),
            FontFamily = new FontFamily(AppSettings.Current.UiFontFamily),
            FontSize = AppSettings.Current.UiFontSize
        };

        var panel = new StackPanel { Margin = new Thickness(16) };
        dlg.Content = panel;

        panel.Children.Add(new TextBlock
        {
            Text = switchMode
                ? "The next dictation uses the model you pick. Switching loads it on demand."
                : "Dictation runs a local speech model on this machine — fully offline. " +
                  "Pick the one to download once (~460 MB):",
            Foreground = MutedForeground,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 0, 0, 10)
        });

        var cards = new Dictionary<DictationModel, Border>();
        foreach (var model in DictationManager.Models)
        {
            var card = BuildModelCard(model);
            cards[model] = card;
            panel.Children.Add(card);
        }

        bool hasSelection = false;
        var selected = new List<DictationModel>(1);
        Button okButton = null!; // assigned below; SelectCard enables it and rewrites its label

        void SelectCard(DictationModel model)
        {
            selected.Clear();
            selected.Add(model);
            foreach (var (m, card) in cards)
            {
                card.BorderBrush = m == model ? CardSelectedBorder : CardBorder;
                card.BorderThickness = new Thickness(m == model ? 2 : 1);
                card.Margin = new Thickness(0, 0, 0, 8);
            }
            hasSelection = true;
            okButton.IsEnabled = true;
            okButton.Content = DictationManager.IsModelInstalled(model) ? "Use" : "Download & Use";
        }

        // Make the cards clickable (local function, so it may capture okButton
        // which is declared further down).
        foreach (var (m, card) in cards)
        {
            var captured = m;
            System.Windows.Automation.AutomationProperties.SetAutomationId(card, $"DictationModel_{captured.Id}");
            card.MouseLeftButtonDown += (_, _) => SelectCard(captured);
        }

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 8, 0, 0)
        };

        okButton = new Button
        {
            Content = "Use",
            Background = AccentBackground,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 6, 10, 6),
            MinWidth = 110,
            Cursor = Cursors.Hand,
            IsEnabled = false,
            IsDefault = true
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(okButton, "DictationModelOkButton");
        okButton.Click += (_, _) =>
        {
            if (!hasSelection) return;
            var model = selected[0];
            if (DictationManager.SelectedModel?.Id != model.Id)
                DictationManager.SelectModel(model);
            dlg.DialogResult = true;
            dlg.Close();
        };

        var cancelButton = new Button
        {
            Content = "Cancel",
            Background = ThemeService.Brush("ControlBackground"),
            Foreground = TextForeground,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 6, 10, 6),
            MinWidth = 84,
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Hand,
            IsCancel = true
        };

        buttonRow.Children.Add(okButton);
        buttonRow.Children.Add(cancelButton);
        panel.Children.Add(buttonRow);

        // Pre-select the current choice so "switch" flows are one click.
        if (DictationManager.SelectedModel is { } current)
            SelectCard(current);

        if (dlg.ShowDialog() == true && selected.Count > 0)
            return selected[0];
        return null;
    }

    private static Border BuildModelCard(DictationModel model)
    {
        var stack = new StackPanel { Margin = new Thickness(10) };

        var nameRow = new StackPanel { Orientation = Orientation.Horizontal };
        nameRow.Children.Add(new TextBlock
        {
            Text = model.DisplayName,
            Foreground = TextForeground,
            FontSize = 13,
            FontWeight = FontWeights.SemiBold
        });
        nameRow.Children.Add(new TextBlock
        {
            Text = DictationManager.IsModelInstalled(model) ? "  ✓ installed" : $"  ~{model.TarballBytes / (1024 * 1024)} MB download",
            Foreground = MutedForeground,
            FontSize = 11,
            VerticalAlignment = VerticalAlignment.Center
        });
        stack.Children.Add(nameRow);

        stack.Children.Add(new TextBlock
        {
            Text = model.Description,
            Foreground = MutedForeground,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });

        var border = new Border
        {
            Background = CardBackground,
            BorderBrush = CardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(4),
            Child = stack,
            Cursor = Cursors.Hand,
            Margin = new Thickness(0, 0, 0, 8)
        };

        return border;
    }
}
