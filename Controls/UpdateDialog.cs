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
    private static Brush FieldBackground => ThemeService.Brush("ControlBackground");
    private static Brush FieldForeground => ThemeService.Brush("ControlForeground");
    private static Brush FieldBorder => ThemeService.Brush("ControlBorder");
    private static Brush LabelForeground => ThemeService.Brush("MutedForeground");
    private static Brush StatusForeground => ThemeService.Brush("MutedForeground");
    private static Brush ErrorForeground => new SolidColorBrush(Color.FromRgb(0xe0, 0x7b, 0x7b));
    private static Brush AccentGreen => ThemeService.Brush("AccentBackground");

    private static TextBlock MakeLabel(string text) => new TextBlock
    {
        Text = text,
        Foreground = LabelForeground,
        Margin = new Thickness(0, 12, 0, 4),
        FontSize = 12
    };

    private static Button MakeButton(string content, string automationId, Brush background,
        Brush? foreground = null)
    {
        var button = new Button
        {
            Content = content,
            Background = background,
            Foreground = foreground ?? Brushes.White,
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
            Background = ThemeService.Brush("WindowBackground"),
            Foreground = ThemeService.Brush("ControlForeground"),
            FontFamily = new FontFamily(AppSettings.Current.UiFontFamily),
            FontSize = AppSettings.Current.UiFontSize
        };

        var panel = new StackPanel { Margin = new Thickness(16) };

        panel.Children.Add(new TextBlock
        {
            Text = $"MultiAI {info.DisplayVersion} is available",
            Foreground = FieldForeground,
            FontSize = 16,
            FontWeight = FontWeights.Bold
        });
        panel.Children.Add(new TextBlock
        {
            Text = $"You are running v{UpdateManager.CurrentVersionText}." +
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
                ? $"See the release page for what changed in {info.DisplayVersion}."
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
        var githubButton = MakeButton("View on GitHub", "UpdateGithubButton", FieldBackground, FieldForeground);
        var laterButton = MakeButton("Later", "UpdateLaterButton", FieldBackground, FieldForeground);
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

        var mainWindow = Application.Current.MainWindow as MainWindow;

        updateButton.Click += async (_, _) =>
        {
            SetBusy(true);
            SetStatus("Downloading update…", error: false);

            bool canceled = false;
            bool prepared = false;
            using var cts = new CancellationTokenSource();

            // Closing the dialog cancels the download and must also stop the
            // restart. The CTS is disposed when this handler returns, but the
            // dialog can close later, so guard the cancel.
            EventHandler? onDialogClosed = null;
            onDialogClosed = (_, _) =>
            {
                canceled = true;
                try { cts.Cancel(); }
                catch (ObjectDisposedException) { }
            };
            dlg.Closed += onDialogClosed;

            try
            {
                var progress = new Progress<double>(p => progressBar.Value = p);
                string zipPath = await UpdateManager.DownloadUpdateAsync(info, progress, cts.Token);

                if (canceled || !dlg.IsLoaded) return;
                SetStatus("Preparing restart…", error: false);

                // Application.Shutdown() closes windows without allowing the
                // async Closing handler to finish, so stop sessions and save
                // the layout through the main window first.
                if (mainWindow != null)
                {
                    prepared = await mainWindow.PrepareForUpdateAsync(dlg);
                    if (!prepared)
                    {
                        SetBusy(false);
                        SetStatus("Update postponed. The download is kept at: " + zipPath, error: false);
                        return;
                    }

                    // The user closed the dialog while sessions were stopping.
                    if (canceled || !dlg.IsLoaded)
                    {
                        mainWindow.AbortUpdatePreparation();
                        return;
                    }
                }

                if (UpdateManager.ApplyUpdateAndRestart(zipPath, info))
                {
                    // Sessions are stopped and the layout is saved; the update
                    // script starts the new version once this process exits.
                    dlg.Close();
                    Application.Current.Shutdown();
                }
                else
                {
                    if (prepared) mainWindow?.AbortUpdatePreparation();
                    if (!dlg.IsLoaded) return;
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
                if (prepared) mainWindow?.AbortUpdatePreparation();
                if (!dlg.IsLoaded) return;
                SetBusy(false);
                SetStatus($"Update failed: {ex.Message}", error: true);
            }
            finally
            {
                dlg.Closed -= onDialogClosed;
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
