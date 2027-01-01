using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using Run = System.Windows.Documents.Run;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Sheepshead.Core;
using Table = Sheepshead.Core.Table;

namespace Sheepshead.App;

/// <summary>Seat 0 is the person at the computer; the others sit clockwise from their left.</summary>
public partial class MainWindow : Window
{
    private const int Me = 0;
    private AppSettings settings = AppSettings.Load();
    private Table table = new(new Random());
    private GameHistory history = OpenHistory();
    private RecentDeals recent;
    private Hand? hand;
    private CancellationTokenSource game = new();

    // While an old hand is played again, the real one waits here.
    private bool replaying;
    private readonly Skill?[] replayLevels = new Skill?[Hand.Players]; // levels chosen for the replay only
    private Hand? settled;    // the real hand after its last complete move
    private bool recorded;    // whether its result has been counted
    private Hand? parked;
    private List<UIElement> parkedLog = [];

    // What the person may do right now. Completing the source hands the choice to the game loop.
    private TaskCompletionSource<object>? choice;
    private string prompt = "";
    private List<Option> buttons = [];

    /// <summary>The buttons below the cards, in order. Each keeps its place, and is dimmed when it has no use.</summary>
    private enum Slot { PickUp, Pass, Bury, Again }

    /// <summary>An answer that can be given now, on the button it uses. Without one, it is in the pop-up above the cards.</summary>
    /// <param name="Note">What pressing it does, in smaller type below the text.</param>
    private sealed record Option(Slot? Slot, string Text, object Value, string Note = "");

    /// <summary>The pop-up answer that returns to the question before; also given with Esc.</summary>
    private const string Back = "back";
    private HashSet<Card> clickable = [];
    private readonly HashSet<Card> selected = [];
    private readonly HashSet<Card> hinted = [];

    public MainWindow()
    {
        InitializeComponent();
        recent = OpenRecent();
        lookEnds.Tick += (_, _) => Look(false);
        reminder.Tick += (_, _) => { reminder.Stop(); flashing = true; Flash(); };
        // On a small screen the usual smallest size may not fit.
        MinWidth = Math.Min(MinWidth, SystemParameters.WorkArea.Width);
        MinHeight = Math.Min(MinHeight, SystemParameters.WorkArea.Height);
        (Width, Height) = (MinWidth, MinHeight);
        SizeChanged += (_, _) => ScaleBars();
        peekEnds.Tick += (_, _) => Peek(false);
        ShowSidePanel();
        CardView.Look = settings.Look;
        Loaded += (_, _) => NewGame();
        Closing += (_, _) => game.Cancel();
        PreviewKeyDown += OnKey;
        SourceInitialized += (_, _) => DisplayWatch.Start(this, DisplayChanged);
    }

    private bool displayOff;

    /// <summary>Stops the flashing while the display is off, and draws everything afresh when it is back.</summary>
    private void DisplayChanged(bool on)
    {
        if (on != displayOff) return;
        displayOff = !on;
        Draw();
        if (on) InvalidateVisual();
    }

    /// <summary>The table scales by itself; this makes the bars around it keep pace.</summary>
    private void ScaleBars()
    {
        var scale = Math.Clamp(Math.Min(ActualWidth / 1280, ActualHeight / 820), 0.6, 4);
        TopBar.LayoutTransform = SideBar.LayoutTransform = SideTab.LayoutTransform = new ScaleTransform(scale, scale);
    }

    // ---- Side panel ----

    private bool peeking; // open for the moment although not pinned
    private readonly DispatcherTimer peekEnds = new() { Interval = TimeSpan.FromMilliseconds(600) };

    /// <summary>Shows the panel beside the table if pinned, over it while peeking, and otherwise only its tab.</summary>
    private void ShowSidePanel()
    {
        var pinned = settings.PinDetails;
        SideTab.Visibility = pinned ? Visibility.Collapsed : Visibility.Visible;
        SideBar.Visibility = pinned || peeking ? Visibility.Visible : Visibility.Collapsed;
        Grid.SetColumn(SideBar, pinned ? 1 : 0);
        Grid.SetColumnSpan(SideBar, pinned ? 1 : 2);
        SideBar.HorizontalAlignment = pinned ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
        SideBar.BorderBrush = Res("FeltLine");
        SideBar.BorderThickness = new Thickness(pinned ? 0 : 2, 0, 0, 0);
        PinButton.Content = pinned ? "\uE840" : "\uE718";
        PinButton.Foreground = Res(pinned ? "Brass" : "Cream");
        PinButton.ToolTip = pinned ? "Pinned open. Click to tuck this panel away (Ctrl+D)" : "Click to pin this panel open (Ctrl+D)";
        System.Windows.Automation.AutomationProperties.SetName(PinButton, pinned ? "Unpin the hand's details" : "Pin the hand's details");
        PinItem.Header = pinned ? "_Unpin hand details" : "_Pin hand details";
    }

    /// <summary>Opens the unpinned panel over the table, or tucks it away again.</summary>
    private void Peek(bool on)
    {
        peekEnds.Stop();
        if (peeking == on) return;
        peeking = on;
        ShowSidePanel();
        if (on) LogScroll.ScrollToEnd();
    }

    private void SideTab_Click(object sender, RoutedEventArgs e) => Peek(true);
    private void SideBar_MouseEnter(object sender, MouseEventArgs e) => peekEnds.Stop();
    private void SideBar_MouseLeave(object sender, MouseEventArgs e) { if (peeking) peekEnds.Start(); }

