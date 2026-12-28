using Sheepshead.Core;

namespace Sheepshead.Tests;

public sealed class HistoryTests : IDisposable
{
    private readonly string folder = Path.Combine(Path.GetTempPath(), "sheepshead-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(folder, "history.jsonl");
    public void Dispose() { if (Directory.Exists(folder)) Directory.Delete(folder, true); }

    private static readonly DateTime When = new(2026, 12, 28, 20, 15, 0);

    private static Hand Played(PartnerMethod method, int seed)
    {
        var rng = new Random(seed);
        var h = Hand.Deal(new RuleSet { Partner = method }, seed % 5, rng);
        while (h.Phase != Phase.Done) new Ai(Skill.Casual, rng).Act(h);
        return h;
    }

    [Fact]
    public void Results_survive_a_restart_with_totals_that_add_up()
    {
        var history = new GameHistory(FilePath);
        for (var i = 0; i < 40; i++) history.Add(HandRecord.From(Played(i % 2 == 0 ? PartnerMethod.CalledAce : PartnerMethod.JackOfDiamonds, i), When));

        var again = new GameHistory(FilePath);
        Assert.Equal(40, again.Records.Count);
        for (var i = 0; i < 40; i++)
        {
            var (a, b) = (history.Records[i], again.Records[i]);
            Assert.Equal((a.Played, a.Game, a.Picker, a.Partner, a.PickerPoints, a.Multiplier), (b.Played, b.Game, b.Picker, b.Partner, b.PickerPoints, b.Multiplier));
            Assert.Equal(a.Scores, b.Scores);
        }
        var totals = Enumerable.Range(0, 5).Select(again.Totals).ToList();
        Assert.Equal(0, totals.Sum(t => t.Points));
        Assert.Equal(again.Records.Count(r => r.Picker is not null), totals.Sum(t => t.Picked));
        Assert.All(totals, t => Assert.Equal(40, t.Wins + t.Losses));
        Assert.All(totals, t => Assert.Equal(again.Records.Count(r => r.Picker == totals.IndexOf(t) && r.Scores[totals.IndexOf(t)] < 0), t.PickedLost));
        Assert.Equal(25, SeatTotals.Percent(1, 4));
        Assert.Null(SeatTotals.Percent(0, 0));
    }

    [Fact]
    public void Cracks_blitzes_and_achievements_are_kept()
    {
        var history = new GameHistory(FilePath);
        var hands = new List<Hand>();
        var rng = new Random(8);
        for (var n = 0; n < 3000; n++)
        {
            // Random play, so that no tricker happens to both sides.
            var h = Hand.Deal(new RuleSet { DoubleOnTheBump = n % 2 == 0, Crack = CrackRule.AnyOpponent, Blitz = (BlitzPairs)15 }, n % 5, rng, 1 << n % 3);
            if (rng.Next(2) == 0) h.Pass();
            h.Pick(h.AvailableBlitzes());
            h.Bury(h.Hands[h.Turn][0], h.Hands[h.Turn][1]);
            var calls = h.CallOptions();
            h.Call(calls[rng.Next(calls.Count)]);
            while (h.Phase == Phase.Cracking) h.Respond(h.CanCrack && rng.Next(3) == 0, h.AvailableBlitzes());
            while (h.Phase != Phase.Done) h.PlayCard(n % 3 == 0 ? h.LegalPlays()[0] : Heuristics.ChoosePlay(h));
            hands.Add(h);
        }
        foreach (var h in hands.Take(300)) history.Add(HandRecord.From(h, When));
        foreach (var (h, r) in hands.Zip(new GameHistory(FilePath).Records))
        {
            Assert.Equal(h.Cracks, r.Cracks!);
            Assert.Equal(h.Blitzes, r.Blitzes!);
        }
        var seen = new HashSet<(Feat, bool)>();
        foreach (var h in hands)
        {
            var (r, result) = (HandRecord.From(h, When), h.Result!);
            var expected = result.PickerTricks is 0 or 6 ? Feat.NoTricker : result.PickerPoints is <= 30 or > 90 ? Feat.NoSchneider : Feat.None;
            Assert.Equal(expected, r.Feat);
            seen.Add((r.Feat, r.PickerWon));
        }
        Assert.Equal(6, seen.Count); // each outcome, for each side
    }

    [Fact]
    public void Results_saved_by_the_first_version_still_load()
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(FilePath, "{\"Played\":\"2026-12-28T13:58:00-05:00\",\"Game\":\"CalledAce\",\"Picker\":3,\"Partner\":null,\"PickerPoints\":120,\"Multiplier\":1,\"Scores\":[-3,-3,-3,12,-3]}\n");
        var r = Assert.Single(new GameHistory(FilePath).Records);
        Assert.Equal((Feat.NoTricker, true), (r.Feat, r.PickerWon));
        Assert.Null(r.Cracks);
    }

    [Fact]
    public void A_damaged_line_costs_only_itself()
    {
        var history = new GameHistory(FilePath);
        history.Add(HandRecord.From(Played(PartnerMethod.CalledAce, 1), When));
        File.AppendAllText(FilePath, "{\"Played\":\"2026-\n{\"Scores\":[1]}\nnull\n");
        history.Add(HandRecord.From(Played(PartnerMethod.CalledAce, 2), When));
        Assert.Equal(2, new GameHistory(FilePath).Records.Count);
    }

    [Fact]
    public void Clearing_removes_everything()
    {
        var history = new GameHistory(FilePath);
        history.Add(HandRecord.From(Played(PartnerMethod.CalledAce, 1), When));
        history.Clear();
        Assert.Empty(history.Records);
        Assert.Empty(new GameHistory(FilePath).Records);
        history.Clear(); // nothing left to clear is fine
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_losing_picker_and_partner_pay_double_by_default(bool alone)
    {
        // Find a lost hand, then replay it without the rule: the scores must be exactly half.
        Assert.True(new RuleSet().DoubleOnTheBump);
        for (var seed = 0; ; seed++)
        {
            var on = Play(new RuleSet(), seed);
            if (on.Result!.Scores[on.Picker!.Value] > 0) continue;
            var off = Play(new RuleSet { DoubleOnTheBump = false }, seed);
            Assert.Equal(off.Result!.Scores.Select(s => 2 * s), on.Result.Scores);
            Assert.Equal(alone, on.PartnerSeat is null);
            Assert.Equal(alone ? 4 : 2, on.Result.Scores[on.Picker.Value] / -on.Result.Scores.Max());
            return;
        }

        Hand Play(RuleSet rules, int seed)
        {
            var rng = new Random(seed);
            var h = Hand.Deal(rules, 0, rng);
            h.Pick();
            h.Bury(h.Hands[h.Turn][0], h.Hands[h.Turn][1]);
            h.Call(h.CallOptions().First(o => o.Alone == alone));
            while (h.Phase != Phase.Done) h.PlayCard(h.LegalPlays()[0]);
            return h;
        }
    }
}
