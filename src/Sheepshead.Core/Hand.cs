using System.Numerics;

namespace Sheepshead.Core;

public enum Phase { Picking, Burying, Calling, Cracking, Playing, Done }

/// <summary>A card played. FaceDown marks the picker's stand-in for the called suit, which cannot win, even if the rules show it.</summary>
public readonly record struct Play(int Seat, Card Card, bool FaceDown);

public sealed class Trick
{
    public List<Play> Plays { get; } = new(Hand.Players);
    public int Leader => Plays[0].Seat;
    public int Points => Plays.Sum(p => p.Card.Points);
    public Trick Clone() { var t = new Trick(); t.Plays.AddRange(Plays); return t; }
}

/// <summary>A choice the picker has after burying. <see cref="PartnerCard"/> is null when going alone.
/// <see cref="Under"/> is the card placed face down when the picker holds no card of the called suit.</summary>
public sealed record CallOption(Card? PartnerCard, Card? Under = null)
{
    public bool Alone => PartnerCard is null;
}

/// <param name="Scores">Game points won or lost per seat; they always add up to zero.</param>
/// <param name="PickerPoints">Card points of the picker's side (0 in a leaster).</param>
public sealed record HandResult(int[] Scores, bool Redeal, int PickerPoints, int PickerTricks, IReadOnlyList<int> Winners);

/// <summary>One deal of five-handed Sheepshead, from picking to scoring. Holds everything, including what
/// players may not see; <see cref="Sampler"/> produces what a single seat can know.</summary>
public sealed class Hand
{
    public const int Players = 5;

    private Hand(RuleSet rules, int dealer, int multiplier) { Rules = rules; Dealer = dealer; baseMultiplier = multiplier; }

    private readonly int baseMultiplier;

    public RuleSet Rules { get; }
    public int Dealer { get; }

    /// <summary>What the hand counts: doublers, cracks and blitzes each double it.</summary>
    public int Multiplier => baseMultiplier << (Cracks.Count + Blitzes.Sum(b => BitOperations.PopCount((uint)b)));

    /// <summary>Doublers in force when the hand was dealt, before cracks and blitzes.</summary>
    public int BaseMultiplier => baseMultiplier;

    /// <summary>The cards as dealt: six per seat. Never changes.</summary>
    public IReadOnlyList<IReadOnlyList<Card>> Dealt { get; private init; } = [];

    /// <summary>The two cards of the blind as dealt.</summary>
    public IReadOnlyList<Card> DealtBlind { get; private init; } = [];
    public List<Card>[] Hands { get; private set; } = [];
    public List<Card> Blind { get; private set; } = [];
    public List<Card> Buried { get; private set; } = [];
    public Phase Phase { get; private set; } = Phase.Picking;
    public int Turn { get; private set; }
    public int PassCount { get; private set; }
    public int? Picker { get; private set; }
    public bool IsLeaster { get; private set; }

    /// <summary>The announced partner card, or null in a leaster or when the picker declared going alone.</summary>
    public Card? PartnerCard { get; private set; }

    /// <summary>Who holds the partner card. Null if there is no partner, including a picker secretly holding it.</summary>
    public int? PartnerSeat { get; internal set; }

    public bool PartnerRevealed { get; private set; }

    /// <summary>Whether the partner was known before the first card was played.</summary>
    private bool revealedAtStart;
    public bool DeclaredAlone { get; private set; }

    /// <summary>The picker's face-down card standing in for the called suit.</summary>
    public Card? Under { get; internal set; }

    /// <summary>True once the called suit has been led, which lifts the restrictions on it.</summary>
    public bool CalledSuitLed { get; private set; }

    /// <summary>Seats that cracked, recracked and re-recracked, in that order.</summary>
    public List<int> Cracks { get; private set; } = [];

    /// <summary>Pairs shown by each seat.</summary>
    public BlitzPairs[] Blitzes { get; private set; } = new BlitzPairs[Players];

    /// <summary>Bit set of seats that gave themselves away as opponents by cracking or blitzing.</summary>
    public int KnownOpponents { get; private set; }

    /// <summary>Bit set of seats that declined at the present level of cracking.</summary>
    private int declined;

    /// <summary>Tricks in order; the last may be incomplete.</summary>
    public List<Trick> Tricks { get; private set; } = [];

