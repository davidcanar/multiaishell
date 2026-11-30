using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiAI.Helpers;
using MultiAI.Models;

namespace MultiAI.Controls;

/// <summary>Values returned by the session properties dialog.</summary>
public sealed record SessionPropertiesResult(
    string Name, string Tag, string Notes, string Color, bool IsPinned, bool IsNameCustomized);

/// <summary>
/// Session properties (F2): display name, tag, notes, accent color and pin
/// state. Name can follow the saved folder label or be independent of it.
/// </summary>
public static class SessionPropertiesDialog
{
    public static SessionPropertiesResult? Show(Window owner, SessionInfo session)
    {
        var dlg = DialogUi.MakeWindow(owner, "Session properties", 520);
        var panel = new StackPanel { Margin = new Thickness(16) };

        panel.Children.Add(DialogUi.Label("Name"));
        var nameBox = DialogUi.Field("SessionNameField");
        nameBox.Text = session.Name;
        panel.Children.Add(Card(nameBox, margin: new Thickness(0, 3, 0, 6)));

        var followBox = DialogUi.Check("Follow the saved folder's label", "FollowFolderLabelCheck");
        followBox.IsChecked = !session.IsNameCustomized;
        panel.Children.Add(followBox);
        panel.Children.Add(DialogUi.Hint(
            "When checked, picking a saved folder renames the session. Uncheck to keep a custom name."));

        panel.Children.Add(LabelBlock("Tag"));
        var tagBox = DialogUi.Field("SessionTagField");
        tagBox.Text = session.Tag;
        panel.Children.Add(Card(tagBox, margin: new Thickness(0, 3, 0, 6)));

        panel.Children.Add(LabelBlock("Notes / current task"));
        var notesBox = DialogUi.Field("SessionNotesField", multiline: true, height: 78);
        notesBox.Text = session.Notes;
        panel.Children.Add(Card(notesBox, margin: new Thickness(0, 3, 0, 6)));
        panel.Children.Add(DialogUi.Hint("Shown in the tile and tab tooltips."));

        panel.Children.Add(LabelBlock("Accent color"));
        var colorCombo = DialogUi.Combo("SessionColorCombo");
        var colorChoices = new List<ColorChoice>
        {
            new("None", "")
        };
        foreach (var (colorName, hex) in SessionControl.AccentColors)
            colorChoices.Add(new ColorChoice(colorName, hex));

        // Preserve a color that came from a hand-edited/imported layout instead
        // of silently resetting it to None when the dialog is accepted.
        if (!string.IsNullOrWhiteSpace(session.Color) &&
            !colorChoices.Any(c => string.Equals(c.Hex, session.Color, StringComparison.OrdinalIgnoreCase)))
        {
            colorChoices.Add(new ColorChoice($"Custom ({session.Color})", session.Color));
        }

        colorCombo.ItemsSource = colorChoices;
        colorCombo.SelectedItem = colorChoices.FirstOrDefault(c =>
            string.Equals(c.Hex, session.Color, StringComparison.OrdinalIgnoreCase)) ?? colorChoices[0];
        panel.Children.Add(Card(colorCombo, margin: new Thickness(0, 3, 0, 6)));

        var pinBox = DialogUi.Check("★  Pin this session", "SessionPinCheck");
        pinBox.IsChecked = session.IsPinned;
        panel.Children.Add(pinBox);
        panel.Children.Add(DialogUi.Hint(
            "Pinned sessions show a star and are kept by “Remove All Closed”."));

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 16, 0, 0)
        };
        var okButton = DialogUi.MakeButton("OK", "SessionPropertiesOk",
            ThemeService.Brush("AccentBackground"), isDefault: true);
        var cancelButton = DialogUi.MakeButton("Cancel", "SessionPropertiesCancel",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"),
            isCancel: true);
        buttonRow.Children.Add(okButton);
        buttonRow.Children.Add(cancelButton);
        panel.Children.Add(buttonRow);

        dlg.Content = panel;

        bool confirmed = false;
        okButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(nameBox.Text))
            {
                MessageBox.Show(dlg, "Please enter a session name.", "Session properties",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                nameBox.Focus();
                return;
            }
            confirmed = true;
            dlg.DialogResult = true;
            dlg.Close();
        };
        cancelButton.Click += (_, _) => dlg.Close();

        dlg.Loaded += (_, _) =>
        {
            nameBox.Focus();
            nameBox.SelectAll();
        };

        if (dlg.ShowDialog() != true || !confirmed)
            return null;

        string name = nameBox.Text.Trim();
        var choice = colorCombo.SelectedItem as ColorChoice ?? colorChoices[0];

        // A typed name is a custom name, even when the "follow the saved
        // folder's label" box is still checked: otherwise the caller would
        // immediately overwrite it with the folder label.
        bool nameChanged = !string.Equals(name, session.Name, StringComparison.Ordinal);

        return new SessionPropertiesResult(
            name,
            tagBox.Text.Trim(),
            notesBox.Text.Trim(),
            choice.Hex,
            pinBox.IsChecked == true,
            !(followBox.IsChecked == true) || nameChanged);
    }

    private static TextBlock LabelBlock(string text) => new()
    {
        Text = text,
        Foreground = ThemeService.Brush("MutedForeground"),
        FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
        Margin = new Thickness(0, 8, 0, 0)
    };

    private static Border Card(UIElement content, Thickness margin) => new()
    {
        Background = ThemeService.Brush("ControlBackground"),
        BorderBrush = ThemeService.Brush("ControlBorder"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(3),
        Padding = new Thickness(2),
        Margin = margin,
        Child = content
    };

    private sealed record ColorChoice(string Name, string Hex)
    {
        public override string ToString() => Name;
    }
}
