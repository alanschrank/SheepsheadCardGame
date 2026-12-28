using Sheepshead.Core;

namespace Sheepshead.Tests;

public sealed class RecentDealsTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "sheepshead-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(folder, "deals.json");
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    private static readonly DateTime When = new(2026, 12, 28, 20, 15, 0);

    private static Hand Finish(Hand h, int seed)
    {
        var ai = new Ai(Skill.Casual, new Random(seed));
        while (h.Phase != Phase.Done) ai.Act(h);
        return h;
    }

    [Fact]
    public void A_saved_deal_comes_back_with_the_same_cards_and_rules()
    {
        var recent = new RecentDeals(FilePath, 15);
        var rules = new RuleSet { Partner = PartnerMethod.JackOfDiamonds, Crack = CrackRule.AnyOpponent, Blitz = BlitzPairs.BlackQueens | BlitzPairs.RedJacks };
        var starts = new List<Hand>();
        for (var i = 0; i < 10; i++)
        {
            var h = Hand.Deal(rules, i % 5, new Random(i), 1 << i % 3);
            starts.Add(h.Clone());
            recent.Add(SavedDeal.From(Finish(h, i), When));
        }
        foreach (var (start, saved, i) in starts.Zip(new RecentDeals(FilePath, 15).Deals, Enumerable.Range(0, 10)))
        {
            var again = saved.Deal();
            Assert.Equal((start.Dealer, start.Turn, start.Multiplier, Phase.Picking), (again.Dealer, again.Turn, again.Multiplier, again.Phase));
            Assert.Equal(start.Rules, again.Rules);
            Assert.Equal(start.Blind, again.Blind);
            for (var s = 0; s < 5; s++) Assert.Equal(start.Hands[s], again.Hands[s]);
            // The same decisions lead to the same result.
            Assert.Equal(saved.Result.Scores, Finish(again, i).Result!.Scores);
        }
    }

    [Fact]
    public void Only_the_last_deals_are_kept()
    {
        var recent = new RecentDeals(FilePath, 3);
        for (var i = 0; i < 5; i++) recent.Add(SavedDeal.From(Finish(Hand.Deal(new RuleSet(), 0, new Random(i)), i), When.AddMinutes(i)));
        Assert.Equal([2, 3, 4], recent.Deals.Select(d => (d.Result.Played - When).Minutes));
        recent.SetLimit(1);
        Assert.Equal(4, (Assert.Single(new RecentDeals(FilePath, 15).Deals).Result.Played - When).Minutes);
        recent.SetLimit(0);
        recent.Add(recent.Deals.FirstOrDefault() ?? SavedDeal.From(Finish(Hand.Deal(new RuleSet(), 0, new Random(9)), 9), When));
        Assert.Empty(new RecentDeals(FilePath, 15).Deals);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[null, {\"Dealer\": 1}]")]
    public void A_damaged_file_starts_over(string text)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, text);
        var recent = new RecentDeals(FilePath, 15);
        Assert.Empty(recent.Deals);
        recent.Add(SavedDeal.From(Finish(Hand.Deal(new RuleSet(), 0, new Random(1)), 1), When));
        Assert.Single(new RecentDeals(FilePath, 15).Deals);
    }
}
