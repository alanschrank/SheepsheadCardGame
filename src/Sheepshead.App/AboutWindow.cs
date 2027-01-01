using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Sheepshead.App;

/// <summary>Which version this is, where it comes from, and what to include when reporting a problem.</summary>
public sealed class AboutWindow : InfoWindow
{
    private const string Repository = "https://github.com/alanschrank/SheepsheadCardGame";
    public const string Readme = Repository + "/blob/main/README.md", Issues = Repository + "/issues";

    private static readonly Assembly App = typeof(AboutWindow).Assembly;

    /// <summary>The version, followed by + and the exact commit if known.</summary>
    private static readonly string FullVersion = App.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "";
    private static readonly string Released = App.GetCustomAttributes<AssemblyMetadataAttribute>().FirstOrDefault(a => a.Key == "ReleaseDate")?.Value ?? "";

    public AboutWindow() : base("About Sheepshead", 500, 600)
    {
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;

        var icon = BitmapDecoder.Create(new Uri("pack://application:,,,/Sheepshead.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.MaxBy(f => f.PixelWidth);
        var version = FullVersion.Split('+')[0];
        var date = DateTime.TryParseExact(Released, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? $"Released {d.ToString("MMMM d, yyyy", CultureInfo.InvariantCulture)}" : "";
        Body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12),
            Children =
            {
                new Image { Source = icon, Width = 64, Height = 64, Margin = new Thickness(0, 0, 16, 0) },
                new StackPanel
                {
                    VerticalAlignment = VerticalAlignment.Center,
                    Children =
                    {
                        new TextBlock { Text = "Sheepshead", FontSize = 22, FontWeight = FontWeights.SemiBold },
                        new TextBlock { Text = $"Version {version}" },
                        new TextBlock { Text = date, Foreground = (Brush)FindResource("Muted") },
                    },
                },
            },
        });
        Paragraph("Five-handed Sheepshead against four computer players.");

        Heading("On GitHub");
        Link("Project page", Repository);
        Link("Readme", Readme);
        Link("Releases and what's new", $"{Repository}/releases");
        Link("Report a problem or suggest something", Issues);

        Heading("Your data");
        Paragraph("Settings and results stay on this PC. The game sends nothing anywhere and does not look for updates.");
        Paragraph("Copyright (c) 2026 Alan Schrank. Free software under the MIT License, without warranty. Made with .NET and WPF.");

        var copy = Button("Copy details", "Copies the versions of the game, .NET and Windows, to paste into a problem report", () => Clipboard.SetText($"Sheepshead {FullVersion}\n{RuntimeInformation.FrameworkDescription}\n{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}, running the {RuntimeInformation.ProcessArchitecture} game"));
        copy.Click += (_, _) => copy.Content = "Copied";
        var close = new Button { Content = "Close", IsCancel = true, IsDefault = true, Style = (Style)FindResource("PrimaryButton"), Margin = new Thickness(5, 0, 0, 0) };
        Body.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0),
            Children = { copy, Button("Open data folder", AppSettings.Folder, () => { Directory.CreateDirectory(AppSettings.Folder); Show(this, AppSettings.Folder); }), close },
        });
    }

    private Button Button(string text, string tip, Action action)
    {
        var button = new Button { Content = text, ToolTip = tip, Style = (Style)FindResource("ActionButton") };
        button.Click += (_, _) => Try(this, action);
        return button;
    }

    private void Link(string text, string address)
    {
        var link = new Hyperlink(new Run(text)) { NavigateUri = new Uri(address), ToolTip = address, Foreground = (Brush)FindResource("PartnerLine") };
        link.RequestNavigate += (_, e) => { e.Handled = true; Show(this, address); };
        Body.Children.Add(new TextBlock(link) { Margin = new Thickness(0, 0, 0, 5), HorizontalAlignment = HorizontalAlignment.Left });
    }

    /// <summary>Opens an address in the browser, or a folder.</summary>
    public static void Show(Window owner, string what) => Try(owner, () => Process.Start(new ProcessStartInfo(what) { UseShellExecute = true })?.Dispose());

    private static void Try(Window owner, Action action)
    {
        try { action(); }
        catch (Exception e) when (e is Win32Exception or ExternalException or IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(owner, e.Message, "Sheepshead");
        }
    }
}
