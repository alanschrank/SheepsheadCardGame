using System.Numerics;

namespace Sheepshead.Core;

/// <summary>Fast rule-of-thumb play. Reads only what the given seat can see: its own cards and public facts.</summary>
public static class Heuristics
{
    private static readonly uint TrumpMask = Card.Deck.Where(c => c.IsTrump).Aggregate(0u, (m, c) => m | c.Bit);
    private static readonly uint[] GroupMask = [.. Enum.GetValues<Suit>().Select(s => Card.Deck.Where(c => c.Group == s).Aggregate(0u, (m, c) => m | c.Bit))];
    private static readonly uint[] HigherMask = [.. Card.Deck.Select(c => Card.Deck.Where(d => d.Group == c.Group && d.Power > c.Power).Aggregate(0u, (m, d) => m | d.Bit))];

    // ---- Picking, burying, calling ----

    /// <summary>Rough value of six cards for picking.</summary>
    public static double PickStrength(IReadOnlyCollection<Card> hand)
    {
        var sum = hand.Sum(c => c.Rank switch
        {
            Rank.Queen => c.Suit <= Suit.Spades ? 3.4 : 2.9,
            Rank.Jack => 2.2,
            _ when c.IsTrump => c.Points >= 10 ? 1.4 : 1.1,
            Rank.Ace => 0.7,
            _ => 0,
        });
        return sum + 0.5 * (3 - hand.Where(c => !c.IsTrump).Select(c => c.Suit).Distinct().Count());
    }

    /// <summary>Where picking started to pay in simulated hands; double losses call for a better hand.</summary>
    public static double PickThreshold(RuleSet rules) => rules.DoubleOnTheBump ? 8.2 : 7.2;

    public static bool ShouldPick(Hand h, int seat)
    {
        var position = (seat - h.Dealer - 1 + Hand.Players) % Hand.Players;
        return h.MustPick || PickStrength(h.Hands[seat]) >= PickThreshold(h.Rules) - 0.15 * position;
    }

    /// <summary>Whether six cards are strong enough to double, for the side and level of cracking the hand is at.</summary>
    /// <remarks>The limits are where doubling started to pay in 90,000 simulated hands per partner rule.</remarks>
    public static bool ShouldDouble(Hand h) =>
        PickStrength(h.Hands[h.Turn]) >= (h.Phase == Phase.Picking ? 9.5 : h.Turn == h.Picker ? h.DeclaredAlone ? 16 : 13.5 : h.Cracks.Count switch { 0 => 10, 1 => 9.5, _ => 11 });

    /// <summary>Whether a hand not good enough to pick is still worth doubling.</summary>
    /// <remarks>In 200,000 simulated hands this lost with a called ace at any strength, and gained with the jack of diamonds only
    /// for strong hands and with double losses for the picker.</remarks>
    public static bool ShouldBlitzWhenPassing(Hand h) =>
        h.Rules is { Partner: PartnerMethod.JackOfDiamonds, DoubleOnTheBump: true } && PickStrength(h.Hands[h.Turn]) >= 8.5;

    /// <summary>All buries with their calls, best first.</summary>
    public static List<(Card A, Card B, CallOption Call, double Score)> RankBuries(Hand h)
    {
        var cards = h.Hands[h.Turn];
        var plans = new List<(Card, Card, CallOption, double)>();
        for (var i = 0; i < cards.Count; i++)
            for (var j = i + 1; j < cards.Count; j++)
            {
                var trial = h.Clone();
                trial.Bury(cards[i], cards[j]);
                foreach (var call in trial.CallOptions())
                    plans.Add((cards[i], cards[j], call, BuryScore(trial.Hands[h.Turn], cards[i], cards[j], call, h.Rules.DoubleOnTheBump)));
            }
        return [.. plans.OrderByDescending(p => p.Item4)];
    }

    private static double BuryScore(List<Card> kept, Card a, Card b, CallOption call, bool doubleLoss)
    {
        double score = a.Points + b.Points;
        foreach (var c in kept)
            score += c.Rank switch { Rank.Queen => 24, Rank.Jack => 19, _ when c.IsTrump => 14, Rank.Ace => 1, Rank.Ten => -7, Rank.King => -4, _ => -3 };
        score += 5 * (3 - kept.Where(c => !c.IsTrump).Select(c => c.Suit).Distinct().Count());
        // In simulated deals going alone beat having a partner from a strength of about 14, a little more with double losses.
        if (call.Alone) score -= 15 * ((doubleLoss ? 14.6 : 14.2) - PickStrength(kept));
        if (call.Under is { } under) score -= 8 + under.Points + (under.IsTrump ? under.Power / 6.0 : 0);
        // A shorter called suit is better: fewer cards of it to lose later.
        if (call.PartnerCard is { IsTrump: false } p) score -= 2 * kept.Count(c => c.Group == p.Suit);
        return score;
    }

