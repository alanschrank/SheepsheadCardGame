using Sheepshead.Core;
using Xunit.Abstractions;

namespace Sheepshead.Tests;

// Separate classes, because xUnit runs classes at the same time but the tests within one in sequence.
public class RandomGameTests
{
    private const BlitzPairs AllBlitzes = (BlitzPairs)15;

    public static TheoryData<PartnerMethod, NoPickRule, bool, bool> AllRules()
    {
        var data = new TheoryData<PartnerMethod, NoPickRule, bool, bool>();
        foreach (var p in Enum.GetValues<PartnerMethod>())
            foreach (var n in Enum.GetValues<NoPickRule>())
                foreach (var callUp in new[] { true, false })
                    foreach (var bump in new[] { true, false }) data.Add(p, n, callUp, bump);
        return data;
    }

    /// <summary>Plays random legal moves, which reach odd corners that sensible play does not.</summary>
    [Theory, MemberData(nameof(AllRules))]
    public void Random_games_obey_the_rules(PartnerMethod partner, NoPickRule noPick, bool callUp, bool bump)
    {
        var rules = new RuleSet { Partner = partner, NoPick = noPick, CallUp = callUp, UnderFaceUp = callUp, DoubleOnTheBump = bump, Crack = callUp ? CrackRule.AnyOpponent : CrackRule.AfterPicker, Blitz = AllBlitzes, BlitzWhenPassing = bump };
        var rng = new Random(11);
        for (var n = 0; n < 1500; n++)
        {
            var h = Hand.Deal(rules, rng.Next(5), rng);
            while (h.Phase != Phase.Done)
                switch (h.Phase)
                {
                    case Phase.Picking: if (h.MustPick || rng.Next(5) == 0) h.Pick(rng.Next(2) == 0 ? h.AvailableBlitzes() : 0); else h.Pass(h.CanBlitzWhenPassing && rng.Next(2) == 0 ? h.AvailableBlitzes() : 0); break;
                    case Phase.Burying: var c = h.Hands[h.Turn]; h.Bury(c[0], c[rng.Next(1, 8)]); break;
                    case Phase.Calling: var o = h.CallOptions(); h.Call(o[rng.Next(o.Count)]); break;
                    case Phase.Cracking: h.Respond(h.CanCrack && rng.Next(2) == 0, rng.Next(2) == 0 ? h.AvailableBlitzes() : 0); break;
                    default: var l = h.LegalPlays(); h.PlayCard(l[rng.Next(l.Count)]); break;
                }
            var r = h.Result!;
            Assert.Equal(0, r.Scores.Sum());
            if (r.Redeal) continue;
            var all = h.Tricks.SelectMany(t => t.Plays.Select(p => p.Card)).Concat(h.IsLeaster ? h.Blind : h.Buried).ToList();
            Assert.Equal(32, all.Distinct().Count());
            Assert.Equal(6, h.TrickWinners.Count);
            if (h.IsLeaster) continue;

            if (h.CalledSuit is not null)
            {
                Assert.NotNull(h.PartnerSeat);
                // The called card may only appear on its own suit, or be forced out on the last trick.
                var at = h.Tricks.FindIndex(t => t.Plays.Any(p => p.Card == h.PartnerCard));
                Assert.True(h.GroupOf(h.Tricks[at].Plays[0]) == h.CalledSuit || at == 5);
            }
            for (var i = 0; i < h.Cracks.Count; i++)
                Assert.Equal(i == 1, h.Cracks[i] == h.Picker || h.Cracks[i] == h.PartnerSeat);
            Assert.Equal(1 << h.Cracks.Count + h.Blitzes.Sum(b => System.Numerics.BitOperations.PopCount((uint)b)), h.Multiplier);
            var perPoint = (h.PartnerSeat is null ? 4 : 2) * h.Multiplier;
            Assert.Equal(r.PickerPoints > 60, r.Scores[h.Picker!.Value] > 0);
            Assert.Equal(0, r.Scores[h.Picker.Value] % perPoint);
            if (r.Scores[h.Picker.Value] < 0 && bump) Assert.Equal(0, r.Scores[h.Picker.Value] % (2 * perPoint));
        }
    }
}

