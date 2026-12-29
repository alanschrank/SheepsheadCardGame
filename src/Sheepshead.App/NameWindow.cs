using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Sheepshead.App;

/// <summary>Asks for the name to save a configuration under.</summary>
public sealed class NameWindow : Window
{
    private readonly TextBox box = new() { MaxLength = Configurations.MaxName, Padding = new Thickness(5), Margin = new Thickness(0, 6, 0, 16) };

    public string Chosen => box.Text.Trim();

    public NameWindow(string suggestion)
    {
        (Title, Width, SizeToContent, ResizeMode, ShowInTaskbar) = ("Save configuration", 420, SizeToContent.Height, ResizeMode.NoResize, false);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        (FontFamily, FontSize) = (new FontFamily("Segoe UI"), 14);
        (Background, Foreground) = ((Brush)FindResource("Cream"), (Brush)FindResource("Ink"));
        AutomationProperties.SetName(box, "Configuration name");
        box.Text = suggestion;

        var save = new Button { Content = "Save", IsDefault = true, IsEnabled = Chosen != "", Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(5, 0, 0, 0) };
        save.Click += (_, _) => DialogResult = true;
        box.TextChanged += (_, _) => save.IsEnabled = Chosen != "";
        var cancel = new Button { Content = "Cancel", IsCancel = true, Style = (Style)FindResource("ActionButton") };
        Content = new StackPanel
        {
            Margin = new Thickness(22, 18, 22, 18),
            Children =
            {
                new TextBlock { Text = "Name for these settings" }, box,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } },
            },
        };
        Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
    }
}
