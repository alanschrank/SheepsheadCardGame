using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using Sheepshead.Core;

namespace Sheepshead.App;

/// <summary>Totals per player, and every hand played, newest first.</summary>
public sealed class HistoryWindow : Window
{
    public HistoryWindow(GameHistory history, string[] names)
    {
        Title = "History";
        (Width, Height) = (Math.Min(1580, SystemParameters.WorkArea.Width), 760);
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        FontFamily = new FontFamily("Segoe UI");
        FontSize = 14;
        Background = (Brush)Application.Current.FindResource("Cream");
        Foreground = (Brush)Application.Current.FindResource("Ink");
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };

        var totals = Table("Totals");
        Column(totals, "Player", "[0]", false);
        string[] heads = ["Points", "Won", "Won %", "Lost", "Lost %", "Picked", "Won as picker", "Won %", "Lost as picker", "Lost %"];
        for (var i = 0; i < heads.Length; i++) Column(totals, heads[i], $"[{i + 1}]", true);
        totals.ItemsSource = Enumerable.Range(0, Hand.Players).Select(s =>
        {
            var t = history.Totals(s);
            var decided = t.Wins + t.Losses;
            return new[]
            {
                names[s], Signed(t.Points), $"{t.Wins}", Percent(t.Wins, decided), $"{t.Losses}", Percent(t.Losses, decided),
                $"{t.Picked}", $"{t.PickedWon}", Percent(t.PickedWon, t.Picked), $"{t.PickedLost}", Percent(t.PickedLost, t.Picked),
            };
        }).ToList();

        var hands = Table("Hands");
        string[] columns = ["Hand", "Played", "Game", "Picker", "Partner", "Result", "Counts", .. names, "Special", "Cracks", "Blitzes"];
        for (var i = 0; i < columns.Length; i++) Column(hands, columns[i], $"[{i}]", i == 0 || i is >= 6 and < 7 + Hand.Players);
        hands.ItemsSource = history.Records.Select((r, i) => Row(r, i + 1, names)).Reverse().ToList();

        var body = new DockPanel { Margin = new Thickness(20, 14, 20, 18) };
        Add(Heading("Totals"));
        Add(totals);
        Add(Heading(history.Records.Count == 0 ? "No hands played yet" : $"Hands played: {history.Records.Count}"));
        body.Children.Add(hands);
        Content = body;

        void Add(UIElement e) { DockPanel.SetDock(e, Dock.Top); body.Children.Add(e); }
    }

    private static string[] Row(HandRecord r, int number, string[] names)
    {
        var winners = string.Join(", ", Enumerable.Range(0, Hand.Players).Where(s => r.Scores[s] > 0).Select(s => names[s]));
        return
        [
            $"{number}", r.Played.ToString("g"), r.Game == PartnerMethod.CalledAce ? "Called ace" : "Jack of diamonds",
            r.Picker is { } p ? names[p] : "Leaster", r.Partner is { } q ? names[q] : r.Picker is null ? "" : "Alone",
            r.Picker is null ? $"Won by {(winners == "" ? "nobody" : winners)}" : $"{(r.PickerWon ? "Won" : "Lost")} with {r.PickerPoints}",
            $"×{r.Multiplier}", .. r.Scores.Select(Signed),
            r.Feat == Feat.None ? "" : $"{(r.Feat == Feat.NoTricker ? "No tricker" : "No schneider")} by {(r.PickerWon ? "picker" : "opponents")}",
            Cracks(r, names), Blitzes(r, names),
        ];
    }

    // Results from before these were saved may have been doubled by any of them.
    private static string Missing(HandRecord r) => r.Multiplier > 1 ? "Not recorded" : "";

    private static string Cracks(HandRecord r, string[] names) => r.Cracks is not { } seats ? Missing(r)
        : string.Join(", ", seats.Select((s, i) => $"{names[s]} {(i == 0 ? "cracked" : i == 1 ? "recracked" : "re-recracked")}"));

    private static string Blitzes(HandRecord r, string[] names) => r.Blitzes is not { } pairs ? Missing(r)
        : string.Join(", ", Enumerable.Range(0, Hand.Players).Where(s => pairs[s] != 0).Select(s => $"{names[s]}: {Blitz.Name(pairs[s])}"));

    private static string Percent(int part, int whole) => SeatTotals.Percent(part, whole) is { } p ? $"{p:0}%" : "–";

    private static string Signed(int n) => n.ToString("+0;−0;0");

    private static TextBlock Heading(string text) => new() { Text = text, FontSize = 17, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 6) };

    private static DataGrid Table(string name)
    {
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, CanUserSortColumns = false, CanUserAddRows = false, CanUserResizeRows = false, CanUserReorderColumns = false,
            HeadersVisibility = DataGridHeadersVisibility.Column, GridLinesVisibility = DataGridGridLinesVisibility.Horizontal,
            HorizontalGridLinesBrush = new SolidColorBrush(Color.FromRgb(0xDD, 0xD3, 0xBC)), BorderThickness = new Thickness(0),
            Background = Brushes.Transparent, RowBackground = Brushes.Transparent, MinRowHeight = 27, SelectionMode = DataGridSelectionMode.Single,
        };
        System.Windows.Automation.AutomationProperties.SetName(grid, name);
        return grid;
    }

    private static void Column(DataGrid grid, string head, string path, bool number)
    {
        var align = number ? TextAlignment.Right : TextAlignment.Left;
        var cell = new Style(typeof(TextBlock));
        cell.Setters.Add(new Setter(TextBlock.TextAlignmentProperty, align));
        cell.Setters.Add(new Setter(MarginProperty, new Thickness(8, 0, 8, 0)));
        cell.Setters.Add(new Setter(TextBlock.TextWrappingProperty, TextWrapping.Wrap));
        cell.Setters.Add(new Setter(VerticalAlignmentProperty, VerticalAlignment.Center));
        grid.Columns.Add(new DataGridTextColumn
        {
            Header = new TextBlock { Text = head, FontWeight = FontWeights.SemiBold, Margin = new Thickness(6, 2, 6, 2) },
            Binding = new Binding(path), ElementStyle = cell, MaxWidth = 190,
        });
    }
}
