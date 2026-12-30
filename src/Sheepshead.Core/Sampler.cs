namespace Sheepshead.Core;

/// <summary>Deals the cards a seat cannot see at random, consistent with everything that seat has observed.
/// Computer players only ever look ahead in these samples, so they cannot use hidden cards.</summary>
public static class Sampler
{
    // Owners 0-4 are the hands; these follow.
    private const int BuriedPile = 5, UnderPlayed = 6, BlindPile = 7, Owners = 8;

    public static Hand Sample(Hand actual, int me, Random rng)
    {
        var picker = actual.Picker;
        var iPicked = picker == me;
        var capacity = new int[Owners];
        for (var s = 0; s < Hand.Players; s++) if (s != me) capacity[s] = actual.Hands[s].Count;
        if (picker is null) capacity[BlindPile] = 2;
        else if (!iPicked) capacity[BuriedPile] = actual.Buried.Count;
        var underPlayed = actual.Under is { } u && !actual.Hands[picker!.Value].Contains(u);
        var underHidden = underPlayed && !iPicked && !actual.Rules.UnderFaceUp;
        if (underHidden) capacity[UnderPlayed] = 1;

        var known = actual.SeenMask;
        foreach (var c in actual.Hands[me]) known |= c.Bit;
        if (iPicked)
        {
            foreach (var c in actual.Buried) known |= c.Bit;
            if (underPlayed) known |= actual.Under!.Value.Bit;
        }
        var unknown = Card.Deck.Where(c => (known & c.Bit) == 0).ToList();
        var allowed = unknown.ToDictionary(c => c, c => Eligible(actual, me, c));

        List<Card>[]? piles = null;
        for (var attempt = 0; attempt < 40 && piles is null; attempt++)
            piles = TryDeal(actual, me, unknown, allowed, capacity, rng);
        // Practically unreachable, but any deal of the right size beats failing in the middle of a game.
        piles ??= AnyDeal(unknown, capacity, rng);

        var h = actual.Clone();
        for (var s = 0; s < Hand.Players; s++) if (s != me) { h.Hands[s].Clear(); h.Hands[s].AddRange(piles[s]); }
        if (picker is null) { h.Blind.Clear(); h.Blind.AddRange(piles[BlindPile]); }
        else if (!iPicked)
        {
            h.Buried.Clear();
            h.Buried.AddRange(piles[BuriedPile]);
            if (underHidden)
            {
                h.Under = piles[UnderPlayed][0];
                foreach (var t in h.Tricks)
                    for (var i = 0; i < t.Plays.Count; i++)
                        if (t.Plays[i].FaceDown) t.Plays[i] = t.Plays[i] with { Card = h.Under.Value };
            }
            else if (actual.Under is not null && !underPlayed) h.Under = piles[picker.Value].MinBy(c => c.Power);
        }
        h.FindPartner();
        return h;
    }

    /// <summary>Bit set of owners that could hold a card, judged from public information.</summary>
    private static int Eligible(Hand h, int me, Card card)
    {
        var owners = 0xFF & ~(1 << me);
        for (var i = 0; i < h.Tricks.Count; i++)
        {
            var plays = h.Tricks[i].Plays;
            var led = h.GroupOf(plays[0]);
            if (led != card.Group) continue;
            foreach (var p in plays)
                // Not following shows a void, and so does the face-down card. Whoever holds the called card must play it.
                if (p.FaceDown || h.GroupOf(p) != led || (led == h.CalledSuit && card == h.PartnerCard)) owners &= ~(1 << p.Seat);
        }
        var pickerOwns = h.Picker is { } p0 ? 1 << p0 | 1 << BuriedPile | 1 << UnderPlayed : 0;
        if (Blitz.PairOf(card) is var pair and not BlitzPairs.None)
            for (var s = 0; s < Hand.Players; s++)
                if (h.Blitzes[s].HasFlag(pair)) owners &= s == h.Picker ? pickerOwns : 1 << s;
        if (h.Picker is not { } picker) return owners;
        if (h.PartnerCard is not { } partner) return owners;

        if (card == partner)
        {
            // Cracking tells which side a player is on.
            owners &= ~h.KnownOpponents;
            if (h.PartnerRevealed && h.PartnerSeat is { } known) owners &= 1 << known;
        }
        var calledAce = h.CalledSuit is not null;
        if (card == partner && (calledAce || h.Rules.CallUp)) owners &= ~pickerOwns;
        if (h.Under is not null && card.Suit == h.CalledSuit && !card.IsTrump) owners &= ~(1 << picker);
        // The call itself shows some of the picker's cards: lower jacks when calling up, all aces when calling a ten.
        if (!calledAce && card.Rank == Rank.Jack && card.Suit > partner.Suit) owners &= pickerOwns;
        if (calledAce && partner.Rank == Rank.Ten && card.Rank == Rank.Ace && !card.IsTrump) owners &= pickerOwns;
        return owners;
    }

