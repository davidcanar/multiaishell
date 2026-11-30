using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>Outcome of the settings dialog.</summary>
public sealed record SettingsDialogResult(bool Saved, bool ConfigImported, bool ImportFailed);

/// <summary>
/// The main settings dialog: appearance (theme/fonts), startup and shell
/// behavior, updates, dictation model management, and portable config
/// export/import. Applies immediately on OK and returns true when anything was
/// saved.
/// </summary>
public static class SettingsDialog
{
    private sealed record Choice(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    private static readonly Choice[] ShellChoices =
    {
        new("cmd", "Command Prompt (cmd)"),
        new("powershell", "PowerShell"),
        new("wsl", "WSL (Windows Subsystem for Linux)")
    };

    private static readonly Choice[] StartupChoices =
    {
        new("restore", "Restore the last layout"),
        new("blank", "Start with a blank workspace"),
        new("ask", "Ask at every startup")
    };

    private static readonly Choice[] ChannelChoices =
    {
        new("stable", "Stable releases only"),
        new("prerelease", "Prerelease builds too")
    };

    public static SettingsDialogResult Show(Window owner)
    {
        var settings = AppSettings.Current.Clone();
        var dlg = DialogUi.MakeWindow(owner, "MultiAI Settings", 680, sizeToHeight: false);
        dlg.Height = 680;
        dlg.ResizeMode = ResizeMode.CanResize;

        var root = new Grid { Margin = new Thickness(14) };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var scroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        var panel = new StackPanel();
        scroll.Content = panel;
        Grid.SetRow(scroll, 0);
        root.Children.Add(scroll);

        // ——— Appearance ———
        panel.Children.Add(DialogUi.Heading("Appearance"));

        var themeCombo = DialogUi.Combo("SettingsThemeCombo");
        themeCombo.ItemsSource = ThemeService.ThemeNames;
        themeCombo.SelectedItem = settings.Theme;
        panel.Children.Add(DialogUi.Row("Theme", themeCombo,
            "Dark, Light or Midnight. Applied to the whole window when you click OK."));

        var fontNames = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(s => s, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var uiFontCombo = DialogUi.Combo("SettingsUiFontCombo", width: 240, editable: true);
        uiFontCombo.ItemsSource = fontNames;
        uiFontCombo.Text = settings.UiFontFamily;
        var uiSizeBox = DialogUi.Field("SettingsUiSize");
        uiSizeBox.Width = 60;
        uiSizeBox.Text = settings.UiFontSize.ToString("0.#");
        var uiFontPanel = new StackPanel { Orientation = Orientation.Horizontal };
        uiFontPanel.Children.Add(uiFontCombo);
        uiFontPanel.Children.Add(new TextBlock
        {
            Text = "  Size",
            Foreground = ThemeService.Brush("MutedForeground"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0)
        });
        uiFontPanel.Children.Add(uiSizeBox);
        panel.Children.Add(DialogUi.Row("Interface font", uiFontPanel,
            "Used by the toolbar, headers, dialogs and status bar."));

        var consoleFontCombo = DialogUi.Combo("SettingsConsoleFontCombo", width: 240, editable: true);
        consoleFontCombo.ItemsSource = fontNames;
        consoleFontCombo.Text = settings.ConsoleFontFamily;
        var consoleSizeBox = DialogUi.Field("SettingsConsoleSize");
        consoleSizeBox.Width = 60;
        consoleSizeBox.Text = settings.ConsoleFontSize.ToString("0.#");
        var consoleFontPanel = new StackPanel { Orientation = Orientation.Horizontal };
        consoleFontPanel.Children.Add(consoleFontCombo);
        consoleFontPanel.Children.Add(new TextBlock
        {
            Text = "  Size",
            Foreground = ThemeService.Brush("MutedForeground"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 4, 0)
        });
        consoleFontPanel.Children.Add(consoleSizeBox);
        panel.Children.Add(DialogUi.Row("Console font", consoleFontPanel,
            "Fixed-pitch faces work best (Consolas, Cascadia Mono, Courier New). Applied to running consoles within ~2 s."));

        // ——— Behavior ———
        panel.Children.Add(DialogUi.Heading("Behavior"));

        var shellCombo = DialogUi.Combo("SettingsShellCombo");
        shellCombo.ItemsSource = ShellChoices;
        shellCombo.SelectedItem = ShellChoices.First(c => c.Key == settings.DefaultShell);
        panel.Children.Add(DialogUi.Row("Default shell", shellCombo,
            "Used when starting a session and by the per-tile terminal button. The agent runs inside this shell."));

        var startupCombo = DialogUi.Combo("SettingsStartupCombo");
        startupCombo.ItemsSource = StartupChoices;
        startupCombo.SelectedItem = StartupChoices.First(c => c.Key == settings.StartupBehavior);
        panel.Children.Add(DialogUi.Row("At startup", startupCombo,
            "\"Blank workspace\" starts a fresh grid without restoring sessions."));

        var confirmCheck = DialogUi.Check("Ask before closing sessions or exiting with running sessions",
            "SettingsConfirmCheck");
        confirmCheck.IsChecked = settings.ConfirmOnClose;
        panel.Children.Add(confirmCheck);

        // ——— Updates ———
        panel.Children.Add(DialogUi.Heading("Updates"));

        var channelCombo = DialogUi.Combo("SettingsChannelCombo");
        channelCombo.ItemsSource = ChannelChoices;
        channelCombo.SelectedItem = ChannelChoices.First(c => c.Key == settings.UpdateChannel);
        panel.Children.Add(DialogUi.Row("Update channel", channelCombo,
            "Prerelease builds are published on GitHub before the stable release."));

        var checkStartupCheck = DialogUi.Check("Check for updates when MultiAI starts", "SettingsCheckStartupCheck");
        checkStartupCheck.IsChecked = settings.CheckForUpdatesOnStartup;
        panel.Children.Add(checkStartupCheck);

        var checkNowRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var checkNowButton = DialogUi.MakeButton("Check for updates now", "SettingsCheckNow",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"));
        var checkStatus = new TextBlock
        {
            Foreground = ThemeService.Brush("MutedForeground"),
            FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        checkNowRow.Children.Add(checkNowButton);
        checkNowRow.Children.Add(checkStatus);
        panel.Children.Add(checkNowRow);

        // ——— Dictation ———
        panel.Children.Add(DialogUi.Heading("Dictation"));

        var modelCombo = DialogUi.Combo("SettingsDictationModelCombo", width: 320);
        modelCombo.ItemsSource = DictationManager.Models;
        modelCombo.SelectedItem = DictationManager.Models.FirstOrDefault(
            m => m.Id == DictationManager.SelectedModel?.Id);
        panel.Children.Add(DialogUi.Row("Speech model", modelCombo,
            "The selected model downloads (~460 MB) on the first 🎤 click."));

        var modelsPanel = new StackPanel();
        panel.Children.Add(modelsPanel);

        var modelsStatus = new TextBlock
        {
            Foreground = ThemeService.Brush("MutedForeground"),
            FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        };
        panel.Children.Add(modelsStatus);

        void RebuildModels()
        {
            modelsPanel.Children.Clear();
            modelsPanel.Children.Add(new TextBlock
            {
                Text = "Installed models",
                Foreground = ThemeService.Brush("MutedForeground"),
                FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
                Margin = new Thickness(0, 8, 0, 2)
            });

            bool anyInstalled = false;
            foreach (var model in DictationManager.Models)
            {
                bool installed = DictationManager.IsModelInstalled(model);
                anyInstalled |= installed;

                var row = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 2, 0, 2) };

                if (installed && DictationManager.State == DictationState.Idle)
                {
                    var deleteButton = DialogUi.MakeButton("Delete", $"DeleteModel_{model.Id}",
                        ThemeService.Brush("DangerBackground"), Brushes.White);
                    deleteButton.MinWidth = 70;
                    DockPanel.SetDock(deleteButton, Dock.Right);
                    deleteButton.Click += (_, _) =>
                    {
                        var confirm = MessageBox.Show(dlg,
                            $"Delete the installed files for “{model.DisplayName}”?\n" +
                            "It will be downloaded again the next time it is used.",
                            "Delete dictation model", MessageBoxButton.YesNo, MessageBoxImage.Question);
                        if (confirm != MessageBoxResult.Yes)
                            return;

                        try
                        {
                            bool deleted = DictationManager.DeleteModel(model);
                            modelsStatus.Text = deleted
                                ? $"Deleted {model.DisplayName}."
                                : "Could not delete the model files.";
                        }
                        catch (Exception ex)
                        {
                            modelsStatus.Text = ex.Message;
                        }
                        RebuildModels();
                    };
                    row.Children.Add(deleteButton);
                }

                long bytes = DictationManager.GetModelSizeBytes(model);
                row.Children.Add(new TextBlock
                {
                    Text = installed
                        ? $"{model.DisplayName} — installed ({bytes / (1024 * 1024)} MB)"
                        : $"{model.DisplayName} — not installed (~{model.TarballBytes / (1024 * 1024)} MB download)",
                    Foreground = ThemeService.Brush(installed ? "ControlForeground" : "MutedForeground"),
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                });
                modelsPanel.Children.Add(row);
            }

            if (!anyInstalled)
            {
                modelsPanel.Children.Add(new TextBlock
                {
                    Text = "No models installed yet.",
                    Foreground = ThemeService.Brush("FaintForeground"),
                    FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1)
                });
            }

            modelsPanel.Children.Add(DialogUi.Hint(
                "Models are stored in " + Path.Combine(AppSettings.ConfigDirectory, "asr") +
                " and are never included in config exports."));
        }

        RebuildModels();

        // ——— Data ———
        panel.Children.Add(DialogUi.Heading("Configuration"));

        panel.Children.Add(DialogUi.Row("Mode", new TextBlock
        {
            Text = AppSettings.IsPortable
                ? "Portable — config lives next to MultiAI.exe"
                : "Installed — config lives in %LOCALAPPDATA%\\MultiAI",
            Foreground = ThemeService.Brush("ControlForeground"),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center
        }, "Portable mode: start with --portable, or put a file named “portable” next to MultiAI.exe."));

        var configPathBox = DialogUi.Field("SettingsConfigPath");
        configPathBox.Text = AppSettings.ConfigDirectory;
        configPathBox.IsReadOnly = true;
        panel.Children.Add(DialogUi.Row("Config folder", configPathBox));

        var dataRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        var openFolderButton = DialogUi.MakeButton("Open folder", "SettingsOpenConfig",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"));
        var exportButton = DialogUi.MakeButton("Export…", "SettingsExportConfig",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"));
        var importButton = DialogUi.MakeButton("Import…", "SettingsImportConfig",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"));
        dataRow.Children.Add(openFolderButton);
        dataRow.Children.Add(exportButton);
        dataRow.Children.Add(importButton);
        panel.Children.Add(dataRow);
        panel.Children.Add(DialogUi.Hint(
            "Export bundles settings, layout, saved folders, agents and dictation choice into one zip. " +
            "Import overwrites those files; restart MultiAI afterwards."));

        // ——— Buttons ———
        var buttonRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };
        var okButton = DialogUi.MakeButton("OK", "SettingsOk",
            ThemeService.Brush("AccentBackground"), isDefault: true);
        var cancelButton = DialogUi.MakeButton("Cancel", "SettingsCancel",
            ThemeService.Brush("ControlBackground"), ThemeService.Brush("ControlForeground"),
            isCancel: true);
        buttonRow.Children.Add(okButton);
        buttonRow.Children.Add(cancelButton);
        Grid.SetRow(buttonRow, 1);
        root.Children.Add(buttonRow);

        dlg.Content = root;

        bool saved = false;
        bool imported = false;
        bool importFailed = false;

        // ——— Behavior of the dialog's own buttons ———
        openFolderButton.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = AppSettings.ConfigDirectory,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                checkStatus.Text = ex.Message;
            }
        };

        exportButton.Click += (_, _) =>
        {
            var sfd = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export MultiAI configuration",
                Filter = "MultiAI config archive (*.zip)|*.zip",
                FileName = "MultiAI-config.zip"
            };
            if (sfd.ShowDialog(dlg) != true) return;
            try
            {
                int count = ConfigExport.Export(sfd.FileName);
                checkStatus.Text = $"Exported {count} config file(s).";
            }
            catch (Exception ex)
            {
                checkStatus.Text = $"Export failed: {ex.Message}";
            }
        };

        importButton.Click += (_, _) =>
        {
            var ofd = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Import MultiAI configuration",
                Filter = "MultiAI config archive (*.zip)|*.zip"
            };
            if (ofd.ShowDialog(dlg) != true) return;

            // Validate the archive before suppressing writes. A mistyped or
            // corrupt file must not leave the app unable to save anything for
            // the rest of the session.
            int importable;
            try
            {
                importable = ConfigExport.CountImportable(ofd.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show(dlg,
                    $"Cannot import this archive: {ex.Message}\n\n" +
                    "No configuration files were changed.",
                    "Import configuration", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (importable == 0)
            {
                MessageBox.Show(dlg,
                    "This archive contains no recognized MultiAI configuration files.\n\n" +
                    "No configuration files were changed.",
                    "Import configuration", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            var confirm = MessageBox.Show(dlg,
                $"Importing will overwrite {importable} configuration file(s): settings, layout, " +
                "saved folders, agents and dictation choice.\n\nContinue?",
                "Import configuration", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (confirm != MessageBoxResult.Yes) return;

            AppSettings.SuppressConfigWrites = true;
            ConfigImportResult outcome;
            try
            {
                outcome = ConfigExport.Import(ofd.FileName);
            }
            catch (Exception ex)
            {
                // Import reads and validates the whole archive before writing,
                // so nothing was changed and suppressing writes is unnecessary.
                AppSettings.SuppressConfigWrites = false;
                MessageBox.Show(dlg,
                    $"Import failed before any file was written: {ex.Message}",
                    "Import configuration", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (outcome.Written == 0)
            {
                // The archive changed between validation and import; nothing
                // was overwritten, so let the user keep working.
                AppSettings.SuppressConfigWrites = false;
                MessageBox.Show(dlg,
                    "No configuration files were changed. " +
                    (outcome.Error is { } error ? error.Message : ""),
                    "Import configuration", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            if (outcome.Failed)
            {
                if (!outcome.FilesMayHaveChanged)
                {
                    // Every written file was rolled back to its previous
                    // contents; the app can keep saving normally.
                    AppSettings.SuppressConfigWrites = false;
                    MessageBox.Show(dlg,
                        $"Import failed and all {outcome.Reverted} file(s) were restored: " +
                        outcome.Error!.Message,
                        "Import configuration", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // A partial import could not be fully rolled back. Keep the
                // suppression flag and close: pressing OK would silently
                // discard changes (writes are suppressed until restart).
                importFailed = true;
                MessageBox.Show(dlg,
                    $"Import failed after writing {outcome.Written} file(s) and restored " +
                    $"{outcome.Reverted} of {outcome.Total}: {outcome.Error!.Message}\n\n" +
                    "Configuration files are protected from being overwritten until you restart MultiAI.",
                    "Import configuration", MessageBoxButton.OK, MessageBoxImage.Error);
                dlg.DialogResult = false;
                dlg.Close();
                return;
            }

            imported = true;
            MessageBox.Show(dlg,
                $"Imported {outcome.Written} config file(s).\n\n" +
                "Restart MultiAI to apply them. Until you restart, this instance will not " +
                "overwrite the imported layout when it closes.",
                "Import configuration", MessageBoxButton.OK, MessageBoxImage.Information);
            dlg.DialogResult = false;
            dlg.Close();
        };

        checkNowButton.Click += async (_, _) =>
        {
            checkNowButton.IsEnabled = false;
            checkStatus.Text = "Checking GitHub…";
            try
            {
                var channel = (channelCombo.SelectedItem as Choice)?.Key ?? "stable";
                var info = await UpdateManager.CheckForUpdateAsync(channel);
                if (!dlg.IsLoaded) return;
                if (info == null)
                {
                    checkStatus.Text = UpdateManager.LastCheckError is { } error
                        ? $"Check failed: {error}"
                        : $"You are up to date (v{UpdateManager.CurrentVersionText}).";
                }
                else
                {
                    checkStatus.Text = $"Version {info.DisplayVersion} is available.";
                    UpdateDialog.Show(dlg, info);
                }
            }
            catch (Exception ex)
            {
                checkStatus.Text = $"Check failed: {ex.Message}";
            }
            finally
            {
                checkNowButton.IsEnabled = true;
            }
        };

        okButton.Click += (_, _) =>
        {
            if (!double.TryParse(uiSizeBox.Text, out double uiSize) ||
                !double.IsFinite(uiSize) || uiSize < 9 || uiSize > 16)
            {
                MessageBox.Show(dlg, "Interface font size must be a number between 9 and 16.",
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                uiSizeBox.Focus();
                return;
            }
            if (!double.TryParse(consoleSizeBox.Text, out double consoleSize) ||
                !double.IsFinite(consoleSize) || consoleSize < 8 || consoleSize > 36)
            {
                MessageBox.Show(dlg, "Console font size must be a number between 8 and 36.",
                    "Settings", MessageBoxButton.OK, MessageBoxImage.Warning);
                consoleSizeBox.Focus();
                return;
            }

            string uiFont = uiFontCombo.Text.Trim();
            string consoleFont = consoleFontCombo.Text.Trim();
            if (uiFont.Length == 0) uiFont = "Segoe UI";
            if (consoleFont.Length == 0) consoleFont = "Consolas";

            settings.Theme = themeCombo.SelectedItem as string ?? "Dark";
            settings.UiFontFamily = uiFont;
            settings.UiFontSize = uiSize;
            settings.ConsoleFontFamily = consoleFont;
            settings.ConsoleFontSize = consoleSize;
            settings.DefaultShell = (shellCombo.SelectedItem as Choice)?.Key ?? "cmd";
            settings.StartupBehavior = (startupCombo.SelectedItem as Choice)?.Key ?? "restore";
            settings.ConfirmOnClose = confirmCheck.IsChecked == true;
            settings.UpdateChannel = (channelCombo.SelectedItem as Choice)?.Key ?? "stable";
            settings.CheckForUpdatesOnStartup = checkStartupCheck.IsChecked == true;

            var model = modelCombo.SelectedItem as DictationModel;
            if (model != null && model.Id != DictationManager.SelectedModel?.Id)
                DictationManager.SelectModel(model);

            AppSettings.Save(settings);
            ThemeService.Apply(settings);

            saved = true;
            dlg.DialogResult = true;
            dlg.Close();
        };

        cancelButton.Click += (_, _) => dlg.Close();

        bool? dialogResult = dlg.ShowDialog();
        return new SettingsDialogResult(dialogResult == true && saved, imported, importFailed);
    }
}
