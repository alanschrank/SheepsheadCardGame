using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Sheepshead.Core;

namespace Sheepshead.App;

public partial class SettingsWindow : Window
{
    private static readonly int[] Paces = [1200, 700, 250];

    public AppSettings Settings { get; private set; }

    private readonly GameHistory history;
    private readonly RecentDeals recent;

    public SettingsWindow(AppSettings current, GameHistory history, RecentDeals recent)
    {
        InitializeComponent();
        this.history = history;
        this.recent = recent;
        ClearButton.IsEnabled = history.Records.Count + recent.Deals.Count > 0;
        FlashBox.Text = $"{current.FlashAfter}";
        KeepBox.Text = $"{current.KeepDeals}";
        Settings = current;
        // The lists are in the order of the enums.
        PartnerBox.SelectedIndex = (int)current.Rules.Partner;
        NoPickBox.SelectedIndex = (int)current.Rules.NoPick;
        CallUpBox.IsChecked = current.Rules.CallUp;
        AloneBox.IsChecked = current.Rules.AllowAlone;
        BumpBox.IsChecked = current.Rules.DoubleOnTheBump;
        CrackBox.SelectedIndex = (int)current.Rules.Crack;
        foreach (var pair in Blitz.Pairs)
        {
            var name = Blitz.Name(pair);
            BlitzGrid.Children.Add(new CheckBox { Content = char.ToUpperInvariant(name[0]) + name[1..], Tag = pair, IsChecked = current.Rules.Blitz.HasFlag(pair) });
        }
        SkillBox.SelectedIndex = (int)current.Skill;
        PaceBox.SelectedIndex = Array.IndexOf(Paces, Paces.MinBy(p => Math.Abs(p - current.Pace)));
        DeckBox.SelectedIndex = (int)current.Deck;
        BackBox.SelectedIndex = (int)current.Back;
        WaitBox.IsChecked = current.WaitAfterTrick;
        ForcedBox.IsChecked = current.PlayForcedCards;
        for (var i = 0; i < Hand.Players; i++)
        {
            var box = new TextBox { Text = current.Names[i] };
            AutomationProperties.SetName(box, $"Name {i + 1}");
            NameGrid.Children.Add(box);
        }
    }

    private void Partner_Changed(object sender, SelectionChangedEventArgs e) =>
        CallUpBox.IsEnabled = PartnerBox.SelectedIndex == (int)PartnerMethod.JackOfDiamonds;

    private void Deck_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (DeckBox.SelectedIndex < 0 || BackBox.SelectedIndex < 0) return; // still opening
        var look = new DeckLook((DeckStyle)DeckBox.SelectedIndex, (DeckBack)BackBox.SelectedIndex);
        Preview.Children.Clear();
        Card?[] samples = [new(Suit.Clubs, Rank.Queen), new(Suit.Diamonds, Rank.Jack), new(Suit.Hearts, Rank.Ace), new(Suit.Spades, Rank.Ten), new(Suit.Diamonds, Rank.Seven), null];
        foreach (var card in samples) Preview.Children.Add(new CardView(card, scale: 0.78, look: look) { Margin = new Thickness(0, 0, 8, 0) });
    }

    private void Clear_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, $"Delete the results of all {history.Records.Count} hands, and the {recent.Deals.Count} recent hands kept for playing again? This cannot be undone.", "Clear history",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        try
        {
            history.Clear();
            recent.Clear();
            ClearButton.IsEnabled = false;
        }
        catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"The history could not be cleared: {x.Message}", "Clear history");
        }
    }

    /// <summary>Reads a whole number, or explains what is allowed and returns false.</summary>
    private bool TryNumber(TextBox box, int max, string what, out int value)
    {
        if (int.TryParse(box.Text, out value) && value >= 0 && value <= max) return true;
        MessageBox.Show(this, $"{what} must be a whole number from 0 to {max}.", "Settings");
        box.Focus();
        box.SelectAll();
        return false;
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (!TryNumber(FlashBox, AppSettings.MaxFlashAfter, "The seconds before your name flashes", out var flash)) return;
        if (!TryNumber(KeepBox, AppSettings.MaxKeepDeals, "The number of hands to keep", out var keep)) return;
        Settings = Settings with
        {
            Rules = new RuleSet
            {
                Partner = (PartnerMethod)PartnerBox.SelectedIndex, NoPick = (NoPickRule)NoPickBox.SelectedIndex,
                CallUp = CallUpBox.IsChecked == true, AllowAlone = AloneBox.IsChecked == true, DoubleOnTheBump = BumpBox.IsChecked == true,
                Crack = (CrackRule)CrackBox.SelectedIndex,
                Blitz = BlitzGrid.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Aggregate(BlitzPairs.None, (all, b) => all | (BlitzPairs)b.Tag),
            },
            Skill = (Skill)SkillBox.SelectedIndex,
            Pace = Paces[PaceBox.SelectedIndex],
            Deck = (DeckStyle)DeckBox.SelectedIndex,
            Back = (DeckBack)BackBox.SelectedIndex,
            FlashAfter = flash,
            KeepDeals = keep,
            WaitAfterTrick = WaitBox.IsChecked == true,
            PlayForcedCards = ForcedBox.IsChecked == true,
            Names = [.. NameGrid.Children.OfType<TextBox>().Select((b, i) => string.IsNullOrWhiteSpace(b.Text) ? Settings.Names[i] : b.Text.Trim())],
        };
        DialogResult = true;
    }
}