    // ---- Playing ----

    public static Card ChoosePlay(Hand h, PlayStyle? style = null)
    {
        style ??= PlayStyle.Casual;
        var legal = SensiblePlays(h, style);
        if (legal.Count == 1) return legal[0];
        var scores = ScorePlays(h, legal, style);
        var best = 0;
        for (var i = 1; i < scores.Length; i++) if (scores[i] > scores[best]) best = i;
        return legal[best];
    }

    /// <summary>The legal cards, without the trump that an opponent of the picker should not lead: it takes trump from friends
    /// and does the picker's work. The exception is a top trump that will probably clear the trump still out.</summary>
    internal static List<Card> SensiblePlays(Hand h, PlayStyle style)
    {
        var legal = h.LegalPlays();
        if (!style.OpponentsSaveTrump || h.CurrentTrick is not null || h.IsLeaster || h.Turn == h.Picker || h.Turn == h.PartnerSeat || legal.All(c => c.IsTrump)) return legal;
        var top = ClearingTrump(h);
        return legal.Where(c => !c.IsTrump || (top & c.Bit) != 0).ToList();
    }

    /// <summary>The trump that beat all trump still out, if leading them is likely to clear it: when few are out, no more than
    /// this player holds, or when two leads in a row would win. In simulated hands such leads gained about half a point and
    /// other trump leads lost as much.</summary>
    internal static uint ClearingTrump(Hand h)
    {
        var mine = 0u;
        foreach (var c in h.Hands[h.Turn]) mine |= c.Bit;
        mine &= TrumpMask;
        var others = TrumpMask & ~h.SeenMask & ~mine;
        var top = 0u;
        foreach (var c in h.Hands[h.Turn]) if (c.IsTrump && (HigherMask[c.Index] & others) == 0) top |= c.Bit;
        var (held, still) = (BitOperations.PopCount(mine), BitOperations.PopCount(others));
        return still <= 2 || held >= still || BitOperations.PopCount(top) >= 2 && still <= 5 ? top : 0;
    }

    /// <summary>How good each legal card looks to the player whose turn it is.</summary>
    internal static double[] ScorePlays(Hand h, List<Card> legal, PlayStyle w)
    {
        var me = h.Turn;
        var unseen = ~h.SeenMask;
        foreach (var c in h.Hands[me]) unseen &= ~c.Bit;
        if (me == h.Picker) foreach (var c in h.Buried) unseen &= ~c.Bit;

        var scores = new double[legal.Count];
        for (var i = 0; i < scores.Length; i++)
        {
            var c = legal[i];
            scores[i] = h.CurrentTrick is { } trick ? h.IsLeaster ? DuckScore(h, trick, c) : FollowScore(h, me, trick, c, unseen, w)
                : h.IsLeaster ? -c.Points - c.Power / 20.0 : LeadScore(h, me, c, unseen, w);
        }
        return scores;
    }

    /// <summary>How sure this seat is that another is on its side: 1 ally, 0 opponent.</summary>
    private static double Ally(Hand h, int me, int other, PlayStyle w)
    {
        if (me == h.Picker && (h.KnownOpponents & 1 << other) != 0) return 0;
        if (me == h.Picker) return h.PartnerRevealed && other == h.PartnerSeat ? 1 : h.PartnerCard is null || h.PartnerRevealed || HoldsPartnerCard(h, me) ? 0 : w.PickerTrust;
        var iAmPartner = me == h.PartnerSeat;
        if (other == h.Picker) return iAmPartner ? 1 : 0;
        if (iAmPartner) return 0;
        if (h.DeclaredAlone || (h.KnownOpponents & 1 << other) != 0) return 1;
        return h.PartnerRevealed ? other == h.PartnerSeat ? 0 : 1 : w.OpponentTrust;
    }

    private static bool HoldsPartnerCard(Hand h, int me) =>
        h.PartnerCard is { } p && (h.Hands[me].Contains(p) || h.Buried.Contains(p));

    private static double KeepValue(Hand h, int me, Card c, PlayStyle w) =>
        (c == h.Under ? 0 : c.Rank switch { Rank.Queen => w.KeepQueen, Rank.Jack => w.KeepJack, _ when c.IsTrump => w.KeepTrump, Rank.Ace => w.KeepAce, _ => 0 })
        * (me == h.Picker ? 1 : me == h.PartnerSeat ? w.PartnerKeep : w.OpponentKeep);

