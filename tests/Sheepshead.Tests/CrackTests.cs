using Sheepshead.Core;
using static Sheepshead.Tests.HandTests;

namespace Sheepshead.Tests;

public class CrackTests
{
    private static readonly RuleSet Rules = new() { Crack = CrackRule.AfterPicker };

    /// <summary>Dealer is seat 4. Seat 1 picks after seat 0 passed and calls the ace of spades, held by seat 2.</summary>
    private static Hand Called(RuleSet rules, BlitzPairs blitz = BlitzPairs.None)
    {
        var h = Hand.FromCards(rules, 4,
            [Cs("KS 7C 8C 9C 10C KC"), Cs("QC QS JC JS 9S 7D"), Cs("AS 10S 8S AC 8D 9H"), Cs("QH QD KD 10D AH KH"), Cs("JH JD AD 9D 10H 7S")], Cs("7H 8H"));
        h.Pass();
        h.Pick(blitz);
        h.Bury(C("7H"), C("8H"));
        h.Call(new CallOption(C("AS")));
        return h;
    }

    [Fact]
    public void Each_level_doubles_and_alternates_sides()
    {
        var h = Called(Rules);
        Assert.Equal((Phase.Cracking, 3, 1), (h.Phase, h.Turn, h.Multiplier)); // the partner in seat 2 is not asked
        h.Respond(true);
        Assert.Equal((1, 2), (h.Turn, h.Multiplier)); // picker first
        h.Respond(false);
        Assert.Equal(2, h.Turn); // then the partner
        Assert.False(h.PartnerRevealed);
        h.Respond(true);
        Assert.True(h.PartnerRevealed);
        Assert.Equal((3, 4), (h.Turn, h.Multiplier));
        h.Respond(false);
        Assert.Equal(4, h.Turn);
        h.Respond(false);
        Assert.Equal(0, h.Turn); // any opponent may re-recrack, also one who passed
        h.Respond(true);
        Assert.Equal((Phase.Playing, 0, 8), (h.Phase, h.Turn, h.Multiplier));
        Assert.Equal([3, 2, 0], h.Cracks);
        while (h.Phase != Phase.Done) h.PlayCard(h.LegalPlays()[0]);
        Assert.All(h.Result!.Scores, s => Assert.Equal(0, s % 8));
    }

    [Theory]
    [InlineData(CrackRule.AfterPicker, new[] { 3, 4 })]
    [InlineData(CrackRule.AnyOpponent, new[] { 3, 4, 0 })]
    [InlineData(CrackRule.Off, new int[0])]
    public void First_crack_is_offered_by_rule(CrackRule rule, int[] expected)
    {
        var h = Called(Rules with { Crack = rule });
        var asked = new List<int>();
        while (h.Phase == Phase.Cracking) { asked.Add(h.Turn); h.Respond(false); }
        Assert.Equal(expected, asked);
        Assert.Equal((Phase.Playing, 0, 1), (h.Phase, h.Turn, h.Multiplier));
    }

    [Fact]
    public void Blitz_needs_the_pair_and_the_rule_and_doubles_each_time()
    {
        var rules = Rules with { Blitz = BlitzPairs.BlackQueens | BlitzPairs.RedQueens };
        var h = Called(rules, BlitzPairs.BlackQueens);
        Assert.Equal(2, h.Multiplier);
        Assert.Equal(BlitzPairs.RedQueens, h.AvailableBlitzes());
        Assert.Throws<InvalidOperationException>(() => h.Respond(false, BlitzPairs.BlackQueens));
        h.Respond(true, BlitzPairs.RedQueens);
        Assert.Equal((1, 8), (h.Turn, h.Multiplier));
        Assert.Equal(BlitzPairs.None, h.AvailableBlitzes()); // already shown; black jacks are not allowed here
        Assert.Throws<InvalidOperationException>(() => Called(Rules, BlitzPairs.BlackQueens));
    }

    [Fact]
    public void Blitzing_works_without_cracking()
    {
        var h = Called(Rules with { Crack = CrackRule.Off, Blitz = BlitzPairs.RedJacks });
        Assert.Equal((Phase.Cracking, 4, false), (h.Phase, h.Turn, h.CanCrack)); // only seat 4 holds a pair
        h.Respond(false, BlitzPairs.RedJacks);
        Assert.Equal((Phase.Playing, 2), (h.Phase, h.Multiplier));
    }

    /// <summary>Dealer is seat 4. Seat 0 holds the black queens and the red jacks.</summary>
    private static Hand Passing(RuleSet rules) => Hand.FromCards(rules with { Blitz = (BlitzPairs)15 }, 4,
        [Cs("QC QS JH JD 9S 7D"), Cs("KS 7C 8C 9C 10C KC"), Cs("AS 10S 8S AC 8D 9H"), Cs("QH QD KD 10D AH KH"), Cs("JC JS AD 9D 10H 7S")], Cs("7H 8H"));

    [Fact]
    public void Blitzing_while_passing_needs_its_rule()
    {
        var off = Passing(Rules);
        Assert.False(new RuleSet().BlitzWhenPassing);
        Assert.False(off.CanBlitzWhenPassing);
        Assert.Throws<InvalidOperationException>(() => off.Pass(BlitzPairs.BlackQueens));
        var h = Passing(Rules with { BlitzWhenPassing = true });
        Assert.Throws<InvalidOperationException>(() => h.Pass(BlitzPairs.BlackJacks)); // held by seat 4
        h.Pass(BlitzPairs.BlackQueens);
        Assert.Equal((1, 2, 0, false), (h.Turn, h.Multiplier, h.KnownOpponents, h.CanBlitzWhenPassing));
        // Everyone else knows where those queens are, in the picking and in the leaster that follows.
        for (var n = 0; n < 50; n++) Assert.Contains(C("QC"), Sampler.Sample(h, 1, new Random(n)).Hands[0]);
        while (h.Phase == Phase.Picking) h.Pass();
        Assert.True(h.IsLeaster);
        for (var n = 0; n < 50; n++) Assert.Contains(C("QS"), Sampler.Sample(h, h.Turn == 0 ? 1 : h.Turn, new Random(n)).Hands[0]);
        while (h.Phase != Phase.Done) h.PlayCard(h.LegalPlays()[0]);
        Assert.All(h.Result!.Scores, s => Assert.Equal(0, s % 2));
    }

    [Theory]
    [InlineData(BlitzPairs.RedJacks, true)]
    [InlineData(BlitzPairs.BlackQueens, false)]
    public void A_partner_is_known_only_by_blitzing_with_the_partner_card(BlitzPairs pair, bool known)
    {
        var h = Passing(new RuleSet { Partner = PartnerMethod.JackOfDiamonds, BlitzWhenPassing = true });
        h.Pass(pair);
        h.Pass();
        h.Pass();
        h.Pick();
        h.Bury(C("7H"), C("8H"));
        h.Call(new CallOption(C("JD")));
        while (h.Phase == Phase.Cracking) h.Respond(false);
        Assert.Equal((0, known), (h.PartnerSeat, h.PartnerRevealed));
        Assert.Equal(known, h.Replay().PartnerRevealed);
    }
}
