using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Sheepshead.Core;

namespace Sheepshead.App;

public partial class SettingsWindow : Window
{
    private static readonly int[] Paces = [1200, 700, 250];

    public AppSettings Settings { get; private set; }

    private readonly GameHistory history;
    private readonly RecentDeals recent;

    private readonly Configurations configurations = new(AppSettings.ConfigurationsPath);
    private bool filling;
    private string lastName = "";

    public SettingsWindow(AppSettings current, GameHistory history, RecentDeals recent)
    {
        InitializeComponent();
        this.history = history;
        this.recent = recent;
        Settings = current;
        ClearButton.IsEnabled = history.Records.Count + recent.Deals.Count > 0;
        foreach (var pair in Blitz.Pairs)
        {
            var name = Blitz.Name(pair);
            BlitzGrid.Children.Add(new CheckBox { Content = char.ToUpperInvariant(name[0]) + name[1..], Tag = pair });
        }
        for (var i = 0; i < Hand.Players; i++)
        {
            var box = new TextBox();
            AutomationProperties.SetName(box, $"Name {i + 1}");
            NameGrid.Children.Add(box);
            if (i == 0) continue;
            var level = new ComboBox { ItemsSource = Enum.GetValues<Skill>(), Margin = new Thickness(0, 6, 6, 0), Padding = new Thickness(5, 4, 5, 4) };
            AutomationProperties.SetName(level, $"Play level {i + 1}");
            LevelGrid.Children.Add(level);
        }
        KeepBox.Text = $"{current.KeepDeals}";
        Fill(current);
        Fields.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => ShowMatching()));
        Fields.AddHandler(Selector.SelectionChangedEvent, new SelectionChangedEventHandler((_, _) => ShowMatching()));
        Fields.AddHandler(TextBoxBase.TextChangedEvent, new TextChangedEventHandler((_, _) => ShowMatching()));
        ListConfigurations();
    }

    /// <summary>Shows settings in the window, except how many hands to keep.</summary>
    private void Fill(AppSettings s)
    {
        filling = true;
        FlashBox.Text = $"{s.FlashAfter}";
        // The lists are in the order of the enums.
        PartnerBox.SelectedIndex = (int)s.Rules.Partner;
        NoPickBox.SelectedIndex = (int)s.Rules.NoPick;
        PassedBox.SelectedIndex = (int)s.Rules.PassedHands;
        CallUpBox.IsChecked = s.Rules.CallUp;
        UnderBox.IsChecked = s.Rules.UnderFaceUp;
        AloneBox.IsChecked = s.Rules.AllowAlone;
        BumpBox.IsChecked = s.Rules.DoubleOnTheBump;
        WorthlessBox.IsChecked = s.Rules.RedealWorthless;
        CrackBox.SelectedIndex = (int)s.Rules.Crack;
        foreach (var box in BlitzGrid.Children.OfType<CheckBox>()) box.IsChecked = s.Rules.Blitz.HasFlag((BlitzPairs)box.Tag);
        PassBlitzBox.IsChecked = s.Rules.BlitzWhenPassing;
        foreach (var (box, level) in LevelBoxes.Zip(s.Levels)) box.SelectedItem = level;
        PaceBox.SelectedIndex = Array.IndexOf(Paces, Paces.MinBy(p => Math.Abs(p - s.Pace)));
        DeckBox.SelectedIndex = (int)s.Deck;
        BackBox.SelectedIndex = (int)s.Back;
        WaitBox.IsChecked = s.WaitAfterTrick;
        ForcedBox.IsChecked = s.PlayForcedCards;
        HighlightBox.IsChecked = s.HighlightPlayers;
        FlashTrickBox.IsChecked = s.FlashTricks;
        LookBox.IsChecked = s.LookAtBuried;
        for (var i = 0; i < Hand.Players; i++) ((TextBox)NameGrid.Children[i]).Text = s.Names[i];
        filling = false;
    }

    private IEnumerable<ComboBox> LevelBoxes => LevelGrid.Children.OfType<ComboBox>();
    private Skill[] Levels => [.. LevelBoxes.Select(b => (Skill)b.SelectedItem)];

    /// <summary>Gives every computer player the same level.</summary>
    private void Skill_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (filling || SkillBox.SelectedIndex < 0) return;
        filling = true;
        foreach (var box in LevelBoxes) box.SelectedItem = (Skill)SkillBox.SelectedIndex;
        filling = false;
    }

    // ---- Named configurations ----

    private void ListConfigurations()
    {
        filling = true;
        ConfigBox.ItemsSource = configurations.Items.ToList();
        ConfigBox.IsEnabled = configurations.Items.Count > 0;
        filling = false;
        ShowMatching();
    }

    /// <summary>Shows the name of the settings in the window, or that they have none.</summary>
    private void ShowMatching()
    {
        if (filling) return;
        filling = true;
        PassBlitzBox.IsEnabled = BlitzGrid.Children.OfType<CheckBox>().Any(b => b.IsChecked == true);
        SkillBox.SelectedIndex = Levels.Distinct().Count() == 1 ? (int)Levels[0] : -1;
        SkillHint.Visibility = SkillBox.SelectedIndex < 0 ? Visibility.Visible : Visibility.Collapsed;
        var match = int.TryParse(FlashBox.Text, out var flash) ? configurations.Matching(Read(flash)) : null;
        ConfigBox.SelectedItem = match;
        if (match is not null) lastName = match.Name;
        ConfigHint.Text = match is not null ? "" : configurations.Items.Count == 0 ? "None saved yet" : lastName == "" ? "Not saved" : $"Changed from {lastName}";
        DeleteConfigButton.IsEnabled = match is not null;
        filling = false;
    }

    private void Config_Changed(object sender, SelectionChangedEventArgs e)
    {
        if (filling || ConfigBox.SelectedItem is not Configuration chosen) return;
        Fill(chosen.Settings);
        ShowMatching();
    }

    private void SaveConfig_Click(object sender, RoutedEventArgs e)
    {
        if (!TryNumber(FlashBox, AppSettings.MaxFlashAfter, "The seconds before your name flashes", out var flash)) return;
        var dialog = new NameWindow(lastName) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        var name = dialog.Chosen;
        if (configurations.Find(name) is { } old && MessageBox.Show(this, $"Replace the configuration \u201c{old.Name}\u201d with the settings shown?", "Save configuration", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        ChangeConfigurations(() => configurations.Save(name, Read(flash)));
    }

    private void DeleteConfig_Click(object sender, RoutedEventArgs e)
    {
        if (ConfigBox.SelectedItem is not Configuration chosen) return;
        if (MessageBox.Show(this, $"Delete the configuration \u201c{chosen.Name}\u201d? The settings shown stay as they are.", "Delete configuration", MessageBoxButton.OKCancel, MessageBoxImage.Warning, MessageBoxResult.Cancel) != MessageBoxResult.OK) return;
        lastName = "";
        ChangeConfigurations(() => configurations.Delete(chosen.Name));
    }

    private void ChangeConfigurations(Action change)
    {
        try { change(); }
        catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"The configurations could not be saved: {x.Message}", "Configurations");
        }
        ListConfigurations();
    }

    private void Partner_Changed(object sender, SelectionChangedEventArgs e) =>
        CallUpBox.IsEnabled = !(UnderBox.IsEnabled = PartnerBox.SelectedIndex == (int)PartnerMethod.CalledAce);

    private void NoPick_Changed(object sender, SelectionChangedEventArgs e) => PassedBox.IsEnabled = NoPickBox.SelectedIndex == (int)NoPickRule.Doubler;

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
        Settings = Read(flash) with { KeepDeals = keep };
        DialogResult = true;
    }

    /// <summary>The settings as the window shows them.</summary>
    private AppSettings Read(int flash) => Settings with
    {
        Rules = new RuleSet
        {
            Partner = (PartnerMethod)PartnerBox.SelectedIndex, NoPick = (NoPickRule)NoPickBox.SelectedIndex, PassedHands = (PassedHandRule)PassedBox.SelectedIndex,
            CallUp = CallUpBox.IsChecked == true, UnderFaceUp = UnderBox.IsChecked == true, AllowAlone = AloneBox.IsChecked == true, DoubleOnTheBump = BumpBox.IsChecked == true,
            RedealWorthless = WorthlessBox.IsChecked == true, Crack = (CrackRule)CrackBox.SelectedIndex,
            Blitz = BlitzGrid.Children.OfType<CheckBox>().Where(b => b.IsChecked == true).Aggregate(BlitzPairs.None, (all, b) => all | (BlitzPairs)b.Tag),
            BlitzWhenPassing = PassBlitzBox.IsChecked == true,
        },
        Levels = Levels,
        Pace = Paces[PaceBox.SelectedIndex],
        Deck = (DeckStyle)DeckBox.SelectedIndex,
        Back = (DeckBack)BackBox.SelectedIndex,
        FlashAfter = flash,
        WaitAfterTrick = WaitBox.IsChecked == true,
        PlayForcedCards = ForcedBox.IsChecked == true,
        HighlightPlayers = HighlightBox.IsChecked == true,
        FlashTricks = FlashTrickBox.IsChecked == true,
        LookAtBuried = LookBox.IsChecked == true,
        Names = [.. NameGrid.Children.OfType<TextBox>().Select((b, i) => string.IsNullOrWhiteSpace(b.Text) ? Settings.Names[i] : b.Text.Trim())],
    };
}
