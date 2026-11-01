using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>
/// Modal popup shown when a newer GitHub release is available: the new version,
/// the release notes, and an Update button that downloads the release, swaps
/// the executable and restarts the app.
/// </summary>
public static class UpdateDialog
{
    private static readonly Brush FieldBackground = new SolidColorBrush(Color.FromRgb(0x3d, 0x3d, 0x3d));
    private static readonly Brush FieldForeground = new SolidColorBrush(Color.FromRgb(0xe0, 0xe0, 0xe0));
    private static readonly Brush FieldBorder = new SolidColorBrush(Color.FromRgb(0x55, 0x55, 0x55));
    private static readonly Brush LabelForeground = new SolidColorBrush(Color.FromRgb(0xaa, 0xaa, 0xaa));
    private static readonly Brush StatusForeground = new SolidColorBrush(Color.FromRgb(0x88, 0x88, 0x88));
    private static readonly Brush ErrorForeground = new SolidColorBrush(Color.FromRgb(0xe0, 0x7b, 0x7b));
    private static readonly Brush AccentGreen = new SolidColorBrush(Color.FromRgb(0x2d, 0x6d, 0x5d));

    private static TextBlock MakeLabel(string text) => new TextBlock
    {
        Text = text,
        Foreground = LabelForeground,
        Margin = new Thickness(0, 12, 0, 4),
        FontSize = 12
    };

    private static Button MakeButton(string content, string automationId, Brush background)
    {
        var button = new Button
        {
            Content = content,
            Background = background,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(10, 6, 10, 6),
            MinWidth = 84,
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = System.Windows.Input.Cursors.Hand
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    /// <summary>Shows the popup for <paramref name="info"/> owned by <paramref name="owner"/>.</summary>
    public static void Show(Window owner, UpdateInfo info)
    {
        var dlg = new Window
        {
            Title = "Update Available",
            Owner = owner,
            Width = 560,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = new SolidColorBrush(Color.FromRgb(0x1e, 0x1e, 0x1e))
        };

        var panel = new StackPanel { Margin = new Thickness(16) };

        panel.Children.Add(new TextBlock
        {
            Text = $"MultiAI {info.Version.ToString(3)} is available",
            Foreground = FieldForeground,
            FontSize = 16,
            FontWeight = FontWeights.Bold
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"You are running v{UpdateManager.CurrentVersion.ToString(3)}." +
                   " The update is downloaded, then the app restarts with the new version.",
            Foreground = LabelForeground,
            FontSize = 12,
            Margin = new Thickness(0, 6, 0, 0),
            TextWrapping = TextWrapping.Wrap
        });

        panel.Children.Add(MakeLabel("What's new"));
        var notes = new TextBox
        {
            Text = string.IsNullOrWhiteSpace(info.Notes)
                ? $"See the release page for what changed in {info.Version.ToString(3)}."
                : info.Notes,
            IsReadOnly = true,
            IsReadOnlyCaretVisible = true,
            Background = FieldBackground,
            Foreground = FieldForeground,
            BorderBrush = FieldBorder,
            FontSize = 12,
            Height = 200,
            TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalContentAlignment = VerticalAlignment.Top,
            Padding = new Thickness(6, 4, 6, 4)
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(notes, "UpdateNotesBox");
        panel.Children.Add(notes);

        var progressBar = new ProgressBar
        {
            Height = 4,
            Minimum = 0,
            Maximum = 100,
            Margin = new Thickness(0, 14, 0, 0),
            Visibility = Visibility.Collapsed
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(progressBar, "UpdateProgressBar");
        panel.Children.Add(progressBar);

        var status = new TextBlock
        {
            Foreground = StatusForeground,
            FontSize = 11,
            Margin = new Thickness(0, 6, 0, 0),
            Visibility = Visibility.Collapsed,
            TextWrapping = TextWrapping.Wrap
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(status, "UpdateStatusText");
        panel.Children.Add(status);

        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 14, 0, 0)
        };
        var updateButton = MakeButton("⬇ Update now", "UpdateNowButton", AccentGreen);
        var githubButton = MakeButton("View on GitHub", "UpdateGithubButton", FieldBackground);
        var laterButton = MakeButton("Later", "UpdateLaterButton", FieldBackground);
        buttonRow.Children.Add(updateButton);
        buttonRow.Children.Add(githubButton);
        buttonRow.Children.Add(laterButton);
        panel.Children.Add(buttonRow);

        void SetStatus(string text, bool error)
        {
            status.Text = text;
            status.Foreground = error ? ErrorForeground : StatusForeground;
            status.Visibility = Visibility.Visible;
        }

        void SetBusy(bool busy)
        {
            updateButton.IsEnabled = !busy;
            githubButton.IsEnabled = !busy;
            laterButton.IsEnabled = !busy;
            progressBar.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        }

        updateButton.Click += async (_, _) =>
        {
            SetBusy(true);
            SetStatus("Downloading update…", error: false);
            try
            {
                // Closing the dialog mid-download cancels it.
                using var cts = new CancellationTokenSource();
                dlg.Closed += (_, _) => cts.Cancel();

                var progress = new Progress<double>(p => progressBar.Value = p);
                string zipPath = await UpdateManager.DownloadUpdateAsync(info, progress, cts.Token);

                SetStatus("Preparing restart…", error: false);
                if (UpdateManager.ApplyUpdateAndRestart(zipPath, info))
                {
                    // Normal shutdown path stops sessions and saves the layout;
                    // the update script starts the new version once we're gone.
                    Application.Current.Shutdown();
                }
                else
                {
                    SetBusy(false);
                    SetStatus("Could not start the updater. The download is kept at: " + zipPath, error: true);
                }
            }
            catch (OperationCanceledException)
            {
                // Dialog was closed mid-download; nothing to report.
            }
            catch (Exception ex)
            {
                SetBusy(false);
                SetStatus($"Update failed: {ex.Message}", error: true);
            }
        };

        githubButton.Click += (_, _) =>
        {
            if (!string.IsNullOrEmpty(info.ReleaseUrl))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = info.ReleaseUrl,
                    UseShellExecute = true
                });
            }
        };

        laterButton.Click += (_, _) => dlg.Close();

        dlg.Content = panel;
        dlg.ShowDialog();
    }
}