    /// <summary>Winner of each completed trick.</summary>
    public List<int> TrickWinners { get; private set; } = [];
    public HandResult? Result { get; private set; }

    /// <summary>Cards played face up so far.</summary>
    public uint SeenMask { get; private set; }

    public Trick? CurrentTrick => Tricks.Count > TrickWinners.Count ? Tricks[^1] : null;

    /// <summary>The fail suit of the called ace (or ten), or null when not playing called ace.</summary>
    public Suit? CalledSuit => Rules.Partner == PartnerMethod.CalledAce ? PartnerCard?.Suit : null;

    public bool MustPick => Rules.NoPick == NoPickRule.DealerMustPick && PassCount == Players - 1;

    /// <summary>Seats that were dealt no trump and no points: only sevens, eights and nines of the fail suits.</summary>
    public IEnumerable<int> WorthlessSeats => Enumerable.Range(0, Players).Where(s => Dealt[s].All(c => !c.IsTrump && c.Points == 0));

    /// <summary>Whether a house rule has this hand dealt again before anyone acts.</summary>
    public bool MustRedeal => Rules.RedealWorthless && WorthlessSeats.Any();

    public static Hand Deal(RuleSet rules, int dealer, Random rng, int multiplier = 1)
    {
        var deck = Card.Deck.ToArray();
        rng.Shuffle(deck);
        return FromCards(rules, dealer, [.. Enumerable.Range(0, Players).Select(i => deck[(i * 6)..(i * 6 + 6)])], deck[30..], multiplier);
    }

    /// <summary>Starts a hand with chosen cards: six per seat and two in the blind.</summary>
    public static Hand FromCards(RuleSet rules, int dealer, Card[][] hands, Card[] blind, int multiplier = 1)
    {
        if (hands.Length != Players || hands.Any(h => h.Length != 6) || blind.Length != 2 ||
            hands.SelectMany(h => h).Concat(blind).Distinct().Count() != 32)
            throw new ArgumentException("Need five hands of six cards and a blind of two, all different.");
        return new Hand(rules, dealer, multiplier)
        {
            Dealt = [.. hands.Select(h => h.ToArray())], DealtBlind = [.. blind],
            Hands = [.. hands.Select(h => h.ToList())],
            Blind = [.. blind],
            Turn = (dealer + 1) % Players,
        };
    }

    public Hand Clone() => new(Rules, Dealer, baseMultiplier)
    {
        Dealt = Dealt, DealtBlind = DealtBlind,
        Hands = [.. Hands.Select(h => new List<Card>(h))],
        Blind = [.. Blind], Buried = [.. Buried],
        Phase = Phase, Turn = Turn, PassCount = PassCount, Picker = Picker, IsLeaster = IsLeaster,
        PartnerCard = PartnerCard, PartnerSeat = PartnerSeat, PartnerRevealed = PartnerRevealed,
        revealedAtStart = revealedAtStart, DeclaredAlone = DeclaredAlone, Under = Under, CalledSuitLed = CalledSuitLed,
        Tricks = [.. Tricks.Select(t => t.Clone())], TrickWinners = [.. TrickWinners],
        Cracks = [.. Cracks], Blitzes = [.. Blitzes], KnownOpponents = KnownOpponents, declined = declined,
        Result = Result, SeenMask = SeenMask,
    };

    /// <summary>This hand as it was before the first card was played.</summary>
    internal Hand Replay()
    {
        var h = Clone();
        foreach (var p in Tricks.SelectMany(t => t.Plays)) h.Hands[p.Seat].Add(p.Card);
        h.Tricks.Clear();
        h.TrickWinners.Clear();
        h.SeenMask = 0;
        h.CalledSuitLed = false;
        h.PartnerRevealed = revealedAtStart;
        h.StartPlay();
        return h;
    }

    // ---- Picking ----

    /// <summary>Whether the seat whose turn it is may show a pair while passing.</summary>
    public bool CanBlitzWhenPassing => Phase == Phase.Picking && Rules.BlitzWhenPassing && !MustPick && AvailableBlitzes() != BlitzPairs.None;

