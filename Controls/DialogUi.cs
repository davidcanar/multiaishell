using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using MultiAI.Helpers;

namespace MultiAI.Controls;

/// <summary>
/// Shared, theme-aware building blocks for the app's code-created dialogs.
/// Every brush is looked up from the active theme at call time, so a dialog
/// opened after a theme switch is always consistent.
/// </summary>
internal static class DialogUi
{
    public static Window MakeWindow(Window owner, string title, double width, bool sizeToHeight = true)
    {
        return new Window
        {
            Title = title,
            Owner = owner,
            Width = width,
            SizeToContent = sizeToHeight ? SizeToContent.Height : SizeToContent.Manual,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            Background = ThemeService.Brush("WindowBackground"),
            Foreground = ThemeService.Brush("ControlForeground"),
            FontFamily = new FontFamily(AppSettings.Current.UiFontFamily),
            FontSize = AppSettings.Current.UiFontSize
        };
    }

    public static TextBlock Heading(string text) => new()
    {
        Text = text,
        Foreground = ThemeService.Brush("AccentForeground"),
        FontSize = AppSettings.Current.UiFontSize + 1,
        FontWeight = FontWeights.SemiBold,
        Margin = new Thickness(0, 14, 0, 6)
    };

    public static TextBlock Label(string text) => new()
    {
        Text = text,
        Foreground = ThemeService.Brush("MutedForeground"),
        FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 1),
        TextWrapping = TextWrapping.Wrap,
        VerticalAlignment = VerticalAlignment.Center
    };

    public static TextBlock Hint(string text) => new()
    {
        Text = text,
        Foreground = ThemeService.Brush("FaintForeground"),
        FontSize = Math.Max(9, AppSettings.Current.UiFontSize - 2),
        TextWrapping = TextWrapping.Wrap,
        Margin = new Thickness(0, 4, 0, 0)
    };

    public static TextBox Field(string automationId, bool multiline = false, double height = 0)
    {
        var box = new TextBox
        {
            Background = ThemeService.Brush("ControlBackground"),
            Foreground = ThemeService.Brush("ControlForeground"),
            BorderBrush = ThemeService.Brush("ControlBorder"),
            CaretBrush = ThemeService.Brush("ControlForeground"),
            Padding = new Thickness(6, 4, 6, 4),
            VerticalContentAlignment = multiline ? VerticalAlignment.Top : VerticalAlignment.Center,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            AcceptsReturn = multiline,
            VerticalScrollBarVisibility = multiline ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled
        };
        if (multiline && height > 0) box.Height = height;
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, automationId);
        return box;
    }

    public static Button MakeButton(string content, string automationId, Brush background,
        Brush? foreground = null, bool isDefault = false, bool isCancel = false)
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
            Cursor = Cursors.Hand,
            IsDefault = isDefault,
            IsCancel = isCancel
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, automationId);
        return button;
    }

    public static ComboBox Combo(string automationId, double width = 0, bool editable = false)
    {
        var combo = new ComboBox
        {
            Background = ThemeService.Brush("ControlBackground"),
            Foreground = ThemeService.Brush("ControlForeground"),
            BorderBrush = ThemeService.Brush("ControlBorder"),
            IsEditable = editable,
            Height = 24,
            FontSize = AppSettings.Current.UiFontSize
        };
        if (width > 0) combo.Width = width;
        System.Windows.Automation.AutomationProperties.SetAutomationId(combo, automationId);
        return combo;
    }

    public static CheckBox Check(string content, string automationId)
    {
        var box = new CheckBox
        {
            Content = content,
            Foreground = ThemeService.Brush("ControlForeground"),
            Margin = new Thickness(0, 6, 0, 0)
        };
        System.Windows.Automation.AutomationProperties.SetAutomationId(box, automationId);
        return box;
    }

    /// <summary>A label + control row (2 columns, label fixed width).</summary>
    public static Grid Row(string label, UIElement control, string? hint = null)
    {
        var grid = new Grid { Margin = new Thickness(0, 3, 0, 3) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var text = Label(label);
        text.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(text, 0);
        grid.Children.Add(text);

        var host = new StackPanel();
        host.Children.Add(control);
        if (hint != null)
        {
            host.Children.Add(Hint(hint));
        }
        Grid.SetColumn(host, 1);
        grid.Children.Add(host);
        return grid;
    }

    public static Border Card(UIElement content, Brush? border = null) => new()
    {
        Background = ThemeService.Brush("ControlBackground"),
        BorderBrush = border ?? ThemeService.Brush("ControlBorder"),
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(4),
        Padding = new Thickness(10),
        Margin = new Thickness(0, 3, 0, 3),
        Child = content
    };
}
