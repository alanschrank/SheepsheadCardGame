namespace Sheepshead.Core;

/// <summary>Running scores across hands: whose deal it is, doublers, and totals.</summary>
public sealed class Table(Random rng)
{
    public int Dealer { get; private set; } = rng.Next(Hand.Players);
    public int[] Scores { get; } = new int[Hand.Players];
    public int HandNumber { get; private set; } = 1;

    /// <summary>Passed hands whose doubling is still to come.</summary>
    public int Doublers { get; private set; }
    public Hand? LastFinished { get; private set; }

    public Hand Deal(RuleSet rules) => Hand.Deal(rules, Dealer, rng, NextStake(rules));

    /// <summary>What the next hand counts.</summary>
    public int NextStake(RuleSet rules) => 1 << (rules.PassedHands == PassedHandRule.EachDoubles ? Doublers : Math.Min(Doublers, 1));

    /// <summary>Records a finished hand. After a redeal the same player deals again.</summary>
    public void Record(Hand hand)
    {
        var result = hand.Result ?? throw new InvalidOperationException("The hand is not finished.");
        if (result.Redeal)
        {
            if (hand.Rules.NoPick == NoPickRule.Doubler) Doublers = Math.Min(Doublers + 1, hand.Rules.PassedHands == PassedHandRule.Once ? 1 : 5);
            return;
        }
        for (var i = 0; i < Hand.Players; i++) Scores[i] += result.Scores[i];
        Doublers = hand.Rules.PassedHands == PassedHandRule.OneHandEach ? Math.Max(Doublers - 1, 0) : 0;
        HandNumber++;
        Dealer = (Dealer + 1) % Hand.Players;
        LastFinished = hand;
    }
}