    /// <summary>Leaves the blind to the next player, with a blitz if the rules allow that. A hand that nobody picks and that is dealt again loses it.</summary>
    public void Pass(BlitzPairs blitz = BlitzPairs.None)
    {
        Require(Phase.Picking);
        if (MustPick) throw new InvalidOperationException("The dealer must pick.");
        if (blitz != BlitzPairs.None && (!Rules.BlitzWhenPassing || (blitz & ~AvailableBlitzes()) != 0)) throw new InvalidOperationException("That blitz is not possible.");
        Blitzes[Turn] = blitz;
        PassCount++;
        if (PassCount < Players) { Turn = (Turn + 1) % Players; return; }
        if (Rules.NoPick == NoPickRule.Leaster)
        {
            IsLeaster = true;
            StartPlay();
        }
        else
        {
            Result = new HandResult(new int[Players], true, 0, 0, []);
            Phase = Phase.Done;
        }
    }

    /// <summary>Takes the blind. A blitz must be shown now, before seeing it.</summary>
    public void Pick(BlitzPairs blitz = BlitzPairs.None)
    {
        Require(Phase.Picking);
        if ((blitz & ~AvailableBlitzes()) != 0) throw new InvalidOperationException("That blitz is not possible.");
        Blitzes[Turn] = blitz;
        Picker = Turn;
        Hands[Turn].AddRange(Blind);
        Phase = Phase.Burying;
    }

    // ---- Burying and calling ----

    public void Bury(Card a, Card b)
    {
        Require(Phase.Burying);
        var hand = Hands[Turn];
        if (a == b || !hand.Contains(a) || !hand.Contains(b)) throw new InvalidOperationException("Bury two different cards from your hand.");
        hand.Remove(a);
        hand.Remove(b);
        Buried = [a, b];
        Phase = Phase.Calling;
    }

    /// <summary>Every call the picker may make now. Never empty.</summary>
    public List<CallOption> CallOptions()
    {
        Require(Phase.Calling);
        var hand = Hands[Turn];
        var owned = hand.Concat(Buried).ToHashSet();
        var options = new List<CallOption>();
        if (Rules.Partner == PartnerMethod.JackOfDiamonds)
        {
            // Suits run from clubs down, so the next jack up from diamonds is the previous suit.
            Card? partner = Card.JackOfDiamonds;
            if (Rules.CallUp)
                partner = Enumerable.Range(0, 4).Select(i => (Card?)new Card((Suit)(3 - i), Rank.Jack)).FirstOrDefault(c => !owned.Contains(c!.Value));
            if (partner is not null) options.Add(new CallOption(partner));
        }
        else
        {
            Suit[] fail = [Suit.Clubs, Suit.Spades, Suit.Hearts];
            bool Holds(Suit s) => hand.Any(c => c.Group == s);
            var aces = fail.Where(s => !owned.Contains(new Card(s, Rank.Ace))).ToList();
            options.AddRange(aces.Where(Holds).Select(s => new CallOption(new Card(s, Rank.Ace))));
            if (options.Count == 0)
                options.AddRange(from s in aces from c in hand select new CallOption(new Card(s, Rank.Ace), c));
            if (aces.Count == 0)
                options.AddRange(fail.Where(s => Holds(s) && !owned.Contains(new Card(s, Rank.Ten))).Select(s => new CallOption(new Card(s, Rank.Ten))));
        }
        if (Rules.AllowAlone || options.Count == 0) options.Add(new CallOption(null));
        return options;
    }

    public void Call(CallOption option)
    {
        if (!CallOptions().Contains(option)) throw new InvalidOperationException("That call is not allowed.");
        PartnerCard = option.PartnerCard;
        Under = option.Under;
        DeclaredAlone = option.Alone;
        FindPartner();
        // Everyone saw the partner card if its holder blitzed with it while passing.
        if (PartnerSeat is { } p && Blitzes[p].HasFlag(Blitz.PairOf(PartnerCard!.Value)) && Blitz.PairOf(PartnerCard.Value) != BlitzPairs.None) PartnerRevealed = true;
        Phase = Phase.Cracking;
        NextOffer();
    }

    /// <summary>Whether the players may not see which card was played.</summary>
    public bool Hides(Play play) => play.FaceDown && !Rules.UnderFaceUp;

    // ---- Cracking and blitzing ----

    /// <summary>Whether the seat whose turn it is may double now: crack, recrack or re-recrack.</summary>
    public bool CanCrack => Phase == Phase.Cracking && Rules.Crack != CrackRule.Off && Cracks.Count < 3;

