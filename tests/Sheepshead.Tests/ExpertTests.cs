using Sheepshead.Core;
using Xunit.Abstractions;

namespace Sheepshead.Tests;

public class ExpertTests(ITestOutputHelper output)
{
    [Fact]
    public void Expert_beats_casual()
    {
        const int hands = 1000;
        var gains = new double[hands];
        // The same deals with one seat Expert and then Casual. The match tool measures Expert against Strong, which takes far more hands.
        Parallel.For(0, hands, n => gains[n] = Score(Skill.Expert, n) - Score(Skill.Casual, n));
        output.WriteLine($"expert gains {gains.Average():+0.000;-0.000} points a hand over casual");
        Assert.True(gains.Average() > 0.1, $"Expert gained {gains.Average()}");

        static int Score(Skill skill, int n)
        {
            var h = Hand.Deal(new RuleSet { Partner = (PartnerMethod)(n % 2) }, n / 10 % 5, new Random(n));
            var seat = n / 2 % 5;
            var ais = Enumerable.Range(0, 5).Select(s => new Ai(s == seat ? skill : Skill.Casual, new Random(n * 7 + s)) { Search = new() { Deals = 150 } }).ToArray();
            while (h.Phase != Phase.Done) ais[h.Turn].Act(h);
            return h.Result!.Scores[seat];
        }
    }

    [Fact]
    public void The_answer_does_not_depend_on_threads()
    {
        for (var n = 0; n < 15; n++)
        {
            var h = Hand.Deal(new RuleSet(), n % 5, new Random(n));
            var driver = new Ai(Skill.Casual, new Random(n));
            while (h.Phase != Phase.Playing) driver.Act(h);
            for (var i = 0; i < n; i++) driver.Act(h);
            Card Play(int threads) => new Ai(Skill.Expert, new Random(5)) { Search = new() { Deals = 100, Threads = threads } }.ChoosePlay(h);
            Assert.Equal(Play(1), Play(8));
        }
    }

    /// <summary>With a time limit it plays whole legal games, under every rule, and keeps to the time.</summary>
    [Fact]
    public void Expert_keeps_to_its_time()
    {
        var slowest = TimeSpan.Zero;
        for (var n = 0; n < 8; n++)
        {
            var h = Hand.Deal(new RuleSet { Partner = (PartnerMethod)(n % 2), NoPick = (NoPickRule)(n % 4), Crack = CrackRule.AnyOpponent, Blitz = (BlitzPairs)15 }, n % 5, new Random(n));
            var ai = new Ai(Skill.Expert, new Random(n)) { Search = new() { Think = TimeSpan.FromMilliseconds(30), Deals = int.MaxValue, Threads = 4 } };
            while (h.Phase != Phase.Done)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                ai.Act(h);
                if (watch.Elapsed > slowest) slowest = watch.Elapsed;
            }
        }
        output.WriteLine($"slowest decision {slowest.TotalMilliseconds:0} ms");
        Assert.True(slowest < TimeSpan.FromSeconds(3)); // generous: the test computer may be busy
    }
}

public class EndgameTests(ITestOutputHelper output)
{
    /// <summary>The fast search must agree with trying every line of play through the real rules.</summary>
    [Fact]
    public void Exact_endings_match_trying_everything()
    {
        int alone = 0, facedown = 0, waiting = 0, midTrick = 0;
        Parallel.For(0, 6000, n =>
        {
            var rng = new Random(n);
            var h = Hand.Deal(new RuleSet { Partner = (PartnerMethod)(n % 2), CallUp = n % 4 < 2, DoubleOnTheBump = n % 3 > 0 }, rng.Next(5), rng);
            h.Pick();
            h.Bury(h.Hands[h.Turn][0], h.Hands[h.Turn][rng.Next(1, 8)]);
            var calls = h.CallOptions();
            var under = calls.Where(c => c.Under is not null).ToList();
            h.Call(under.Count > 0 ? under[rng.Next(under.Count)] : calls[rng.Next(calls.Count)]);
            // Two cards each, and up to four of them already on the table.
            var plays = 20 + rng.Next(5);
            for (var i = 0; i < plays; i++) { var l = h.LegalPlays(); h.PlayCard(l[rng.Next(l.Count)]); }
            if (h.PartnerSeat is null) Interlocked.Increment(ref alone);
            if (h.Under is { } u && h.Hands[h.Picker!.Value].Contains(u)) Interlocked.Increment(ref facedown);
            if (h.CalledSuit is not null && !h.CalledSuitLed) Interlocked.Increment(ref waiting);
            if (plays > 20) Interlocked.Increment(ref midTrick);
            for (var me = 0; me < 5; me++) Assert.Equal(Everything(h, me), Endgame.Solve(h, me), 9);
        });
        output.WriteLine($"alone {alone}, face-down card left {facedown}, called suit not led {waiting}, in mid trick {midTrick}");
        Assert.True(alone > 50 && facedown > 50 && waiting > 50 && midTrick > 50);
    }

    private static double Everything(Hand h, int me)
    {
        if (h.Phase == Phase.Done) return Ai.Value(h, me, true);
        bool Picks(int s) => s == h.Picker || s == h.PartnerSeat;
        var values = h.LegalPlays().Select(c => { var t = h.Clone(); t.PlayCard(c); return Everything(t, me); });
        return Picks(h.Turn) == Picks(me) ? values.Max() : values.Min();
    }
}
