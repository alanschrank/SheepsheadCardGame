using System.Reflection;
using Sheepshead.Core;

// Tunes the rules of thumb by hill climbing: one seat plays the changed style and the other four the present best, on the same deals.
// Usage: seconds=250 hands=60000 rounds=2 threads=20
var arg = args.Select(a => a.Split('=')).ToDictionary(a => a[0], a => a[1]);
int Number(string key, int otherwise) => arg.TryGetValue(key, out var v) ? int.Parse(v) : otherwise;
var seconds = Number("seconds", 250);
var hands = Number("hands", 60000);
var parallel = new ParallelOptions { MaxDegreeOfParallelism = Number("threads", 20) };
var fields = typeof(PlayStyle).GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.PropertyType == typeof(double)).ToArray();
var clock = System.Diagnostics.Stopwatch.StartNew();
var scale = fields.ToDictionary(f => f, f => Math.Max(Math.Abs((double)f.GetValue(PlayStyle.Casual)!) * 0.4, f.Name is "PickerTrust" or "OpponentTrust" ? 0.15 : f.Name is "LeadTrumpLater" ? 1.5 : 3));
foreach (var f in fields.Where(f => f.Name is "TrumpIn" or "Yield" or "LeadYield" or "OwnPoints" or "LeadOwnPoints" or "PartnerKeep" or "OpponentKeep" or "LeadKeep")) scale[f] = 0.3;

PlayStyle With(PlayStyle s, PropertyInfo f, double value) { var copy = s with { }; f.SetValue(copy, value); return copy; }

// Points a hand that one player gains by playing the new style among four of the old.
(double Mean, double Error) Gain(PlayStyle now, PlayStyle old, int count, int seed)
{
    var sums = new double[2];
    var gate = new object();
    Parallel.For(0, count / 500, parallel, block =>
    {
        double a = 0, b = 0;
        for (var i = 0; i < 500; i++)
        {
            var n = block * 500 + i;
            var rng = new Random(unchecked(seed * 1_000_003 + n));
            var start = Hand.Deal(new RuleSet { Partner = (PartnerMethod)(n % 2), DoubleOnTheBump = n % 4 < 3 }, rng.Next(5), rng);
            while (start.Phase == Phase.Picking) if (Heuristics.ShouldPick(start, start.Turn)) start.Pick(); else start.Pass();
            if (start.IsLeaster) continue;
            var plan = Heuristics.RankBuries(start)[0];
            start.Bury(plan.A, plan.B);
            start.Call(plan.Call);
            // Every seat takes a turn, against one game where all play the old style.
            var usual = Play(start.Clone(), -1);
            double d = 0;
            for (var seat = 0; seat < 5; seat++) d += Play(start.Clone(), seat)[seat] - usual[seat];
            d /= 5;
            a += d; b += d * d;
        }
        lock (gate) { sums[0] += a; sums[1] += b; }
    });
    var mean = sums[0] / count;
    return (mean, Math.Sqrt((sums[1] / count - mean * mean) / count));

    int[] Play(Hand h, int seat)
    {
        while (h.Phase != Phase.Done) h.PlayCard(Heuristics.ChoosePlay(h, h.Turn == seat ? now : old));
        return h.Result!.Scores;
    }
}

var best = PlayStyle.Casual;
var seed = 1;
for (var round = 0; round < Number("rounds", 4) && clock.Elapsed.TotalSeconds < seconds; round++)
{
    var rival = best; // everyone else plays the best of the last round
    foreach (var f in fields.OrderBy(_ => Random.Shared.Next()).ToList())
    {
        if (clock.Elapsed.TotalSeconds > seconds) break;
        var value = (double)f.GetValue(best)!;
        seed++;
        var present = ReferenceEquals(best, rival) ? (0, 0) : Gain(best, rival, hands, seed);
        var tries = new[] { value + scale[f], value - scale[f] }.Select(v => (Value: v, Gain: Gain(With(best, f, v), rival, hands, seed))).ToArray();
        var top = tries.MaxBy(t => t.Gain.Mean);
        // Only clear improvements count, or luck would wander off with the numbers.
        if (top.Gain.Mean > present.Item1 + 2 * Math.Max(top.Gain.Error * 0.5, 1e-9))
        {
            best = With(best, f, top.Value);
            Console.WriteLine($"{clock.Elapsed.TotalSeconds:0}s round {round} {f.Name} {value:0.###} -> {top.Value:0.###}: {present.Item1:+0.0000;-0.0000} to {top.Gain.Mean:+0.0000;-0.0000} +/- {top.Gain.Error:0.0000}");
        }
        else scale[f] *= 0.6;
    }
}
var final = Gain(best, PlayStyle.Casual, hands * 4, 987654);
Console.WriteLine($"One tuned player among four casual ones: {final.Mean:+0.0000;-0.0000} +/- {final.Error:0.0000} points a hand on new deals.");
Console.WriteLine(string.Join(", ", fields.Select(f => $"{f.Name} = {f.GetValue(best):0.###}")));
