using System.Diagnostics;
using Sheepshead.Core;

// Compares players: every deal is played once with a Strong player (or that of table=) in one seat and once for each variant there,
// against four of the same. Usage: [seconds=60] [threads=20] [seed=1] [partner=CalledAce] [table=Strong] variant...
// A variant lists its settings, such as deals=600,solve=3,read=true,temp=4,style=tuned skill=Expert,savetrump=true (or think=250, in milliseconds on all threads, one hand at a time).
var general = Parse(args.Where(a => !a.Contains(',') && a.Split('=')[0] is "seconds" or "threads" or "seed" or "partner" or "table"));
var variants = args.Where(a => a.Split('=')[0] is not ("seconds" or "threads" or "seed" or "partner" or "table")).DefaultIfEmpty("deals=600").ToArray();
var seconds = double.Parse(general.GetValueOrDefault("seconds", "60"));
var threads = int.Parse(general.GetValueOrDefault("threads", "20"));
var seed = int.Parse(general.GetValueOrDefault("seed", "1"));
var usualSkill = Enum.Parse<Skill>(general.GetValueOrDefault("table", "Strong"));
var skills = variants.Select(v => Enum.Parse<Skill>(Parse(v.Split(',')).GetValueOrDefault("skill", "Expert"))).ToArray();
var timed = variants.Any(v => v.Contains("think="));
var searches = variants.Select(v =>
{
    var a = Parse(v.Split(','));
    var usual = new SearchOptions();
    return new SearchOptions
    {
        Deals = int.Parse(a.GetValueOrDefault("deals", $"{usual.Deals}")), SolveAt = int.Parse(a.GetValueOrDefault("solve", $"{usual.SolveAt}")),
        ReadPlays = bool.Parse(a.GetValueOrDefault("read", $"{usual.ReadPlays}")), Temperature = double.Parse(a.GetValueOrDefault("temp", $"{usual.Temperature}")),
        Style = (a.GetValueOrDefault("style", a.GetValueOrDefault("skill", "Expert") == "Expert" ? "tuned" : "casual") == "casual" ? PlayStyle.Casual : PlayStyle.Tuned)
            with { OpponentsSaveTrump = bool.Parse(a.GetValueOrDefault("savetrump", "true")) },
        Think = a.TryGetValue("think", out var ms) ? TimeSpan.FromMilliseconds(int.Parse(ms)) : null, Threads = timed ? threads : 1,
    };
}).ToArray();

var clock = Stopwatch.StartNew();
var gains = new List<double[]>();
var decisions = new long[variants.Length];
var ticks = new long[variants.Length];
var slowest = new long[variants.Length];
var next = -1;
var workers = Enumerable.Range(0, timed ? 1 : threads).Select(_ => new Thread(() =>
{
    while (clock.Elapsed.TotalSeconds < seconds)
    {
        var n = Interlocked.Increment(ref next);
        var rules = new RuleSet { Partner = general.TryGetValue("partner", out var p) ? Enum.Parse<PartnerMethod>(p) : (PartnerMethod)(n % 2) };
        var seat = n / 2 % 5;
        var usual = Score(-1);
        var gain = searches.Select((_, v) => (double)(Score(v) - usual)).ToArray();
        lock (gains) gains.Add(gain);

        int Score(int v)
        {
            var dealSeed = seed * 1_000_003 + n;
            var h = Hand.Deal(rules, n / 10 % 5, new Random(dealSeed));
            // Every player has its own random numbers, so that both games stay alike until the tested player differs.
            var players = Enumerable.Range(0, 5).Select(s => s == seat && v >= 0
                ? new Ai(skills[v], new Random(unchecked(dealSeed * 7 + s))) { Search = searches[v], Style = searches[v].Style }
                : new Ai(usualSkill, new Random(unchecked(dealSeed * 7 + s)))).ToArray();
            while (h.Phase != Phase.Done)
            {
                var start = Stopwatch.GetTimestamp();
                var mine = h.Turn == seat && v >= 0;
                players[h.Turn].Act(h);
                if (!mine) continue;
                var took = Stopwatch.GetTimestamp() - start;
                Interlocked.Increment(ref decisions[v]);
                Interlocked.Add(ref ticks[v], took);
                lock (gains) slowest[v] = Math.Max(slowest[v], took);
            }
            return h.Result!.Scores[seat];
        }
    }
})).ToList();
workers.ForEach(w => w.Start());
workers.ForEach(w => w.Join());

(double Mean, double Error) Average(IEnumerable<double> values)
{
    var all = values.ToArray();
    var mean = all.Average();
    return (mean, Math.Sqrt(all.Sum(g => (g - mean) * (g - mean)) / all.Length / (all.Length - 1)));
}
Console.WriteLine($"{gains.Count} hands. Points a hand gained over {usualSkill}, and over the first variant:");
for (var v = 0; v < variants.Length; v++)
{
    var (mean, error) = Average(gains.Select(g => g[v]));
    var (more, moreError) = Average(gains.Select(g => g[v] - g[0]));
    Console.WriteLine($"{variants[v],-32} {mean:+0.000;-0.000} +/- {error:0.000}   {more:+0.000;-0.000} +/- {moreError:0.000}   {ticks[v] * 1000.0 / Stopwatch.Frequency / decisions[v]:0.0} ms a decision, slowest {slowest[v] * 1000.0 / Stopwatch.Frequency:0}");
}

static Dictionary<string, string> Parse(IEnumerable<string> settings) => settings.Select(a => a.Split('=')).ToDictionary(a => a[0], a => a[1]);