public class FairnessTests
{
    /// <summary>Swapping the hidden cards for others that fit what a seat has seen must not change its decision.</summary>
    [Theory]
    [InlineData(PartnerMethod.CalledAce, Skill.Casual)]
    [InlineData(PartnerMethod.CalledAce, Skill.Strong)]
    [InlineData(PartnerMethod.JackOfDiamonds, Skill.Casual)]
    [InlineData(PartnerMethod.JackOfDiamonds, Skill.Strong)]
    [InlineData(PartnerMethod.CalledAce, Skill.Expert)]
    [InlineData(PartnerMethod.JackOfDiamonds, Skill.Expert)]
    public void Computer_players_do_not_use_hidden_cards(PartnerMethod partner, Skill skill)
    {
        var rng = new Random(5);
        var driver = new Ai(Skill.Casual, rng);
        for (var n = 0; n < (skill == Skill.Casual ? 400 : 25); n++)
        {
            var h = Hand.Deal(new RuleSet { Partner = partner, CallUp = n % 2 == 0, UnderFaceUp = n % 2 == 0, Crack = CrackRule.AnyOpponent, Blitz = (BlitzPairs)15, BlitzWhenPassing = n % 3 != 0 }, rng.Next(5), rng);
            while (h.Phase != Phase.Done)
            {
                var other = Sampler.Sample(h, h.Turn, rng);
                Assert.Equal(Decide(h), Decide(other));
                // Crack at random, so that later levels are covered too.
                if (h.Phase == Phase.Cracking) h.Respond(h.CanCrack && rng.Next(2) == 0, rng.Next(2) == 0 ? h.AvailableBlitzes() : 0);
                else if (h.CanBlitzWhenPassing && !Heuristics.ShouldPick(h, h.Turn)) h.Pass(h.AvailableBlitzes());
                else driver.Act(h);
            }
        }
        string Decide(Hand h)
        {
            var ai = new Ai(skill, new Random(77)) { Samples = 8, Search = new() { Deals = 40 } };
            return h.Phase switch
            {
                Phase.Picking => ai.ShouldPick(h) + ai.ChoosePickBlitz(h).ToString() + Ai.ChoosePassBlitz(h),
                Phase.Cracking => ai.ChooseCrack(h).ToString(),
                Phase.Burying => ai.ChooseBury(h).ToString(),
                _ => ai.ChoosePlay(h).ToString(),
            };
        }
    }
}

public class StrengthTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(PartnerMethod.CalledAce)]
    [InlineData(PartnerMethod.JackOfDiamonds)]
    public void Strong_beats_casual(PartnerMethod partner)
    {
        const int hands = 1500;
        var totals = new int[hands, 5];
        int picks = 0, wins = 0, leasters = 0, alone = 0;
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, hands, n =>
        {
            var rng = new Random(1000 + n);
            // One strong player, moving around the table, against four casual ones.
            var strong = n % 5;
            var ais = Enumerable.Range(0, 5).Select(i => new Ai(i == strong ? Skill.Strong : Skill.Casual, rng)).ToArray();
            var h = Hand.Deal(new RuleSet { Partner = partner }, (n / 5) % 5, rng);
            while (h.Phase != Phase.Done) ais[h.Turn].Act(h);
            for (var s = 0; s < 5; s++) totals[n, (s - strong + 5) % 5] = h.Result!.Scores[s];
            if (h.IsLeaster) { Interlocked.Increment(ref leasters); return; }
            Interlocked.Increment(ref picks);
            if (h.Result!.PickerPoints > 60) Interlocked.Increment(ref wins);
            if (h.DeclaredAlone) Interlocked.Increment(ref alone);
        });
        var mean = Enumerable.Range(0, hands).Average(n => totals[n, 0]);
        output.WriteLine($"{partner}: strong averages {mean:+0.000;-0.000} per hand; picked {picks}, picker won {wins * 100 / picks}%, alone {alone}, leasters {leasters}; {watch.ElapsedMilliseconds} ms");
        Assert.True(mean > 0.05, $"Strong player averaged {mean}");
        Assert.InRange(leasters, 1, hands / 3); // rare: most tables hold a hand worth picking
        Assert.InRange(wins * 100 / picks, 50, 85);
    }
}

public class DoublingTests(ITestOutputHelper output)
{
    /// <summary>Computer players should double when they are ahead, not at random.</summary>
    [Theory]
    [InlineData(PartnerMethod.CalledAce, Skill.Strong, 2500)]
    [InlineData(PartnerMethod.JackOfDiamonds, Skill.Strong, 2500)]
    [InlineData(PartnerMethod.CalledAce, Skill.Casual, 20000)]
    [InlineData(PartnerMethod.JackOfDiamonds, Skill.Casual, 20000)]
    public void Computer_players_gain_by_cracking_and_blitzing(PartnerMethod partner, Skill skill, int hands)
    {
        var rules = new RuleSet { Partner = partner, Crack = CrackRule.AfterPicker, Blitz = (BlitzPairs)15 };
        var count = new int[4];
        var gain = new double[4]; // crack, recrack, re-recrack, blitz: points per stake for whoever doubled
        var gate = new object();
        Parallel.For(0, hands, n =>
        {
            var rng = new Random(n);
            var ai = new Ai(skill, rng) { Samples = 30 };
            var h = Hand.Deal(rules, n % 5, rng);
            while (h.Phase != Phase.Done) ai.Act(h);
            lock (gate)
            {
                double Stake(int s) => h.Result!.Scores[s] / (double)h.Multiplier;
                for (var i = 0; i < h.Cracks.Count; i++) { count[i]++; gain[i] += Stake(h.Cracks[i]); }
                for (var s = 0; s < 5; s++) if (h.Blitzes[s] != 0) { count[3]++; gain[3] += Stake(s); }
            }
        });
        string[] names = ["crack", "recrack", "re-recrack", "blitz"];
        output.WriteLine($"{partner} {skill}, {hands} hands: " + string.Join(", ", names.Select((x, i) => $"{x} {count[i]} ({gain[i] / Math.Max(1, count[i]):+0.00;-0.00})")));
        Assert.True(count[0] > hands / 100, "Cracks are too rare.");
        Assert.True(gain[0] > 0, "Cracking loses points.");
        Assert.True(gain[1] > 0, "Recracking loses points.");
        Assert.True(gain[3] > 0, "Blitzing loses points.");
    }
}
