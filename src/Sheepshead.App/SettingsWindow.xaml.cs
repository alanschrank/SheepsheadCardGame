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

    public SettingsWindow(AppSettings current, GameHistory history)
    {
        InitializeComponent();
        this.history = history;
        ClearButton.IsEnabled = history.Records.Count > 0;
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
        if (MessageBox.Show(this, $"Delete the results of all {history.Records.Count} hands? This cannot be undone.", "Clear history",
            MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        try
        {
            history.Clear();
            ClearButton.IsEnabled = false;
        }
        catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"The history could not be cleared: {x.Message}", "Clear history");
        }
    }

    private void Save_Click(object sender, RoutedEventArgs e)
    {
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
            WaitAfterTrick = WaitBox.IsChecked == true,
            PlayForcedCards = ForcedBox.IsChecked == true,
            Names = [.. NameGrid.Children.OfType<TextBox>().Select((b, i) => string.IsNullOrWhiteSpace(b.Text) ? Settings.Names[i] : b.Text.Trim())],
        };
        DialogResult = true;
    }
}
