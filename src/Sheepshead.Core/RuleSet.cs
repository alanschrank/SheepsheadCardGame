namespace Sheepshead.Core;

public enum PartnerMethod { CalledAce, JackOfDiamonds }

/// <summary>What happens when all five players pass.</summary>
public enum NoPickRule { Leaster, Doubler, Redeal, DealerMustPick }

/// <summary>What passed hands do to the stakes with <see cref="NoPickRule.Doubler"/>: each doubles the next hand again,
/// the next hand is doubled just once, or each makes one more hand count double.</summary>
public enum PassedHandRule { EachDoubles, Once, OneHandEach }

/// <summary>Who may make the first crack. Recracks and re-recracks follow whenever cracking is on.</summary>
public enum CrackRule { Off, AfterPicker, AnyOpponent }

/// <summary>Pairs that may be shown to double the hand.</summary>
[Flags]
public enum BlitzPairs { None = 0, BlackQueens = 1, RedQueens = 2, BlackJacks = 4, RedJacks = 8 }

public static class Blitz
{
    public static readonly IReadOnlyList<BlitzPairs> Pairs = [BlitzPairs.BlackQueens, BlitzPairs.RedQueens, BlitzPairs.BlackJacks, BlitzPairs.RedJacks];

    /// <summary>The two cards of a single pair.</summary>
    public static Card[] Cards(BlitzPairs pair)
    {
        var rank = pair is BlitzPairs.BlackQueens or BlitzPairs.RedQueens ? Rank.Queen : Rank.Jack;
        return pair is BlitzPairs.BlackQueens or BlitzPairs.BlackJacks
            ? [new(Suit.Clubs, rank), new(Suit.Spades, rank)] : [new(Suit.Hearts, rank), new(Suit.Diamonds, rank)];
    }

    /// <summary>The pair a card belongs to, or None.</summary>
    public static BlitzPairs PairOf(Card c) => c.Rank switch
    {
        Rank.Queen => c.Suit <= Suit.Spades ? BlitzPairs.BlackQueens : BlitzPairs.RedQueens,
        Rank.Jack => c.Suit <= Suit.Spades ? BlitzPairs.BlackJacks : BlitzPairs.RedJacks,
        _ => BlitzPairs.None,
    };

    public static string Name(BlitzPairs pairs) =>
        string.Join(" and ", Pairs.Where(p => pairs.HasFlag(p)).Select(p => p switch
        {
            BlitzPairs.BlackQueens => "black queens", BlitzPairs.RedQueens => "red queens",
            BlitzPairs.BlackJacks => "black jacks", _ => "red jacks",
        }));
}

public sealed record RuleSet
{
    public PartnerMethod Partner { get; init; } = PartnerMethod.CalledAce;
    public NoPickRule NoPick { get; init; } = NoPickRule.Leaster;
    public PassedHandRule PassedHands { get; init; }

    /// <summary>Jack of diamonds only: a picker holding it calls the next jack instead of playing alone.</summary>
    public bool CallUp { get; init; } = true;

    /// <summary>The picker may choose to play without a partner.</summary>
    public bool AllowAlone { get; init; } = true;

    /// <summary>Called ace only: the card that stands in for the called suit is turned up when it is played.</summary>
    public bool UnderFaceUp { get; init; }

    /// <summary>A losing picker and partner pay double.</summary>
    public bool DoubleOnTheBump { get; init; } = true;

    /// <summary>The hand is dealt again at once if a player gets no trump and no points.</summary>
    public bool RedealWorthless { get; init; }

    /// <summary>Opponents may double the hand, the picker's side may double back, and opponents once more.</summary>
    public CrackRule Crack { get; init; }

    /// <summary>Pairs that may be blitzed: by the picker when picking, by others on their turn to crack.</summary>
    public BlitzPairs Blitz { get; init; }

    /// <summary>A player who passes instead of picking may blitz as well. It says nothing about which side they will be on.</summary>
    public bool BlitzWhenPassing { get; init; }
}
