using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Sheepshead.Core;

namespace Sheepshead.App;

/// <summary>The last hands, each shown as it was dealt to you. The others' cards stay hidden, to keep playing it again fair.</summary>
public partial class RecentWindow : Window
{
    private static readonly Point[] Spots = [new(250, 400), new(0, 142), new(110, 14), new(390, 14), new(500, 142)];
    private readonly string[] names;

    /// <summary>The hand to play again, if one was chosen.</summary>
    public SavedDeal? Chosen { get; private set; }

    public RecentWindow(RecentDeals recent, string[] names)
    {
        InitializeComponent();
        this.names = names;
        foreach (var d in recent.Deals.Reverse())
        {
            var (first, second) = Describe(d);
            var item = new ListBoxItem
            {
                Tag = d,
                Content = new StackPanel
                {
                    Children =
                    {
                        new TextBlock { Text = first, FontWeight = FontWeights.SemiBold },
                        new TextBlock { Text = second, Foreground = (Brush)FindResource("Muted"), FontSize = 13, TextWrapping = TextWrapping.Wrap },
                    },
                },
            };
            AutomationProperties.SetName(item, $"{first}. {second}");
            List.Items.Add(item);
        }
        PlayButton.IsEnabled = List.Items.Count > 0;
        if (List.Items.Count == 0) Place(new TextBlock { Text = "No hands to show yet. Each hand you finish is added here.", FontSize = 17, Width = 700, TextAlignment = TextAlignment.Center }, 0, 220);
        else List.SelectedIndex = 0;
        Loaded += (_, _) => (List.SelectedItem as ListBoxItem)?.Focus();
    }

    private (string, string) Describe(SavedDeal d)
    {
        var r = d.Result;
        var how = r.Picker is { } p
            ? $"{names[p]} {(r.Partner is { } q ? $"with {names[q]}" : "alone")} {(r.PickerWon ? "won" : "lost")} with {r.PickerPoints}"
            : "Leaster";
        return ($"{r.Played:g}   {names[0]} {r.Scores[0]:+0;−0;0}", $"{(r.Game == PartnerMethod.CalledAce ? "Called ace" : "Jack of diamonds")}: {how}");
    }

    private void List_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (List.SelectedItem is not ListBoxItem { Tag: SavedDeal d }) return;
        TableTop.Children.Clear();
        for (var s = 1; s < Hand.Players; s++)
        {
            var fan = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0) };
            for (var i = 0; i < 6; i++) fan.Children.Add(new CardView(null, scale: 0.45) { Margin = new Thickness(i == 0 ? 0 : -20, 0, 0, 0) });
            Place(Panel(d, s, fan), Spots[s].X, Spots[s].Y);
        }
        for (var i = 0; i < 2; i++) Place(new CardView(null, scale: 0.6), 297 + i * 56, 160);
        var mine = Card.Sort(d.CardsOf(0)).ToList();
        for (var i = 0; i < mine.Count; i++) Place(new CardView(mine[i]), 78 + i * 92, 272);
        Place(Panel(d, 0, null), Spots[0].X, Spots[0].Y);
    }

    private Border Panel(SavedDeal d, int seat, UIElement? cards)
    {
        var tags = new List<string>();
        if (seat == d.Dealer) tags.Add("Dealer");
        if (seat == (d.Dealer + 1) % Hand.Players) tags.Add("Leads");
        var picker = seat == d.Result.Picker;
        var partner = seat == d.Result.Partner;
        if (picker) tags.Add(d.Result.Partner is null ? "Picked, alone" : "Picked");
        if (partner) tags.Add("Partner");
        var stack = new StackPanel
        {
            Children =
            {
                new TextBlock { Text = names[seat], FontSize = 16, FontWeight = FontWeights.SemiBold, TextAlignment = TextAlignment.Center },
                new TextBlock { Text = string.Join("  ·  ", tags), FontSize = 13, MinHeight = 18, TextAlignment = TextAlignment.Center },
            },
        };
        if (cards is not null) stack.Children.Add(cards);
        return new Border
        {
            Child = stack, Width = 200, Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(2),
            BorderBrush = picker ? (Brush)FindResource("Brass") : partner ? (Brush)FindResource("PartnerLine") : Brushes.Transparent,
            Background = (Brush)FindResource(picker ? "PickerFill" : partner ? "PartnerFill" : "FeltDark"),
        };
    }

    private void Place(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        TableTop.Children.Add(e);
    }

    private void Play_Click(object sender, RoutedEventArgs e)
    {
        if (List.SelectedItem is not ListBoxItem { Tag: SavedDeal d }) return;
        Chosen = d;
        DialogResult = true;
    }

    private void List_DoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (ItemsControl.ContainerFromElement(List, (DependencyObject)e.OriginalSource) is ListBoxItem) Play_Click(sender, e);
    }

    private void Close_Executed(object sender, ExecutedRoutedEventArgs e) => Close();
}