    /// <summary>Chance that a card now winning is not beaten by one player still to act.</summary>
    private static double HoldChance(Hand h, Card card, bool faceDown, Suit led, int cardsInHand, uint unseen, PlayStyle w)
    {
        var total = Math.Max(1, BitOperations.PopCount(unseen));
        double None(uint mask) => Math.Pow(1 - (double)BitOperations.PopCount(unseen & mask) / total, cardsInHand);
        if (card.IsTrump && !faceDown)
        {
            var noHigher = None(HigherMask[card.Index]);
            // On a fail lead, only a player without that suit may trump over.
            return led == Suit.Diamonds ? noHigher : 1 - None(GroupMask[(int)led]) * (1 - noHigher);
        }
        var higher = faceDown ? GroupMask[(int)led] : HigherMask[card.Index];
        var isVoid = None(GroupMask[(int)led]);
        return Math.Clamp(None(higher) - w.TrumpIn * isVoid * (1 - None(TrumpMask)), 0, 1);
    }

    private static double FollowScore(Hand h, int me, Trick trick, Card c, uint unseen, PlayStyle w)
    {
        var led = h.GroupOf(trick.Plays[0]);
        var bestPlay = trick.Plays[h.BestPlay(trick)];
        var under = c == h.Under;
        var wins = Hand.Strength(c, under, led) > Hand.Strength(bestPlay.Card, bestPlay.FaceDown, led);
        var (winCard, winDown, winAlly) = wins ? (c, under, 1.0) : (bestPlay.Card, bestPlay.FaceDown, Ally(h, me, bestPlay.Seat, w));

        // Walk the players still to act: each may take the trick over, for or against us.
        double hold = 1, lostToAlly = 0;
        for (var i = trick.Plays.Count + 1; i < Hand.Players; i++)
        {
            var seat = (me + i - trick.Plays.Count) % Hand.Players;
            var ally = Ally(h, me, seat, w);
            var beats = 1 - HoldChance(h, winCard, winDown, led, h.Hands[seat].Count, unseen, w);
            beats *= 1 - w.Yield * ally * winAlly; // allies rarely overtake each other
            lostToAlly += hold * beats * ally;
            hold *= 1 - beats;
        }
        var ourChance = hold * winAlly + lostToAlly;
        var points = VisiblePoints(h, me, trick) + w.OwnPoints * c.Points + w.PointsToCome * (Hand.Players - 1 - trick.Plays.Count) + w.TrickValue;
        var score = points * (2 * ourChance - 1) - KeepValue(h, me, c, w);
        if (!c.IsTrump && h.Hands[me].Count(o => o.Group == c.Group) == 1) score += w.GoVoid;
        return score;
    }

    /// <summary>Points on the table. Only the picker knows a hidden card; everyone else assumes a few points.</summary>
    private static double VisiblePoints(Hand h, int me, Trick trick) =>
        trick.Plays.Sum(p => h.Hides(p) && me != h.Picker ? 3 : p.Card.Points);

    private static double LeadScore(Hand h, int me, Card c, uint unseen, PlayStyle w)
    {
        double hold = 1;
        for (var s = 0; s < Hand.Players; s++)
            if (s != me) hold *= 1 - (1 - HoldChance(h, c, c == h.Under, h.GroupInHand(c), h.Hands[s].Count, unseen, w)) * (1 - w.LeadYield * Ally(h, me, s, w));
        var score = (w.LeadOwnPoints * c.Points + w.LeadPoints) * (2 * hold - 1) - KeepValue(h, me, c, w) * w.LeadKeep;
        var trumpOut = (unseen & TrumpMask) != 0;
        if (me == h.Picker || me == h.PartnerSeat)
        {
            if (c.IsTrump && c != h.Under && trumpOut)
                score += (me == h.Picker ? w.PickerLeadTrump : w.PartnerLeadTrump) + w.LeadTrumpLater * h.TrickWinners.Count
                    + (me == h.Picker ? w.PickerLeadHigh : w.PartnerLeadHigh) * (c.Power - 75) / 30;
        }
        else
        {
            if (c.IsTrump) score -= w.OpponentsSaveTrump && (ClearingTrump(h) & c.Bit) != 0 ? 0 : w.OpponentLeadTrump;
            else if (h.CalledSuit == c.Group && !h.CalledSuitLed) score += w.LeadCalledSuit; // flush out the called ace
        }
        if (!c.IsTrump) score -= w.LeadLongSuit * (h.Hands[me].Count(o => o.Group == c.Group) - 1);
        return score;
    }

    /// <summary>Leaster: stay under the winning card, shedding points and power; if winning anyway, win cheaply.</summary>
    private static double DuckScore(Hand h, Trick trick, Card c)
    {
        var led = h.GroupOf(trick.Plays[0]);
        var best = trick.Plays[h.BestPlay(trick)];
        return Hand.Strength(c, false, led) > Hand.Strength(best.Card, false, led)
            ? -10 - c.Points - trick.Plays.Sum(p => p.Card.Points)
            : c.Points + c.Power / 20.0;
    }
}
