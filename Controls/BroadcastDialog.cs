using System.Windows;
using System.Windows.Controls;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>
/// Ctrl+Shift+B: type one line and submit it to every running session. Each
/// console receives the text as a single bracketed paste followed by Enter.
/// </summary>
public static class BroadcastDialog
{
    /// <summary>Returns the text to broadcast, or null when cancelled.</summary>
    public static string? Show(Window owner, int runningCount)
    {
        var dlg = DialogUi.MakeWindow(owner, "Broadcast to running sessions", 520);
        var panel = new StackPanel { Margin = new Thickness(16) };

        panel.Children.Add(new TextBlock
        {
            Text = $"Send one line to {runningCount} running session(s).",
            Foreground = ThemeService.Brush("ControlForeground"),
            FontSize = AppSettings.Current.UiFontSize + 1,
            FontWeight = FontWeights.SemiBold
        });
        panel.Children.Add(DialogUi.Hint(
            "The text is pasted into each console and submitted with Enter — " +
            "use it for commands like “run the tests” or “summarize what you changed”."));

        var input = DialogUi.Field("BroadcastField");
        input.AcceptsReturn = false;
        input.Margin = new Thickness(0, 12, 0, 0);
        panel.Children.Add(input);

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var sendButton = DialogUi.MakeButton("Send", "BroadcastSend",
            ThemeService.Brush("AccentBackground"), isDefault: true);
        sendButton.IsEnabled = false;
        var cancelButton = DialogUi.MakeButton("Cancel", "BroadcastCancel",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"),
            isCancel: true);
        buttonRow.Children.Add(sendButton);
        buttonRow.Children.Add(cancelButton);
        panel.Children.Add(buttonRow);

        dlg.Content = panel;

        input.TextChanged += (_, _) => sendButton.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);

        bool confirmed = false;
        sendButton.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(input.Text)) return;
            confirmed = true;
            dlg.DialogResult = true;
            dlg.Close();
        };
        cancelButton.Click += (_, _) => dlg.Close();

        dlg.Loaded += (_, _) => input.Focus();
        return dlg.ShowDialog() == true && confirmed ? input.Text.Trim() : null;
    }
}
