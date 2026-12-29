using System.Numerics;

namespace Sheepshead.Core;

/// <summary>Finds the exact result of the last few tricks when every hand is known and both sides play perfectly.
/// Works on bit masks, because the search visits many thousands of positions. Not for leasters, which have no two sides.</summary>
internal sealed class Endgame
{
    private static readonly int[] Power = [.. Card.Deck.Select(c => c.Power)];
    private static readonly int[] Points = [.. Card.Deck.Select(c => c.Points)];
    private static readonly int[] Group = [.. Card.Deck.Select(c => (int)c.Group)];
    private static readonly uint[] GroupMask = [.. Enumerable.Range(0, 4).Select(g => Card.Deck.Where(c => (int)c.Group == g).Aggregate(0u, (m, c) => m | c.Bit))];

    private readonly uint[] hands = new uint[Hand.Players];
    private readonly int side;        // bit set of the picker's side
    private readonly int picker;
    private readonly int called = -1; // the called fail suit
    private readonly uint partnerCard, under;
    private readonly int loss, stake;

    private Endgame(Hand h, int stake)
    {
        for (var s = 0; s < Hand.Players; s++) foreach (var c in h.Hands[s]) hands[s] |= c.Bit;
        picker = h.Picker!.Value;
        side = 1 << picker | (h.PartnerSeat is { } p ? 1 << p : 0);
        if (h.CalledSuit is { } suit) called = (int)suit;
        if (h.PartnerCard is { } card) partnerCard = card.Bit;
        if (h.Under is { } u) under = u.Bit;
        loss = h.Rules.DoubleOnTheBump ? 2 : 1;
        this.stake = stake;
    }

    /// <summary>The result for a seat, in the same units as playing the hand out: game points per single stake, nudged by card points.</summary>
    public static double Solve(Hand h, int me)
    {
        var picker = h.Picker!.Value;
        var share = me == picker ? h.PartnerSeat is null ? 4 : 2 : 1;
        var e = new Endgame(h, share * 60);
        int points = h.Buried.Sum(c => c.Points), tricks = 0;
        for (var i = 0; i < h.TrickWinners.Count; i++)
            if ((e.side >> h.TrickWinners[i] & 1) != 0) { points += h.Tricks[i].Points; tricks++; }
        int led = -1, best = -1, power = 0, onTable = 0, played = 0;
        if (h.CurrentTrick is { } t)
        {
            led = (int)h.GroupOf(t.Plays[0]);
            var b = t.Plays[h.BestPlay(t)];
            (best, power, onTable, played) = (b.Seat, Hand.Strength(b.Card, b.FaceDown, (Suit)led), t.Points, t.Plays.Count);
        }
        var value = e.Search(h.Turn, played, led, best, power, onTable, points, tricks, h.CalledSuitLed, int.MinValue, int.MaxValue) / 60.0;
        return (e.side >> me & 1) != 0 ? value : -value;
    }

    private int Final(int points, int tricks)
    {
        var value = points > 60 && tricks > 0 ? tricks == 6 ? 3 : points > 90 ? 2 : 1 : -loss * (tricks == 0 ? 3 : points <= 30 ? 2 : 1);
        return value * stake + points - 60;
    }

    /// <summary>Alpha-beta search; the picker's side wants the highest value.</summary>
    private int Search(int seat, int played, int led, int best, int power, int onTable, int points, int tricks, bool calledLed, int alpha, int beta)
    {
        if (played == Hand.Players)
        {
            if ((side >> best & 1) != 0) { points += onTable; tricks++; }
            (seat, played, led, onTable) = (best, 0, -1, 0);
        }
        var hand = hands[seat];
        if (hand == 0) return Final(points, tricks);

        var high = (side >> seat & 1) != 0;
        var result = high ? int.MinValue : int.MaxValue;
        var next = seat == Hand.Players - 1 ? 0 : seat + 1;
        for (var moves = Legal(seat, led, calledLed); moves != 0;)
        {
            // Queens and jacks have the highest positions within a suit, so this tries strong cards early.
            var c = 31 - BitOperations.LeadingZeroCount(moves);
            var bit = 1u << c;
            moves &= ~bit;
            var group = bit == under ? called : Group[c];
            var ledNow = played == 0 ? group : led;
            var strength = bit == under ? -1 : group == 3 || group == ledNow ? Power[c] : -2;
            var wins = played == 0 || strength > power;
            hands[seat] = hand & ~bit;
            var value = Search(next, played + 1, ledNow, wins ? seat : best, wins ? strength : power, onTable + Points[c],
                points, tricks, calledLed || ledNow == called, alpha, beta);
            hands[seat] = hand;
            if (high)
            {
                if (value > result) result = value;
                if (result > alpha) alpha = result;
            }
            else
            {
                if (value < result) result = value;
                if (result < beta) beta = result;
            }
            if (alpha >= beta) break;
        }
        return result;
    }

    /// <summary>The same rules as <see cref="Hand.LegalPlays(int)"/>.</summary>
    private uint Legal(int seat, int led, bool calledLed)
    {
        var hand = hands[seat];
        var waiting = called >= 0 && !calledLed;
        var holdsCalled = waiting && (hand & partnerCard) != 0;
        if (led < 0) return holdsCalled ? hand & (~GroupMask[called] | partnerCard) : hand;
        if (led == called)
        {
            if ((hand & partnerCard) != 0) return partnerCard;
            if ((hand & under) != 0) return under;
        }
        var follow = hand & GroupMask[led] & ~under;
        if (follow != 0) return follow;
        var free = hand;
        if (holdsCalled) free &= ~partnerCard;
        if (waiting && seat == picker)
        {
            var held = hand & (GroupMask[called] & ~under | under);
            if (BitOperations.PopCount(held) == 1) free &= ~held;
        }
        return free != 0 ? free : hand;
    }
}