    private void Pin_Click(object sender, RoutedEventArgs e)
    {
        settings = settings with { PinDetails = !settings.PinDetails };
        peekEnds.Stop();
        peeking = false;
        ShowSidePanel();
        try { settings.Save(); }
        catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException) { } // it is only forgotten when the game closes
    }

    private static GameHistory OpenHistory()
    {
        try { return new GameHistory(AppSettings.HistoryPath); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show($"The history could not be read and is not updated in this session: {e.Message}", "Sheepshead");
            return new GameHistory(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"sheepshead-{Guid.NewGuid():N}.jsonl"));
        }
    }

    private RecentDeals OpenRecent()
    {
        try { return new RecentDeals(AppSettings.DealsPath, settings.KeepDeals); }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            return new RecentDeals(System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"sheepshead-{Guid.NewGuid():N}.json"), settings.KeepDeals);
        }
    }

    private string PlayerName(int seat) => settings.Names[seat];
    private Brush Res(string key) => (Brush)FindResource(key);

    // ---- Game loop ----

    private void NewGame()
    {
        table = new Table(new Random());
        LastHandButton.IsEnabled = false;
        parked = null;
        Run(null);
    }

    /// <summary>Plays hands until stopped. Starts with an old deal if given, and otherwise with the hand that was set aside for one.</summary>
    private async void Run(SavedDeal? replay)
    {
        game.Cancel();
        game = new CancellationTokenSource();
        var token = game.Token;
        try
        {
            SetReplaying(replay is not null);
            while (replaying)
            {
                await PlayHand(replay!.Deal(), false, token);
                var redeal = hand!.Result!.Redeal;
                if (!redeal) Say(Summary(hand), true);
                if ((bool)await Ask(redeal ? "Everyone passed." : "", [new(Slot.Bury, "Back to game", true, "leave the replay"), new(Slot.Again, "Play again", false, "same cards")], [], token)) SetReplaying(false);
            }
            if (parked is { } waiting)
            {
                parked = null;
                await PlayRealHand(waiting, true, token);
            }
            while (true)
            {
                recorded = false;
                var dealt = table.Deal(settings.Rules);
                while (dealt.MustRedeal)
                {
                    await ShowWorthless(dealt, token);
                    dealt = table.Deal(settings.Rules);
                }
                await PlayRealHand(dealt, false, token);
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>How well a computer player plays now.</summary>
    private Skill LevelOf(int seat) => replayLevels[seat] ?? settings.Levels[seat - 1];

    /// <summary>Lets the person choose how well a computer player plays for the rest of the replay.</summary>
    private void ShowLevels(int seat)
    {
        // Placed on the window, because the seat's panel is drawn anew after every move.
        var menu = new ContextMenu { PlacementTarget = this, Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint };
        menu.Items.Add(new MenuItem { Header = $"{PlayerName(seat).Replace("_", "__")} plays", IsEnabled = false });
        foreach (var level in Enum.GetValues<Skill>())
        {
            var item = new MenuItem { Header = $"{level}", IsChecked = level == LevelOf(seat) };
            item.Click += (_, _) =>
            {
                if (!replaying || level == LevelOf(seat)) return;
                replayLevels[seat] = level;
                Say($"{PlayerName(seat)} now plays at level {level}.");
                Draw();
            };
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void SetReplaying(bool on)
    {
        replaying = on;
        if (!on) Array.Clear(replayLevels);
        EndReplayButton.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task PlayRealHand(Hand start, bool resume, CancellationToken token)
    {
        settled = start;
        await PlayHand(start, resume, token);
        table.Record(hand!);
        recorded = true;
        if (hand!.Result!.Redeal)
        {
            var rules = hand.Rules;
            Say(rules.NoPick != NoPickRule.Doubler ? "Everyone passed: dealing again."
                : rules.PassedHands == PassedHandRule.OneHandEach && table.Doublers > 1 ? $"Everyone passed: the next {table.Doublers} hands count ×2."
                : $"Everyone passed: the next hand counts ×{table.NextStake(rules)}.", true);
            await Ask("Everyone passed.", [new(Slot.Bury, "Deal again", true)], [], token);
            return;
        }
        LastHandButton.IsEnabled = true;
        Say(Summary(hand), true);
        try
        {
            history.Add(HandRecord.From(hand, DateTime.Now));
            recent.Add(SavedDeal.From(hand, DateTime.Now));
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException) { Say($"The result could not be saved: {e.Message}", true); if (!settings.PinDetails) Peek(true); }
        await Ask("", [new(Slot.Bury, "Next hand", true)], [], token);
    }

    /// <summary>Shows for a moment who was dealt nothing, before the cards are dealt again.</summary>
    private async Task ShowWorthless(Hand dealt, CancellationToken token)
    {
        settled = null; // there is no hand to come back to if a replay starts now
        hand = dealt;
        Look(false);
        ClearChoice();
        Log.Children.Clear();
        var seat = dealt.WorthlessSeats.First();
        Say($"{PlayerName(dealt.Dealer)} dealt.");
        prompt = $"{PlayerName(seat)} {(seat == Me && PlayerName(seat) == "You" ? "were" : "was")} dealt no trump and no points: dealing again.";
        Say($"{prompt} The cards were {string.Join(" ", Card.Sort(dealt.Dealt[seat]))}.", true);
        Draw();
        await Task.Delay(Math.Max(3500, settings.Pace * 3), token);
    }

    /// <summary>Plays one hand to its end, without counting it.</summary>
    private async Task PlayHand(Hand start, bool resume, CancellationToken token)
    {
        hand = start;
        Look(false);
        StopReminder(); // a hand given up on the person's turn leaves it running
        ClearChoice();
        Log.Children.Clear();
        if (resume)
        {
            foreach (var line in parkedLog) Log.Children.Add(line);
            clearedTricks = hand.TrickWinners.Count;
            LogScroll.ScrollToEnd();
        }
        else
        {
            Say($"{PlayerName(hand.Dealer)} dealt.");
            if (hand.Multiplier > 1) Say($"This hand counts ×{hand.Multiplier}.", true);
        }
        Draw();

        while (hand.Phase != Phase.Done)
        {
            var before = hand;
            if (hand.Turn == Me)
            {
                StartReminder();
                try { await ActMyself(token); }
                finally { if (!token.IsCancellationRequested) StopReminder(); }
            }
            else
            {
                // No pause while others consider cracking: it would show who is asked, and so who the partner is.
                // For the same reason an expert's thinking stays within the pause: a quick answer would show that only one card was allowed.
                var level = LevelOf(hand.Turn);
                var expert = level == Skill.Expert;
                var length = expert ? Math.Max(settings.Pace, 250) : settings.Pace;
                var pause = hand.Phase == Phase.Cracking ? Task.CompletedTask : Task.Delay(length, token);
                var next = await Decide(hand, expert ? Expert(length * 0.8) : new Ai(level, Random.Shared));
                await pause;
                token.ThrowIfCancellationRequested(); // a new game may have replaced the hand
                hand = next;
            }
            token.ThrowIfCancellationRequested();
            Report(before, hand);
            if (!replaying) settled = hand;
            Draw();
            if (hand.TrickWinners.Count > before.TrickWinners.Count) await AfterTrick(token);
            // Time to read what is being played. When the person leads, the game waits for them anyway.
            if (hand.IsLeaster && !before.IsLeaster && hand.Turn != Me) await Task.Delay(Math.Max(2500, settings.Pace * 2), token);
        }
    }

    // ---- Reminder that it is your turn ----

    private readonly DispatcherTimer reminder = new();
    private bool flashing;
    private TextBlock? myName;

    private void StartReminder()
    {
        StopReminder();
        if (settings.FlashAfter == 0) return;
        reminder.Interval = TimeSpan.FromSeconds(settings.FlashAfter);
        reminder.Start();
    }

    private void StopReminder()
    {
        reminder.Stop();
        flashing = false;
    }

    private void Flash()
    {
        if (!flashing || myName is null) return;
        myName.Background = Res("Brass");
        myName.Foreground = Res("Ink");
        if (displayOff || !SystemParameters.ClientAreaAnimation) return; // nobody can see it, or Windows is set to show no animations: stay lit instead
        myName.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0.15, TimeSpan.FromMilliseconds(450)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
    }

    // ---- Flash of the player who took the trick ----

    private Hand? trickShown;
    private DateTime trickShownAt;

    /// <summary>A light over a player's panel that flashes twice. Drawn again meanwhile, it goes on where it was.</summary>
    private Border TrickFlash(Hand h)
    {
        if (trickShown != h) (trickShown, trickShownAt) = (h, DateTime.UtcNow);
        var light = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), BorderBrush = Brushes.White, BorderThickness = new Thickness(3), CornerRadius = new CornerRadius(8),
            Margin = new Thickness(-10, -8, -10, -8), IsHitTestVisible = false, Opacity = 0,
        };
        if (displayOff) return light;
        if (!SystemParameters.ClientAreaAnimation) light.Opacity = 0.4; // Windows is set to show no animations: stay lit instead
        else light.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170)) { AutoReverse = true, RepeatBehavior = new RepeatBehavior(2), BeginTime = trickShownAt - DateTime.UtcNow });
        return light;
    }

    /// <summary>Lets a computer player act on a copy, off the UI thread, and returns the copy.</summary>
    private static Task<Hand> Decide(Hand hand, Ai ai)
    {
        var copy = hand.Clone();
        return Task.Run(() => { ai.Act(copy); return copy; });
    }

    /// <summary>An expert player that decides within a time. It leaves half of the processor for everything else.</summary>
    private static Ai Expert(double milliseconds) => new(Skill.Expert, Random.Shared)
    {
        Search = new SearchOptions { Think = TimeSpan.FromMilliseconds(milliseconds), Deals = 4000, Threads = Math.Max(1, Environment.ProcessorCount / 2) },
    };

    private async Task AfterTrick(CancellationToken token)
    {
        if (settings.WaitAfterTrick && hand!.Phase != Phase.Done)
            await Ask($"{PlayerName(hand.TrickWinners[^1])} took {hand.Tricks[^1].Plays.Where(p => !hand.Hides(p)).Sum(p => p.Card.Points)} points.", [new(Slot.Bury, "Continue", true, "to the next trick")], [], token);
        else await Task.Delay(settings.Pace + 700, token);
        clearedTricks = hand!.TrickWinners.Count;
        Draw();
    }

    private async Task ActMyself(CancellationToken token)
    {
        var next = hand!.Clone();
        switch (next.Phase)
        {
            case Phase.Picking:
                var mayBlitz = next.AvailableBlitzes() != BlitzPairs.None;
                var take = new Option(Slot.PickUp, "Pick up", true, mayBlitz ? "you can also blitz" : "take the blind");
                var (pick, shown) = await AskWithBlitz(next.MustPick ? "Everyone passed, so the dealer must pick." : "Do you want to pick up the blind?",
                    next.MustPick ? [take] : [take, new(Slot.Pass, "Don't pick", false, next.CanBlitzWhenPassing ? "you can still blitz" : "pass")], next, token);
                if (pick) next.Pick(shown);
                else next.Pass(shown);
                break;
            case Phase.Cracking:
                var word = CrackWord(next.Cracks.Count);
                var question = next.Cracks.Count == 0 ? $"{PlayerName(next.Picker!.Value)} picked. " : $"{PlayerName(next.Cracks[^1])} {CrackWord(next.Cracks.Count - 1)}ed. ";
                // Declining comes first, so that pressing Enter never doubles by accident.
                Option[] answers = next.CanCrack
                    ? [new(Slot.Pass, $"Don't {word}", false, next.AvailableBlitzes() != 0 ? "you can still blitz" : $"leave it at ×{next.Multiplier}"), new(Slot.PickUp, Capital(word), true, $"hand counts ×{next.Multiplier * 2}")]
                    : [new(Slot.Pass, "Don't blitz", BlitzPairs.None, $"leave it at ×{next.Multiplier}"), new(Slot.PickUp, "Blitz", false, "choose what to show")];
                var (crack, pairs) = await AskWithBlitz(question + (next.CanCrack ? $"Do you want to {word}?" : "Do you want to blitz?"), answers, next, token);
                next.Respond(crack, pairs);
                break;
            case Phase.Burying:
                while (true)
                {
                    var answer = await Ask("Choose two cards to bury. Their points count for you. The blind is outlined in blue.", [new(Slot.Bury, "Bury", "bury", selected.Count switch { 0 => "choose 2 cards", 1 => "choose 1 more", _ => "set these 2 aside" })], next.Hands[Me], token, () => selected.Count == 2);
                    if (answer is Card c) { if (!selected.Remove(c) && selected.Count < 2) selected.Add(c); hinted.Clear(); continue; }
                    if (selected.Count == 2) break;
                }
                var bury = selected.ToArray();
                selected.Clear();
                next.Bury(bury[0], bury[1]);
                if (!await CallPartner(next, token)) return; // back to burying
                break;
            case Phase.Playing:
                var legal = next.LegalPlays();
                if (legal.Count == 1 && settings.PlayForcedCards) await Task.Delay(settings.Pace, token);
                var card = legal.Count == 1 && settings.PlayForcedCards ? legal[0]
                    : (Card)await Ask(next.CurrentTrick is null ? "Your lead." : "Your turn.", [], legal, token);
                next.PlayCard(card);
                break;
        }
        hand = next;
    }

    private static string CrackWord(int level) => level switch { 0 => "crack", 1 => "recrack", _ => "re-recrack" };
    private static string Capital(string s) => char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>How many times the hand's worth is multiplied by showing these pairs.</summary>
    private static int Doubled(BlitzPairs pairs) => 1 << Blitz.Pairs.Count(p => pairs.HasFlag(p));

    /// <summary>
    /// Asks a yes or no question. If the answer may come with a blitz, a pop-up then offers every choice of pairs.
    /// An answer that is a set of pairs already is final.
    /// </summary>
    private async Task<(bool Yes, BlitzPairs Blitz)> AskWithBlitz(string text, Option[] options, Hand next, CancellationToken token)
    {
        var possible = next.AvailableBlitzes();
        while (true)
        {
            var answer = await Ask(text, options, [], token);
            if (answer is BlitzPairs settled) return (false, settled);
            var yes = (bool)answer;
            if (possible == BlitzPairs.None || next.Phase == Phase.Picking && !yes && !next.CanBlitzWhenPassing) return (yes, BlitzPairs.None);

            var chosen = options.First(o => Equals(o.Value, answer)).Text;
            var only = chosen == "Blitz"; // where cracking is off
            var counts = next.Multiplier * (yes && next.Phase == Phase.Cracking ? 2 : 1);
            var sets = Enumerable.Range(0, 16).Select(i => (BlitzPairs)i).Where(set => (set & ~possible) == 0 && (set != 0 || !only)).OrderBy(Doubled);
            var menu = sets.Select(set => new Option(null, set == 0 ? "No blitz" : BlitzText(set), set, $"hand counts ×{counts * Doubled(set)}"));
            var pairs = await Ask(only ? "What do you want to show?" : $"{chosen}. Do you {(yes ? "also" : "still")} want to blitz?", [.. menu, new(null, "Back", Back, "change your answer")], [], token);
            if (pairs is BlitzPairs shown) return (yes, shown);
        }
    }

    private static string BlitzText(BlitzPairs pairs) => "Blitz " + string.Join(" ", Blitz.Pairs.Where(p => pairs.HasFlag(p)).SelectMany(Blitz.Cards));

    private async Task<bool> CallPartner(Hand next, CancellationToken token)
    {
        var before = hand;
        hand = next; // show the hand as it is after burying
        var options = next.CallOptions();
        var calledAce = next.Rules.Partner == PartnerMethod.CalledAce;
        var needsUnder = options.Any(o => o.Under is not null);
        while (true)
        {
            var choices = options.Where(o => !o.Alone).Select(o => o.PartnerCard!.Value).Distinct()
                .Select(c => calledAce ? new Option(null, $"Call {c}", c, needsUnder ? "then choose a card" : "holder is partner")
                    : next.Hands[Me].Concat(next.Buried).Contains(c) ? new Option(null, "Say nothing", c, "secretly alone") : new Option(null, $"Partner {c}", c, "holder is partner")).ToList();
            var secretlyAlone = choices.Any(o => o.Text == "Say nothing");
            if (options.Any(o => o.Alone)) choices.Add(new(null, "Go alone", "alone", "no partner"));
            choices.Add(new(null, "Back", Back, "change the bury"));
            var answer = await Ask(needsUnder ? "You have no card of a suit you can call. Call an ace, then choose a card to stand in for it." : secretlyAlone ? "You hold the J♦, so you have no partner. The others don't know that unless you say so." : "Who is your partner?", choices, [], token);
            if (answer is Back) { hand = before; Draw(); return false; }
            if (answer is "alone") { next.Call(options.First(o => o.Alone)); return true; }
            var partner = (Card)answer;
            Card? under = null;
            if (needsUnder)
            {
                var pick = await Ask($"Choose the card to play {(next.Rules.UnderFaceUp ? "" : "face down ")}when {partner.Suit.ToString().ToLowerInvariant()} are led. It cannot win.", [new(null, "Back", Back, "change the call")], next.Hands[Me], token);
                if (pick is not Card u) continue;
                under = u;
            }
            next.Call(new CallOption(partner, under));
            return true;
        }
    }

    private bool ButtonsEnabled => buttonGate?.Invoke() ?? true;
    private Func<bool>? buttonGate;

    private async Task<object> Ask(string text, IEnumerable<Option> options, IEnumerable<Card> cards, CancellationToken token, Func<bool>? gate = null)
    {
        prompt = text;
        buttons = [.. options];
        clickable = [.. cards];
        buttonGate = gate;
        choice = new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        Draw();
        try
        {
            var answer = await choice.Task.WaitAsync(token);
            token.ThrowIfCancellationRequested();
            return answer;
        }
        finally { if (!token.IsCancellationRequested) ClearChoice(selected.Count > 0 || gate is not null); }
    }

    private void ClearChoice(bool keepSelection = false)
    {
        if (choice is null) StopReminder(); // starting afresh, not between two questions of one turn
        choice = null;
        prompt = "";
        buttons = [];
        clickable = [];
        buttonGate = null;
        if (keepSelection) return;
        hinted.Clear();
        selected.Clear();
    }

    // ---- Message list ----

    private void Report(Hand old, Hand now)
    {
        var who = PlayerName(old.Turn);
        if (old.Phase == Phase.Picking)
        {
            var shown = now.Blitzes[old.Turn];
            Say(who + (now.Picker is null ? ": pass" : ": pick") + (shown == 0 ? "" : $", blitz {Blitz.Name(shown)}") + Counts(old, now), now.Picker is not null || shown != 0);
            if (now.IsLeaster) Say("Leaster: fewest points wins, but you must take a trick.", true);
        }
        if (old.Phase == Phase.Cracking)
        {
            var acts = new List<string>();
            if (now.Cracks.Count > old.Cracks.Count) acts.Add(CrackWord(old.Cracks.Count));
            if (now.Blitzes[old.Turn] != old.Blitzes[old.Turn]) acts.Add("blitz " + Blitz.Name(now.Blitzes[old.Turn] & ~old.Blitzes[old.Turn]));
            if (acts.Count > 0) Say($"{who}: {string.Join(", ", acts)}{Counts(old, now)}", true);
        }
        if (now.Phase is Phase.Cracking or Phase.Playing && old.Phase == Phase.Burying)
        {
            if (now.DeclaredAlone) Say($"{who}: alone", true);
            else if (now.CalledSuit is not null) Say($"{who}: call {now.PartnerCard}" + (now.Under is null ? "" : ", with a face-down card"), true);
            else Say($"Partner: {now.PartnerCard}", true);
            if (now.PartnerSeat == Me && !now.PartnerRevealed) Say("You are the partner. Keep it quiet.", true);
        }
        if (now.PartnerRevealed && !old.PartnerRevealed && now.PartnerSeat is { } p) Say($"Partner found: {PlayerName(p)}", true);
        if (now.PartnerRevealed && !old.PartnerRevealed && now.PartnerSeat is null) Say($"{who} held the {now.PartnerCard}: no partner.", true);
        if (now.TrickWinners.Count > old.TrickWinners.Count) Say($"Trick {now.TrickWinners.Count}: {PlayerName(now.TrickWinners[^1])}");
    }

    private static string Counts(Hand old, Hand now) => now.Multiplier > old.Multiplier ? $" (hand counts ×{now.Multiplier})" : "";

    private string Summary(Hand h)
    {
        var r = h.Result!;
        if (h.IsLeaster) return $"Leaster won by {string.Join(" and ", r.Winners.Select(PlayerName))}.";
        var side = PlayerName(h.Picker!.Value) + (h.PartnerSeat is { } p ? $" and {PlayerName(p)}" : ", alone,");
        var won = r.Winners.Contains(h.Picker.Value);
        var amounts = $"{Math.Abs(r.Scores[h.Picker.Value])}" + (h.PartnerSeat is { } q ? $" and {Math.Abs(r.Scores[q])}" : "");
        return $"The picker {(won ? "won" : "lost")}: {side} took {r.PickerPoints} of 120 points, {(won ? "winning" : "losing")} {amounts} points.{Achievement(h)}";
    }

    private static string Achievement(Hand h)
    {
        var record = HandRecord.From(h, default);
        var by = record.PickerWon ? "the picker's side" : "the opponents";
        return record.Feat switch { Feat.NoTricker => $" No tricker by {by}!", Feat.NoSchneider => $" No schneider by {by}.", _ => "" };
    }

    private void Say(string text, bool strong = false)
    {
        Log.Children.Add(new TextBlock(new Run(text)) { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 5), FontSize = 13, Foreground = Res(strong ? "Cream" : "Muted") });
        LogScroll.ScrollToEnd();
    }

    // ---- Drawing ----

    private int clearedTricks;
    private static readonly Point[] SeatSpots = [new(0, 0), new(0, 228), new(150, 6), new(630, 6), new(780, 228)];
    private static readonly Point[] UnderSpots = [default, new(232, 184), new(452, 30), new(490, 30), new(710, 184)];
    private static readonly Point[] BuriedSpots = [default, new(222, 262), new(372, 30), new(550, 30), new(700, 262)];
    private static readonly Point[] TrickSpots = [new(458, 296), new(306, 252), new(396, 126), new(520, 126), new(610, 252)];

    private void Draw()
    {
        if (hand is not { } h) return;
        if (h.TrickWinners.Count == 0) clearedTricks = 0;
        TableTop.Children.Clear();
        HandTitle.Text = replaying ? "Replay, does not count" : $"Hand {table.HandNumber - (table.LastFinished == h ? 1 : 0)}";
        SideTabText.Text = (replaying ? "Replay" : HandTitle.Text) + (h.Multiplier > 1 ? $"   ×{h.Multiplier}" : "");
        ShowFacts(h);
        PlayArea.Background = Res(h.IsLeaster ? "LeasterFelt" : "Felt");
        if (h.IsLeaster) DrawLeaster(h.Tricks.Count == 0);
        HintButton.IsEnabled = choice is not null && h.Phase is Phase.Picking or Phase.Burying or Phase.Cracking or Phase.Playing;

        for (var s = 1; s < Hand.Players; s++) Place(SeatPanel(h, s), SeatSpots[s].X, SeatSpots[s].Y);
        var showResult = h.Phase == Phase.Done && choice is not null;
        if (showResult && !h.Result!.Redeal) DrawResult(h);
        else if (h.Tricks.Count > clearedTricks) DrawTrick(h, h.Tricks[^1], h.TrickWinners.Count == h.Tricks.Count);
        else if (h.Phase == Phase.Picking)
            for (var i = 0; i < 2; i++) Place(new CardView(null), 412 + i * 92, 190);

        // Own name, question, own cards and buttons, down to the bottom edge.
        var mine = SeatPanel(h, Me);
        mine.Measure(new Size(1000, 740));
        Place(new Grid { Width = 1000, Children = { mine } }, 0, 422);
        Place(new TextBlock { Text = prompt, FontSize = 17, Width = 1000, TextAlignment = TextAlignment.Center }, 0, 490);
        DrawButtons();

        DrawUnder(h, 510 + mine.DesiredSize.Width / 2);
        if (!showResult) DrawBuried(h, 490 - mine.DesiredSize.Width / 2);
        var cards = HandRow(h);
        var left = 500 - (cards.Count * 92 - 8) / 2.0;
        for (var i = 0; i < cards.Count; i++)
        {
            var c = cards[i];
            var can = clickable.Contains(c);
            var view = new CardView(c, can, choice is not null && clickable.Count > 0 && !can, hinted.Contains(c) || selected.Contains(c), outlined: h.Phase == Phase.Burying && h.Picker == Me && h.Blind.Contains(c));
            if (can) view.Click += (_, _) => choice?.TrySetResult(c);
            Place(view, left + i * 92, selected.Contains(c) ? 520 : 534);
        }
    }

    /// <summary>The picker's face-down card, while it waits on the table to stand in for the called suit.</summary>
    private static Card? WaitingUnder(Hand h) => h.Picker is { } p && h.Under is { } u && h.Hands[p].Contains(u) ? u : null;

    /// <summary>The person's own cards, without one that lies face down on the table.</summary>
    private static List<Card> HandRow(Hand h)
    {
        var under = h.Picker == Me ? WaitingUnder(h) : null;
        return [.. Card.Sort(h.Hands[Me]).Where(c => c != under)];
    }

    // ---- The two cards the picker put aside ----

    private readonly DispatcherTimer lookEnds = new() { Interval = TimeSpan.FromSeconds(4) };
    private bool looking;

    /// <summary>Turns the person's own buried cards up for a few seconds, or down again.</summary>
    private void Look(bool on)
    {
        lookEnds.Stop();
        if (on) lookEnds.Start();
        if (looking == on) return;
        looking = on;
        Draw();
    }

    /// <summary>Lays the buried cards face down beside the picker. They are named at the end of the hand.</summary>
    private void DrawBuried(Hand h, double leftOfMe)
    {
        if (h.Picker is not { } seat || h.Buried.Count == 0) return;
        var may = seat == Me && settings.LookAtBuried;
        var up = may && looking;
        var pile = new Canvas { Width = up ? 104 : 70, Height = 72, Background = Brushes.Transparent }; // transparent, so that all of it can be clicked
        for (var i = 0; i < h.Buried.Count; i++)
        {
            var view = new CardView(up ? h.Buried[i] : null, scale: 0.6) { IsHitTestVisible = false };
            Canvas.SetLeft(view, i * (up ? 54 : 20));
            pile.Children.Add(view);
        }
        if (may)
        {
            if (!up) pile.ToolTip = "The cards you buried. Right-click to look at them.";
            pile.MouseRightButtonUp += (_, e) => { e.Handled = true; Look(!looking); };
        }
        var spot = seat == Me ? new Point(leftOfMe - pile.Width, 414) : BuriedSpots[seat];
        Place(pile, spot.X, spot.Y);
    }

    /// <summary>Lays the face-down card beside the picker. Only the person's own is named, and can be played from there.</summary>
    private void DrawUnder(Hand h, double besideMe)
    {
        if (WaitingUnder(h) is not { } under) return;
        var seat = h.Picker!.Value;
        var spot = seat == Me ? new Point(besideMe, 414) : UnderSpots[seat];
        var can = seat == Me && clickable.Contains(under);
        var view = new CardView(null, can, marked: seat == Me && hinted.Contains(under), scale: 0.6);
        if (can) view.Click += (_, _) => choice?.TrySetResult(under);
        Place(view, spot.X, spot.Y);
        if (seat != Me) return;
        System.Windows.Automation.AutomationProperties.SetName(view, $"Your face-down card, {under.Name}");
        Place(new TextBlock { Text = $"Your face-down\ncard: {under}", FontSize = 13, Foreground = Res("Brass") }, spot.X + 58, spot.Y + 18);
    }

    private const double ButtonHeight = 37, ButtonGap = 8;

    /// <summary>
    /// The buttons a hand needs, below the cards, and a pop-up above them for the answers without a fixed place.
    /// The first button also cracks and blitzes. The third also goes on to the next hand: on the first, a double click would pick up the next blind.
    /// </summary>
    private void DrawButtons()
    {
        var labels = new SortedDictionary<Slot, string> { [Slot.PickUp] = "Pick up", [Slot.Pass] = "Pass", [Slot.Bury] = "Bury" };
        if (replaying) labels[Slot.Again] = "Play again";
        foreach (var o in buttons) if (o.Slot is { } used) labels[used] = o.Text;
        Place(ButtonRow([.. labels.Select(l => (l.Value, buttons.Find(o => o.Slot == l.Key)))]), 0, 660);

        var menu = buttons.Where(o => o.Slot is null).ToList();
        if (menu.Count == 0) return;
        // Rows of up to five, ending just above the person's name.
        var rows = new StackPanel();
        foreach (var part in menu.Chunk(5)) rows.Children.Add(ButtonRow([.. part.Select(o => (o.Text, (Option?)o))], double.NaN));
        var popup = new Border { Child = rows, Background = Res("FeltDark"), BorderBrush = Res("Brass"), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(8), Padding = new Thickness(6), HorizontalAlignment = HorizontalAlignment.Center };
        popup.Measure(new Size(1000, 740));
        Place(new Grid { Width = 1000, Children = { popup } }, 0, 416 - popup.DesiredSize.Height);
    }

    private Grid ButtonRow(IReadOnlyList<(string Text, Option? Option)> items, double width = 1000)
    {
        // Buttons that show cards are taller, and so are the others beside them.
        var height = items.Any(i => CardInText().IsMatch(i.Text)) ? 54 : ButtonHeight;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (text, option) in items)
        {
            var usual = option is not null && option == buttons[0] && option.Value is not Back;
            var b = new Button
            {
                Content = Caption(text, option?.Note ?? ""), MinWidth = 136, Height = height, FontSize = 14, Padding = new Thickness(0), Margin = new Thickness(ButtonGap / 2, 2, ButtonGap / 2, 2),
                IsDefault = usual, IsCancel = option?.Value is Back, IsEnabled = option is not null && ButtonsEnabled, Style = (Style)FindResource(usual ? "PrimaryButton" : "ActionButton"),
            };
            System.Windows.Automation.AutomationProperties.SetName(b, text + (option is { Note: not "" } ? $", {option.Note}" : ""));
            if (option is not null) b.Click += (_, _) => choice?.TrySetResult(option.Value);
            row.Children.Add(b);
        }
        return new Grid { Width = width, Children = { row } };
    }

    /// <summary>A button's text above what pressing it does, made smaller only if it would not fit.</summary>
    private static Viewbox Caption(string text, string note)
    {
        var top = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var part in CardInText().Split(text))
        {
            if (part.Trim() == "") continue;
            if (CardInText().IsMatch(part)) top.Children.Add(SmallCard(Card.Deck.First(c => c.ToString() == part)));
            else top.Children.Add(new TextBlock { Text = part.Trim(), VerticalAlignment = VerticalAlignment.Center, LineHeight = 17, LineStackingStrategy = LineStackingStrategy.BlockLineHeight });
        }
        var lines = new StackPanel { Children = { top } };
        if (note != "") lines.Children.Add(new TextBlock { Text = note, FontSize = 11.5, FontWeight = FontWeights.Normal, TextAlignment = TextAlignment.Center, LineHeight = 14, LineStackingStrategy = LineStackingStrategy.BlockLineHeight });
        return new Viewbox { Child = lines, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(3, 0, 3, 0) };
    }

    [System.Text.RegularExpressions.GeneratedRegex("((?:10|[7-9JQKA])[♣♠♥♦])")]
    private static partial System.Text.RegularExpressions.Regex CardInText();

    /// <summary>A card's rank and suit, large and in its color, as on a small card.</summary>
    private static Border SmallCard(Card c)
    {
        var (paper, ink) = CardView.Colors(c);
        return new Border
        {
            Background = paper, CornerRadius = new CornerRadius(3), Padding = new Thickness(5, 0, 5, 0), Margin = new Thickness(6, 0, 0, 0),
            Child = new TextBlock
            {
                Foreground = ink, FontSize = 20, FontWeight = FontWeights.Bold, LineHeight = 24, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                Inlines = { new Run(c.RankText), new Run(c.SuitText) { FontFamily = new FontFamily("Segoe UI Symbol"), FontSize = 23 } },
            },
        };
    }

    /// <summary>Whether this seat may be shown as the partner: once it is known, or to the partner themselves.</summary>
    private static bool ShowsPartner(Hand h, int seat) => seat == h.PartnerSeat && (h.PartnerRevealed || seat == Me || h.Phase == Phase.Done);

    /// <summary>Lists what everyone knows about the hand, above its log. Every line is always there, so that the log stays in place.</summary>
    private void ShowFacts(Hand h)
    {
        Facts.Children.Clear();
        Facts.RowDefinitions.Clear();
        Fact("Partner by", (h.Rules.Partner == PartnerMethod.CalledAce ? "called ace" : "jack of diamonds") + (replaying || settings.Rules == h.Rules ? "" : " (new rules from the next hand)"));
        Fact("Counts", $"×{h.Multiplier}");
        Fact("Picker", h.Picker is { } picker ? PlayerName(picker) : h.IsLeaster ? "nobody, a leaster" : "–");
        Fact("Partner", h.DeclaredAlone ? "none, one against four"
            : h.PartnerSeat is { } p && ShowsPartner(h, p) ? PlayerName(p)
            : h.Picker is not null && h.PartnerCard is { } c ? $"has the {c}" : "–");
    }

    private void Fact(string label, string value)
    {
        var row = Facts.RowDefinitions.Count;
        Facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foreach (var (text, color, column) in new[] { (label, "Muted", 0), (value, "Cream", 1) })
        {
            var block = new TextBlock { Text = text, FontSize = 13, Foreground = Res(color), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 3) };
            Grid.SetRow(block, row);
            Grid.SetColumn(block, column);
            Facts.Children.Add(block);
        }
    }

    private Border Badge(string text, string fill) => new()
    {
        Background = Res(fill), CornerRadius = new CornerRadius(4), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
        Child = new TextBlock { Text = text, FontSize = 12.5, FontWeight = FontWeights.Bold, Foreground = Res("Ink") },
    };

    /// <summary>The picker's badge, with the partner's card shown large in its suit color, as on a small card.</summary>
    private Border PickerBadge(Hand h)
    {
        if (h.DeclaredAlone || h.PartnerCard is not { } c) return Badge(h.DeclaredAlone ? "PICKER, ALONE" : "PICKER", "Brass");
        var badge = Badge("PICKER", "Brass");
        var label = (TextBlock)badge.Child;
        label.VerticalAlignment = VerticalAlignment.Center;
        badge.Child = null;
        badge.Padding = new Thickness(7, 2, 2, 2);
        badge.Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { label, SmallCard(c) } };
        return badge;
    }

    private void Place(UIElement e, double x, double y)
    {
        Canvas.SetLeft(e, x);
        Canvas.SetTop(e, y);
        TableTop.Children.Add(e);
    }

    private FrameworkElement SeatPanel(Hand h, int seat)
    {
        var tags = new List<string>();
        if (seat != Me) tags.Add($"{LevelOf(seat)}");
        // Who dealt matters until the first card: it decides who speaks and leads.
        var dealt = seat == h.Dealer && h.Tricks.Count == 0 && h.Phase != Phase.Done;
        if (seat == h.Dealer && !dealt) tags.Add("Dealer");
        var isPicker = seat == h.Picker;
        var isPartner = ShowsPartner(h, seat);
        var cracked = h.Cracks.Count > 0 && h.Cracks[0] == seat; // always an opponent, so never the picker or partner
        for (var i = 1; i < h.Cracks.Count; i++) if (h.Cracks[i] == seat) tags.Add(CrackWord(i));
        if (h.Blitzes[seat] != 0) tags.Add("blitz " + Blitz.Name(h.Blitzes[seat]));
        var tricks = h.TrickWinners.Count(w => w == seat);
        if (tricks > 0) tags.Add(tricks == 1 ? "1 trick" : $"{tricks} tricks");

        var score = table.Scores[seat];
        var head = new TextBlock { FontSize = 16, HorizontalAlignment = HorizontalAlignment.Center };
        if (seat == Me)
        {
            // A separate block, so that it can flash.
            myName = new TextBlock { Text = PlayerName(seat), FontWeight = FontWeights.SemiBold, Padding = new Thickness(6, 0, 6, 0) };
            head.Inlines.Add(new System.Windows.Documents.InlineUIContainer(myName) { BaselineAlignment = BaselineAlignment.Bottom });
            Flash();
        }
        else head.Inlines.Add(new Run(PlayerName(seat)) { FontWeight = FontWeights.SemiBold });
        head.Inlines.Add(new Run($"   {score:+0;−0;0}") { Foreground = Res(score < 0 ? "Muted" : "Brass") });
        var line = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MinHeight = 19 };
        if (isPicker) line.Children.Add(PickerBadge(h));
        if (isPartner) line.Children.Add(Badge("PARTNER", "PartnerLine"));
        if (cracked) line.Children.Add(Badge("CRACKED", "CrackLine"));
        if (dealt) line.Children.Add(Badge("DEALER", "DealerLine"));
        var notes = new TextBlock { Text = string.Join("  ·  ", tags), FontSize = 13, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Foreground = Res(isPicker || isPartner || cracked || dealt ? "Cream" : "Muted") };
        var panel = new StackPanel { Children = { head, line } };
        if (line.Children.Count < 2) line.Children.Add(notes);
        else if (tags.Count > 0) panel.Children.Add(notes); // no room left beside two badges
        if (seat != Me)
        {
            var fan = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 0), Height = 54 };
            var held = h.Hands[seat].Count - (seat == h.Picker && WaitingUnder(h) is not null ? 1 : 0);
            for (var i = 0; i < held; i++)
                fan.Children.Add(new CardView(null, scale: 0.45) { Margin = new Thickness(i == 0 ? 0 : -20, 0, 0, 0) });
            panel.Children.Add(fan);
        }
        var content = new Grid { Children = { panel } };
        var showsTrick = settings.FlashTricks && h.TrickWinners.Count > clearedTricks && (h.Phase != Phase.Done || choice is null);
        if (showsTrick && h.TrickWinners[^1] == seat) content.Children.Add(TrickFlash(h));
        // Whose turn it is to crack stays hidden, because the partner is skipped.
        var active = h.Phase != Phase.Done && (h.Phase != Phase.Cracking || seat == Me && choice is not null) && h.Turn == seat && h.TrickWinners.Count <= clearedTricks;
        // The colors that set a role apart, if any.
        var (edge, fill) = !settings.HighlightPlayers ? (null, "FeltDark") : isPicker ? ("Brass", "PickerFill") : isPartner ? ("PartnerLine", "PartnerFill") : cracked ? ("CrackLine", "CrackFill") : dealt ? ("DealerLine", "DealerFill") : (null, "FeltDark");
        if (h.IsLeaster && fill == "FeltDark") fill = "LeasterDark";
        var seatPanel = new Border
        {
            // The person's own panel has room beside it but not below it, so it grows sideways.
            Child = content, MinWidth = 212, MaxWidth = seat == Me ? 460 : 212, Padding = new Thickness(8, 6, 8, 6), CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(2), BorderBrush = active ? Brushes.White : edge is null ? Brushes.Transparent : Res(edge),
            Background = Res(fill),
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        if (!replaying || seat == Me) return seatPanel;
        seatPanel.ToolTip = $"Right-click to choose how well {PlayerName(seat)} plays in this replay";
        seatPanel.MouseRightButtonUp += (_, e) => { e.Handled = true; ShowLevels(seat); };
        return seatPanel;
    }

    private void DrawTrick(Hand h, Trick trick, bool complete)
    {
        var best = h.BestPlay(trick);
        for (var i = 0; i < trick.Plays.Count; i++)
        {
            var p = trick.Plays[i];
            // Turned up, it could look like it should win.
            if (p.FaceDown && !h.Hides(p))
                Place(new TextBlock { Text = $"counts as {new Card(h.CalledSuit!.Value, Rank.Ace).SuitText}", FontSize = 12.5, Foreground = Res("Brass"), Width = 84, TextAlignment = TextAlignment.Center }, TrickSpots[p.Seat].X, TrickSpots[p.Seat].Y - 19);
            Place(new CardView(h.Hides(p) ? null : p.Card, marked: complete && i == best), TrickSpots[p.Seat].X, TrickSpots[p.Seat].Y);
        }
    }

    /// <summary>Says that a leaster is played: large in the middle before the first card, then smaller between the two players at the top.</summary>
    private void DrawLeaster(bool starting)
    {
        var lines = new StackPanel { Width = starting ? 548 : 260 };
        void Line(string text, double size, string color, FontWeight weight) => lines.Children.Add(new TextBlock { Text = text, FontSize = size, FontWeight = weight, Foreground = Res(color), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
        Line("LEASTER", starting ? 54 : 32, "Brass", FontWeights.Bold);
        if (starting) Line("Everyone passed, so everyone plays alone.", 20, "Cream", FontWeights.SemiBold);
        Line($"Fewest points wins,{(starting ? " " : "\n")}but you must take a trick.", starting ? 20 : 14, "Cream", starting ? FontWeights.SemiBold : FontWeights.Normal);
        Place(lines, starting ? 226 : 366, starting ? 190 : 16);
    }

    private void DrawResult(Hand h)
    {
        var r = h.Result!;
        var panel = new StackPanel { Width = 548 };
        panel.Children.Add(new TextBlock { Text = Summary(h), FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
        var grid = new Grid { Margin = new Thickness(0, 14, 0, 14) };
        for (var s = 0; s < Hand.Players; s++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition());
            var cell = new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = PlayerName(s), FontSize = 13, Foreground = Res("Muted"), TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis },
                    new TextBlock { Text = $"{r.Scores[s]:+0;−0;0}", FontSize = 22, Foreground = Res(r.Scores[s] > 0 ? "Brass" : "Cream"), TextAlignment = TextAlignment.Center },
                },
            };
            Grid.SetColumn(cell, s);
            grid.Children.Add(cell);
        }
        panel.Children.Add(grid);
        var pile = h.IsLeaster ? h.Blind : h.Buried;
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        row.Children.Add(new TextBlock { Text = h.IsLeaster ? "Blind" : "Buried", FontSize = 13, Foreground = Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) });
        foreach (var c in pile) row.Children.Add(new CardView(c, scale: 0.7) { Margin = new Thickness(0, 0, 6, 0) });
        panel.Children.Add(row);
        // Midway between the tallest box above and the person's own box.
        const double top = 152, bottom = 422;
        panel.Measure(new Size(548, 740));
        Place(panel, 226, top + Math.Max(8, (bottom - top - panel.DesiredSize.Height) / 2));
    }

    // ---- Input ----

    private void OnKey(object sender, KeyEventArgs e)
    {
        Action<object, RoutedEventArgs>? command = (Keyboard.Modifiers, e.Key) switch
        {
            (ModifierKeys.Control, Key.N) => NewGame_Click,
            (ModifierKeys.Control, Key.R) => Recent_Click,
            (ModifierKeys.Control, Key.H) => History_Click,
            (ModifierKeys.Control, Key.D) => Pin_Click,
            (ModifierKeys.Control, Key.OemComma) => Settings_Click,
            (ModifierKeys.None, Key.F1) => Rules_Click,
            _ => null,
        };
        if (command is not null)
        {
            e.Handled = true;
            if (!e.IsRepeat) command(this, e);
            return;
        }
        if (e.Key == Key.Escape && peeking)
        {
            e.Handled = true;
            Peek(false);
            return;
        }
        var n = e.Key is >= Key.D1 and <= Key.D8 ? e.Key - Key.D1 : e.Key is >= Key.NumPad1 and <= Key.NumPad8 ? e.Key - Key.NumPad1 : -1;
        if (n < 0 || hand is null || Keyboard.Modifiers != ModifierKeys.None) return;
        var cards = HandRow(hand);
        if (hand.Picker == Me && WaitingUnder(hand) is { } under) cards.Add(under);
        if (n < cards.Count && clickable.Contains(cards[n])) choice?.TrySetResult(cards[n]);
        e.Handled = true;
    }

    private async void Hint_Click(object sender, RoutedEventArgs e)
    {
        if (hand is not { } h || h.Turn != Me || choice is not { } asked) return;
        HintButton.IsEnabled = false;
        var copy = h.Clone();
        var ai = Enumerable.Range(1, Hand.Players - 1).Any(s => LevelOf(s) == Skill.Expert) ? Expert(1000) : new Ai(Skill.Strong, Random.Shared) { Samples = 150 };
        object advice = await Task.Run<object>(() => copy.Phase switch
        {
            Phase.Picking => ai.ShouldPick(copy) ? (true, ai.ChoosePickBlitz(copy)) : (false, Ai.ChoosePassBlitz(copy)),
            Phase.Cracking => ai.ChooseCrack(copy),
            Phase.Burying => ai.ChooseBury(copy),
            _ => ai.ChoosePlay(copy),
        });
        if (choice != asked) return; // answered in the meantime
        hinted.Clear();
        switch (advice)
        {
            case (bool pick, BlitzPairs show): prompt = $"Hint: {(pick ? "pick" : "pass")}{(show == 0 ? "" : $" and blitz {Blitz.Name(show)}")}."; break;
            case CrackPlan plan:
                var parts = new List<string>();
                if (plan.Crack) parts.Add(CrackWord(copy.Cracks.Count));
                if (plan.Blitz != 0) parts.Add("blitz " + Blitz.Name(plan.Blitz));
                prompt = parts.Count == 0 ? "Hint: don't double." : $"Hint: {string.Join(" and ", parts)}.";
                break;
            case Card c: hinted.Add(c); prompt = $"Hint: play the {c.Name}."; break;
            case BuryPlan p:
                hinted.Add(p.A);
                hinted.Add(p.B);
                prompt = $"Hint: bury {p.A} and {p.B}, then {(p.Call.Alone ? "go alone" : $"play with {p.Call.PartnerCard}" + (p.Call.Under is { } u ? $", {u} face down" : ""))}.";
                break;
        }
        Draw();
    }

    private void NewGame_Click(object sender, RoutedEventArgs e)
    {
        if (table.HandNumber > 1 && MessageBox.Show(this, "Start over? The scores go back to zero.", "New game", MessageBoxButton.OKCancel) != MessageBoxResult.OK) return;
        NewGame();
    }

    private void Recent_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new RecentWindow(recent, settings.Names) { Owner = this };
        if (dialog.ShowDialog() != true || dialog.Chosen is not { } deal) return;
        if (!replaying)
        {
            parked = recorded ? null : settled;
            parkedLog = [.. Log.Children.Cast<UIElement>()];
        }
        Run(deal);
    }

    private void EndReplay_Click(object sender, RoutedEventArgs e) => Run(null);

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new SettingsWindow(settings, history, recent) { Owner = this };
        if (dialog.ShowDialog() != true) return;
        settings = dialog.Settings;
        CardView.Look = settings.Look;
        try
        {
            settings.Save();
            recent.SetLimit(settings.KeepDeals);
        }
        catch (Exception x) when (x is System.IO.IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"The settings apply now but could not be saved: {x.Message}", "Settings");
        }
        Draw();
    }

    private void History_Click(object sender, RoutedEventArgs e) => new HistoryWindow(history, settings.Names) { Owner = this }.ShowDialog();

    private void Rules_Click(object sender, RoutedEventArgs e) => new RulesWindow { Owner = this }.ShowDialog();

    private void About_Click(object sender, RoutedEventArgs e) => new AboutWindow { Owner = this }.ShowDialog();
    private void Readme_Click(object sender, RoutedEventArgs e) => AboutWindow.Show(this, AboutWindow.Readme);
    private void Report_Click(object sender, RoutedEventArgs e) => AboutWindow.Show(this, AboutWindow.Issues);
    private void Exit_Click(object sender, RoutedEventArgs e) => Close();

    private void LastHand_Click(object sender, RoutedEventArgs e)
    {
        if (table.LastFinished is { } last) new LastHandWindow(last, settings.Names, Summary(last)) { Owner = this }.ShowDialog();
    }
}