    /// <summary>Pairs the seat whose turn it is holds and has not shown yet.</summary>
    public BlitzPairs AvailableBlitzes() => Blitz.Pairs
        .Where(p => Rules.Blitz.HasFlag(p) && !Blitzes[Turn].HasFlag(p) && Blitz.Cards(p).All(Hands[Turn].Contains))
        .Aggregate(BlitzPairs.None, (all, p) => all | p);

    /// <summary>Answers a chance to crack. Doing neither passes the chance to the next player.</summary>
    public void Respond(bool crack, BlitzPairs blitz = BlitzPairs.None)
    {
        Require(Phase.Cracking);
        if (crack && !CanCrack) throw new InvalidOperationException("Cracking is not possible.");
        if ((blitz & ~AvailableBlitzes()) != 0) throw new InvalidOperationException("That blitz is not possible.");
        if ((crack || blitz != BlitzPairs.None) && Turn != Picker)
        {
            if (Cracks.Count == 1) PartnerRevealed = true;
            else KnownOpponents |= 1 << Turn;
        }
        Blitzes[Turn] |= blitz;
        if (crack) { Cracks.Add(Turn); declined = 0; }
        else declined |= 1 << Turn;
        NextOffer();
    }

    /// <summary>Finds who may double next: opponents, then the picker's side after a crack, then opponents again.</summary>
    private void NextOffer()
    {
        for (var i = 0; i < Players && Cracks.Count < 3; i++)
        {
            var seat = (Picker!.Value + i) % Players;
            var pickerSide = seat == Picker || seat == PartnerSeat;
            if (pickerSide != (Cracks.Count == 1) || (declined & 1 << seat) != 0) continue;
            // A player who passed gave up the first crack, unless the rule says otherwise.
            if (Cracks.Count == 0 && Rules.Crack != CrackRule.AnyOpponent && (seat - Dealer - 1 + Players) % Players < PassCount) continue;
            Turn = seat;
            if (CanCrack || AvailableBlitzes() != BlitzPairs.None) return;
        }
        StartPlay();
    }

    /// <summary>Skips the rest of the cracking, for looking ahead.</summary>
    internal void EndCracking()
    {
        Require(Phase.Cracking);
        StartPlay();
    }

    internal void FindPartner()
    {
        PartnerSeat = null;
        if (PartnerCard is not { } card) return;
        for (var s = 0; s < Players; s++)
            if (s != Picker && (Hands[s].Contains(card) || Tricks.Any(t => t.Plays.Any(p => p.Seat == s && p.Card == card)))) PartnerSeat = s;
    }

    // ---- Playing ----

    private void StartPlay()
    {
        Phase = Phase.Playing;
        revealedAtStart = PartnerRevealed;
        Turn = (Dealer + 1) % Players;
    }

    /// <summary>The group a card in a player's hand counts as; the under card counts as the called suit.</summary>
    public Suit GroupInHand(Card card) => card == Under ? CalledSuit!.Value : card.Group;

    public Suit? LedGroup => CurrentTrick is { } t ? GroupOf(t.Plays[0]) : null;

    public Suit GroupOf(Play play) => play.FaceDown ? CalledSuit!.Value : play.Card.Group;

    public List<Card> LegalPlays() => LegalPlays(Turn);

    public List<Card> LegalPlays(int seat)
    {
        Require(Phase.Playing);
        var hand = Hands[seat];
        var called = CalledSuitLed ? null : CalledSuit;
        var holdsCalled = called is not null && hand.Contains(PartnerCard!.Value);
        if (LedGroup is not { } led)
            // The partner may lead the called suit only with the called card itself.
            return hand.Where(c => !holdsCalled || c == PartnerCard || c.Group != called).ToList();

        // CalledSuitLed is already set while the called suit's own trick is running, so check that trick directly.
        if (led == CalledSuit)
        {
            if (hand.Contains(PartnerCard!.Value)) return [PartnerCard.Value];
            if (Under is { } under && hand.Contains(under)) return [under];
        }
        var follow = hand.Where(c => GroupInHand(c) == led).ToList();
        if (follow.Count > 0) return follow;

        // Nothing to follow with: the called card, and the picker's last card of its suit, must wait for that suit.
        var free = new List<Card>(hand);
        if (holdsCalled) free.Remove(PartnerCard!.Value);
        if (called is not null && seat == Picker)
        {
            var held = hand.Where(c => GroupInHand(c) == called).ToList();
            if (held.Count == 1) free.Remove(held[0]);
        }
        return free.Count > 0 ? free : [.. hand];
    }

