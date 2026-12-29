namespace Sheepshead.Core;

/// <summary>How the Expert player searches.</summary>
public sealed record SearchOptions
{
    /// <summary>Time for one decision. Null means a fixed number of deals, which gives the same answer every time.</summary>
    public TimeSpan? Think { get; init; }

    /// <summary>Most deals to look at for one decision.</summary>
    public int Deals { get; init; } = 600;

    /// <summary>Processor threads to use at once.</summary>
    public int Threads { get; init; } = 1;

    /// <summary>Endings with at most this many cards per hand are worked out exactly.</summary>
    public int SolveAt { get; init; } = 3;

    /// <summary>Trust deals more when they explain the cards the others have played.</summary>
    public bool ReadPlays { get; init; } = true;

    /// <summary>How far, in card points, players are expected to stray from the rules of thumb.</summary>
    public double Temperature { get; init; } = 4;

    /// <summary>How everyone is expected to play.</summary>
    public PlayStyle Style { get; init; } = PlayStyle.Tuned;
}

/// <summary>Compares options on many random deals that fit what a seat has seen, spending the effort on the close ones.</summary>
internal static class Search
{
    private const int Batch = 32;

    /// <summary>Average result of each option that stayed in the race; NaN for options dropped on the way.</summary>
    public static double[] Compare(Hand h, int count, Action<Hand, int> apply, SearchOptions options, Random rng)
    {
        var me = h.Turn;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var seed = rng.Next();
        var weights = new List<double>();
        var results = new List<double[]>();
        var alive = Enumerable.Repeat(true, count).ToArray();
        var parallel = new ParallelOptions { MaxDegreeOfParallelism = options.Threads };
        while (results.Count < options.Deals && !(results.Count > 0 && clock.Elapsed >= options.Think))
        {
            var start = results.Count;
            var size = Math.Min(Batch, options.Deals - start);
            var batch = new (double Weight, double[] Results)[size];
            // Each deal has its own seed, so that the answer does not depend on which thread is first.
            if (options.Threads == 1) for (var i = 0; i < size; i++) One(i);
            else Parallel.For(0, size, parallel, One);
            foreach (var (w, r) in batch) { weights.Add(w); results.Add(r); }
            if (count > 1 && Prune() == 1) break;

            void One(int i)
            {
                // Once time is up, finish quickly; the first batch always counts.
                if (start > 0 && clock.Elapsed >= options.Think) { batch[i] = (0, new double[count]); return; }
                var random = new Random(HashCode(seed, start + i));
                var sample = Sampler.Sample(h, me, random);
                var values = new double[count];
                for (var o = 0; o < count; o++)
                {
                    if (!alive[o]) continue;
                    var trial = sample.Clone();
                    apply(trial, o);
                    values[o] = Finish(trial, me, options.SolveAt, options.Style);
                }
                batch[i] = (options.ReadPlays ? Likelihood(sample, me, options.Temperature, options.Style) : 1, values);
            }
        }
        return Means();

        double[] Means()
        {
            var sums = new double[count];
            double total = 0;
            for (var i = 0; i < results.Count; i++)
            {
                total += weights[i];
                for (var o = 0; o < count; o++) sums[o] += weights[i] * results[i][o];
            }
            return [.. sums.Select((s, o) => alive[o] ? s / Math.Max(total, 1e-300) : double.NaN)];
        }

        // Drops options that are clearly behind the leader on the same deals, and returns how many are left.
        int Prune()
        {
            var means = Means();
            var leader = Enumerable.Range(0, count).Where(o => alive[o]).MaxBy(o => means[o]);
            var total = weights.Sum();
            for (var o = 0; o < count; o++)
            {
                if (o == leader || !alive[o]) continue;
                var gap = means[leader] - means[o];
                double spread = 0;
                for (var i = 0; i < results.Count; i++)
                {
                    var d = weights[i] * (results[i][leader] - results[i][o] - gap);
                    spread += d * d;
                }
                if (results.Count >= 2 * Batch && gap > 3.5 * Math.Sqrt(spread) / total) alive[o] = false;
            }
            return alive.Count(a => a);
        }
    }

    // System.HashCode differs from run to run.
    private static int HashCode(int a, int b) => unchecked((int)(((uint)a ^ (uint)b * 0x9E3779B9u) * 0x85EBCA6Bu));

    /// <summary>Plays a fully known deal to its end: by rules of thumb first, and exactly once few cards are left.</summary>
    public static double Finish(Hand h, int me, int solveAt, PlayStyle style)
    {
        if (h.Phase == Phase.Cracking) h.EndCracking();
        while (h.Phase == Phase.Playing)
        {
            if (!h.IsLeaster && h.Hands.Max(c => c.Count) <= solveAt) return Endgame.Solve(h, me);
            h.PlayCard(Heuristics.ChoosePlay(h, style));
        }
        return Ai.Value(h, me, true);
    }

    /// <summary>Picks, buries and calls by rules of thumb.</summary>
    public static void Pick(Hand h)
    {
        h.Pick();
        var plan = Heuristics.RankBuries(h)[0];
        h.Bury(plan.A, plan.B);
        h.Call(plan.Call);
    }

    /// <summary>How well a sampled deal explains what the others did: each card played, and each pass.</summary>
    private static double Likelihood(Hand sample, int me, double temperature, PlayStyle style)
    {
        double weight = 1;
        if (sample.Phase != Phase.Playing || sample.Tricks.Count == 0) return weight;
        var h = sample.Replay();
        foreach (var play in sample.Tricks.SelectMany(t => t.Plays))
        {
            var legal = h.LegalPlays();
            if (!legal.Contains(play.Card)) return 1e-12; // the rare deal that does not fit
            if (play.Seat != me && legal.Count > 1)
            {
                var scores = Heuristics.ScorePlays(h, legal, style);
                var top = scores.Max();
                var share = Math.Exp((scores[legal.IndexOf(play.Card)] - top) / temperature) / scores.Sum(s => Math.Exp((s - top) / temperature));
                // Nobody plays exactly by these rules, so no single card may rule a deal out.
                weight *= 0.15 + 0.85 * share * legal.Count;
            }
            h.PlayCard(play.Card);
        }
        return weight;
    }
}
