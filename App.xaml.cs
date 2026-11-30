using System.IO;
using System.Windows;
using System.Windows.Threading;
using MultiAI.Helpers;

namespace MultiAI;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : System.Windows.Application
{
    public App()
    {
        DispatcherUnhandledException += (s, e) =>
        {
            try
            {
                File.AppendAllText(Path.Combine(Path.GetTempPath(), "multiai-log.txt"),
                    $"UNHANDLED: {e.Exception}\n");
            }
            catch { }
            e.Handled = true;
        };
    }

    /// <summary>
    /// Applies the saved theme/fonts before creating the main window, then
    /// shows it. StartupUri is intentionally not used so the theme resources
    /// exist before any XAML with {DynamicResource} is loaded.
    /// </summary>
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        try
        {
            ThemeService.Apply(AppSettings.Current);
        }
        catch (Exception ex)
        {
            Log($"Theme apply failed: {ex.Message}");
        }

        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }

    internal static void Log(string message)
    {
        try
        {
            File.AppendAllText(Path.Combine(Path.GetTempPath(), "multiai-log.txt"),
                $"{DateTime.Now:HH:mm:ss.fff} {message}\n");
        }
        catch { }
    }
}