    public void PlayCard(Card card)
    {
        if (!LegalPlays().Contains(card)) throw new InvalidOperationException($"{card} may not be played now.");
        var trick = CurrentTrick;
        if (trick is null) Tricks.Add(trick = new Trick());
        var play = new Play(Turn, card, card == Under);
        Hands[Turn].Remove(card);
        trick.Plays.Add(play);
        if (!Hides(play)) SeenMask |= card.Bit;
        if (trick.Plays.Count == 1 && CalledSuit is { } suit && GroupOf(play) == suit) CalledSuitLed = true;
        if (card == PartnerCard && !play.FaceDown) PartnerRevealed = true;
        if (trick.Plays.Count < Players) { Turn = (Turn + 1) % Players; return; }

        var winner = trick.Plays[BestPlay(trick)].Seat;
        TrickWinners.Add(winner);
        Turn = winner;
        if (TrickWinners.Count == 6) Finish();
    }

    /// <summary>How strongly a play competes for a trick; negative when it cannot win.</summary>
    public static int Strength(Card card, bool faceDown, Suit led) =>
        faceDown ? -1 : card.IsTrump || card.Group == led ? card.Power : -2;

    /// <summary>Position in the trick of the play that is winning it.</summary>
    public int BestPlay(Trick trick)
    {
        var led = GroupOf(trick.Plays[0]);
        var best = 0;
        for (var i = 1; i < trick.Plays.Count; i++)
            if (Strength(trick.Plays[i].Card, trick.Plays[i].FaceDown, led) > Strength(trick.Plays[best].Card, trick.Plays[best].FaceDown, led)) best = i;
        return best;
    }

    // ---- Scoring ----

    /// <summary>Card points taken in completed tricks, without the buried cards or a leaster's blind.</summary>
    public int PointsTaken(int seat)
    {
        var sum = 0;
        for (var i = 0; i < TrickWinners.Count; i++) if (TrickWinners[i] == seat) sum += Tricks[i].Points;
        return sum;
    }

    private void Finish()
    {
        Phase = Phase.Done;
        Result = IsLeaster ? ScoreLeaster() : ScorePicked();
    }

    /// <summary>Fewest points wins, but only for players who took a trick. The last trick also takes the blind.</summary>
    private HandResult ScoreLeaster()
    {
        var points = Enumerable.Range(0, Players).Select(PointsTaken).ToArray();
        points[TrickWinners[^1]] += Blind.Sum(c => c.Points);
        var eligible = TrickWinners.Distinct().ToList();
        var low = eligible.Min(s => points[s]);
        var winners = eligible.Where(s => points[s] == low).Order().ToList();
        // One winner collects 1 from each other player; tied winners each collect and share the same way.
        var scores = Enumerable.Range(0, Players).Select(s => (winners.Contains(s) ? Players - winners.Count : -winners.Count) * Multiplier).ToArray();
        return new HandResult(scores, false, 0, 0, winners);
    }

    private HandResult ScorePicked()
    {
        var picker = Picker!.Value;
        bool OnTeam(int s) => s == picker || s == PartnerSeat;
        var points = Buried.Sum(c => c.Points) + Enumerable.Range(0, Players).Where(OnTeam).Sum(PointsTaken);
        var tricks = TrickWinners.Count(OnTeam);
        var won = points > 60 && tricks > 0;
        var value = won
            ? tricks == 6 ? 3 : points > 90 ? 2 : 1
            : (tricks == 0 ? 3 : points <= 30 ? 2 : 1) * (Rules.DoubleOnTheBump ? -2 : -1);
        value *= Multiplier;
        var scores = new int[Players];
        for (var s = 0; s < Players; s++)
            scores[s] = s == picker ? (PartnerSeat is null ? 4 : 2) * value : s == PartnerSeat ? value : -value;
        return new HandResult(scores, false, points, tricks, [.. Enumerable.Range(0, Players).Where(s => OnTeam(s) == won)]);
    }

    private void Require(Phase phase)
    {
        if (Phase != phase) throw new InvalidOperationException($"Not possible while {Phase}.");
    }
}