    private static List<Card>[]? TryDeal(Hand h, int me, List<Card> unknown, Dictionary<Card, int> allowed, int[] capacity, Random rng)
    {
        var left = (int[])capacity.Clone();
        var piles = NewPiles();
        var todo = new List<Card>(unknown);

        // Until the called suit is led, the picker still has a card of it.
        if (h.CalledSuit is { } called && !h.CalledSuitLed && h.Under is null && h.Picker is { } p && p != me)
        {
            var hold = todo.Where(c => c.Group == called && (allowed[c] & 1 << p) != 0).ToList();
            if (hold.Count > 0 && left[p] > 0) Give(hold[rng.Next(hold.Count)], p);
        }
        while (todo.Count > 0)
        {
            // Place the card with the fewest possible owners next.
            var best = -1; var bestCount = int.MaxValue; var ties = 0;
            for (var i = 0; i < todo.Count; i++)
            {
                var n = 0;
                for (var o = 0; o < Owners; o++) if (left[o] > 0 && (allowed[todo[i]] & 1 << o) != 0) n++;
                if (n == 0) return null;
                if (n < bestCount) { bestCount = n; best = i; ties = 1; }
                else if (n == bestCount && rng.Next(++ties) == 0) best = i;
            }
            var card = todo[best];
            double total = 0;
            for (var o = 0; o < Owners; o++) if ((allowed[card] & 1 << o) != 0) total += left[o] * Weight(h, o, card);
            var roll = rng.NextDouble() * total;
            var owner = -1;
            for (var o = 0; o < Owners; o++)
            {
                if (left[o] == 0 || (allowed[card] & 1 << o) == 0) continue;
                owner = o;
                if ((roll -= left[o] * Weight(h, o, card)) < 0) break;
            }
            Give(card, owner);
        }
        return piles;

        void Give(Card c, int owner) { piles[owner].Add(c); left[owner]--; todo.Remove(c); }
    }

    /// <summary>How likely an owner is to have a card: pickers have trump and bury fail points, players who passed lack top trump.</summary>
    private static double Weight(Hand h, int owner, Card c)
    {
        if (owner == BuriedPile) return c.IsTrump ? 0.08 : c.Points >= 10 ? 2 : 1;
        if (owner == UnderPlayed) return c.Rank >= Rank.Jack ? 0.2 : 1;
        if (owner == h.Picker)
        {
            // Going alone or recracking tells of a much stronger hand than picking does.
            var strong = (h.DeclaredAlone ? 1 : 0) + (h.Cracks.Contains(owner) ? 1 : 0);
            if (c.Rank >= Rank.Jack) return strong switch { 0 => 3, 1 => 8, _ => 16 };
            return c.IsTrump ? strong == 0 ? 1.8 : 3 : strong == 0 ? 0.5 : 0.2;
        }
        if (owner == BlindPile) return 1;
        if (h.Cracks.Contains(owner)) return c.Rank >= Rank.Jack ? 1.8 : c.IsTrump ? 1.4 : 0.8;
        var position = (owner - h.Dealer - 1 + Hand.Players) % Hand.Players;
        return position < h.PassCount && c.Rank >= Rank.Jack ? 0.65 : 1;
    }

    private static List<Card>[] AnyDeal(List<Card> unknown, int[] capacity, Random rng)
    {
        var cards = unknown.ToArray();
        rng.Shuffle(cards);
        var piles = NewPiles();
        var next = 0;
        for (var o = 0; o < Owners; o++) for (var i = 0; i < capacity[o]; i++) piles[o].Add(cards[next++]);
        return piles;
    }

    private static List<Card>[] NewPiles() => [.. Enumerable.Range(0, Owners).Select(_ => new List<Card>())];
}
