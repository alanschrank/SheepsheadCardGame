namespace Sheepshead.Core;

/// <summary>Suits, strongest first for queens and jacks. Diamonds doubles as the name of the trump group.</summary>
public enum Suit { Clubs, Spades, Hearts, Diamonds }

/// <summary>Ranks in the order they beat each other within a fail suit; jacks and queens are always trump.</summary>
public enum Rank { Seven, Eight, Nine, King, Ten, Ace, Jack, Queen }

public readonly record struct Card(Suit Suit, Rank Rank)
{
    public static readonly Card JackOfDiamonds = new(Suit.Diamonds, Rank.Jack);

    /// <summary>The 32 cards, positioned so that Deck[i].Index == i.</summary>
    public static readonly IReadOnlyList<Card> Deck =
        [.. from s in Enum.GetValues<Suit>() from r in Enum.GetValues<Rank>() select new Card(s, r)];

    public int Index => (int)Suit * 8 + (int)Rank;
    public uint Bit => 1u << Index;
    public bool IsTrump => Rank >= Rank.Jack || Suit == Suit.Diamonds;

    /// <summary>The group that must be followed: a fail suit, or Diamonds for every trump.</summary>
    public Suit Group => IsTrump ? Suit.Diamonds : Suit;

    public int Points => Rank switch
    {
        Rank.Ace => 11, Rank.Ten => 10, Rank.King => 4, Rank.Queen => 3, Rank.Jack => 2, _ => 0,
    };

    /// <summary>Trick-taking strength. Comparable within a group; every trump exceeds every fail card.</summary>
    public int Power => Rank switch
    {
        Rank.Queen => 110 - (int)Suit,
        Rank.Jack => 100 - (int)Suit,
        _ => Suit == Suit.Diamonds ? 50 + (int)Rank : (int)Rank,
    };

    public string RankText => Rank switch
    {
        Rank.Ace => "A", Rank.King => "K", Rank.Queen => "Q", Rank.Jack => "J", Rank.Ten => "10",
        Rank.Nine => "9", Rank.Eight => "8", _ => "7",
    };

    public string SuitText => Suit switch { Suit.Clubs => "♣", Suit.Spades => "♠", Suit.Hearts => "♥", _ => "♦" };
    public string Name => $"{Rank.ToString().ToLowerInvariant()} of {Suit.ToString().ToLowerInvariant()}";
    public override string ToString() => RankText + SuitText;

    /// <summary>Order for showing a hand: trump from the top, then the fail suits.</summary>
    public static IEnumerable<Card> Sort(IEnumerable<Card> cards) =>
        cards.OrderByDescending(c => c.IsTrump).ThenBy(c => c.IsTrump ? 0 : (int)c.Suit).ThenByDescending(c => c.Power);
}
