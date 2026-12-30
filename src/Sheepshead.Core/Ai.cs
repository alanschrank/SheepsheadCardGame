namespace Sheepshead.Core;

public enum Skill { Casual, Strong, Expert }

public sealed record BuryPlan(Card A, Card B, CallOption Call);

public sealed record CrackPlan(bool Crack, BlitzPairs Blitz);

/// <summary>A computer player. Casual uses rules of thumb; Strong also plays out random deals that fit what it has seen.
/// Expert looks at more deals, trusts those that explain the play so far, and works out the last tricks exactly.
/// Its idea of how the others play was tuned over millions of hands.</summary>
public sealed class Ai(Skill skill, Random rng)
{
    public int Samples { get; init; } = 60;

    /// <summary>The rules of thumb this player goes by and expects of others; its usual ones if not set.</summary>
    public PlayStyle? Style { get; init; }
    private PlayStyle Rules => Style ?? (skill == Skill.Expert ? Search.Style : PlayStyle.Casual);

    /// <summary>Used by Expert only.</summary>
    public SearchOptions Search { get; init; } = new();

    public bool ShouldPick(Hand h)
    {
        var me = h.Turn;
        if (h.MustPick) return true;
        if (skill == Skill.Casual) return Heuristics.ShouldPick(h, me);
        var strength = Heuristics.PickStrength(h.Hands[me]);
        if (strength < 5) return false;
        if (strength > 12) return true;
        return PickValue(h) > 0;
    }

    /// <summary>What to show when picking: a doubled hand is worth it only when clearly ahead.</summary>
    public BlitzPairs ChoosePickBlitz(Hand h)
    {
        var pairs = h.AvailableBlitzes();
        if (pairs == BlitzPairs.None) return pairs;
        return (skill == Skill.Casual ? Heuristics.ShouldDouble(h) : PickValue(h) > 1) ? pairs : BlitzPairs.None;
    }

    /// <summary>What to show while passing, where the rules allow it.</summary>
    public static BlitzPairs ChoosePassBlitz(Hand h) => h.CanBlitzWhenPassing && Heuristics.ShouldBlitzWhenPassing(h) ? h.AvailableBlitzes() : BlitzPairs.None;

    /// <summary>Whether to crack, recrack or re-recrack, and what to blitz along with it.</summary>
    public CrackPlan ChooseCrack(Hand h)
    {
        var good = skill == Skill.Casual ? Heuristics.ShouldDouble(h) : CrackValue(h) > CrackMargin(h);
        return new CrackPlan(good && h.CanCrack, good ? h.AvailableBlitzes() : BlitzPairs.None);
    }

    /// <summary>Expected game points at the present stake, counted per single stake.</summary>
    public double CrackValue(Hand h)
    {
        var me = h.Turn;
        double total = 0;
        var samples = skill == Skill.Expert ? 2 * Samples : Samples;
        for (var i = 0; i < samples; i++) total += PlayOut(Sampler.Sample(h, me, rng), me, false);
        return total / samples;
    }

    /// <summary>Doubling pays only above these estimates: whoever cracks or recracks is stronger than a sampled hand shows.
    /// Read off from the actual results of tens of thousands of simulated cracks.</summary>
    private static double CrackMargin(Hand h) => (h.Rules.DoubleOnTheBump, h.Cracks.Count) switch
    {
        (true, 0) => 0.95, (false, 0) => 0.4,
        (true, 1) => h.Turn == h.Picker ? 0.8 : 0.75, (false, 1) => 1, // the picker plays for twice as much
        (true, _) => 1.5, _ => 0.3,
    };

    private double PickValue(Hand h)
    {
        var me = h.Turn;
        if (skill == Skill.Expert)
            return Core.Search.Compare(h, 1, (s, _) => Core.Search.Pick(s), Search, rng)[0];
        double total = 0;
        for (var i = 0; i < Samples; i++)
        {
            var s = Sampler.Sample(h, me, rng);
            s.Pick();
            var plan = Heuristics.RankBuries(s)[0];
            s.Bury(plan.A, plan.B);
            s.Call(plan.Call);
            total += PlayOut(s, me);
        }
        return total / Samples;
    }

    public BuryPlan ChooseBury(Hand h)
    {
        var plans = Heuristics.RankBuries(h);
        if (skill == Skill.Casual) return new BuryPlan(plans[0].A, plans[0].B, plans[0].Call);
        var candidates = plans.Take(8).Select(p => new BuryPlan(p.A, p.B, p.Call)).ToList();
        if (plans.FirstOrDefault(p => p.Call.Alone) is { Call: not null } alone && !candidates.Any(c => c.Call.Alone))
            candidates.Add(new BuryPlan(alone.A, alone.B, alone.Call));
        return Best(h, candidates, (s, p) => { s.Bury(p.A, p.B); s.Call(p.Call); });
    }

    public Card ChoosePlay(Hand h)
    {
        var legal = Heuristics.SensiblePlays(h, Rules);
        if (legal.Count == 1) return legal[0];
        return skill == Skill.Casual ? Heuristics.ChoosePlay(h, Rules) : Best(h, legal, (s, c) => s.PlayCard(c));
    }

    /// <summary>Tries every option on the same sampled deals and returns the one that does best on average.</summary>
    private T Best<T>(Hand h, List<T> options, Action<Hand, T> apply)
    {
        if (skill == Skill.Expert)
        {
            var means = Core.Search.Compare(h, options.Count, (s, o) => apply(s, options[o]), Search, rng);
            return options[Array.IndexOf(means, means.Where(m => !double.IsNaN(m)).Max())];
        }
        var me = h.Turn;
        var totals = new double[options.Count];
        for (var i = 0; i < Samples; i++)
        {
            var sample = Sampler.Sample(h, me, rng);
            for (var o = 0; o < options.Count; o++)
            {
                var trial = sample.Clone();
                apply(trial, options[o]);
                totals[o] += PlayOut(trial, me);
            }
        }
        return options[Array.IndexOf(totals, totals.Max())];
    }

    /// <summary>Finishes a sampled hand by rules of thumb; game points, nudged by card points to separate close options.</summary>
    private double PlayOut(Hand h, int me, bool nudge = true)
    {
        if (h.Phase == Phase.Cracking) h.EndCracking();
        while (h.Phase == Phase.Playing) h.PlayCard(Heuristics.ChoosePlay(h, Rules));
        return Value(h, me, nudge);
    }

    internal static double Value(Hand h, int me, bool nudge)
    {
        var r = h.Result!;
        double score = r.Scores[me] / (double)h.Multiplier;
        if (h.IsLeaster || !nudge) return score;
        var margin = (r.PickerPoints - 60) / 60.0;
        return score + (me == h.Picker || me == h.PartnerSeat ? margin : -margin);
    }

    /// <summary>Makes whatever decision the hand is waiting for.</summary>
    public void Act(Hand h)
    {
        switch (h.Phase)
        {
            case Phase.Picking when ShouldPick(h): h.Pick(ChoosePickBlitz(h)); break;
            case Phase.Picking: h.Pass(ChoosePassBlitz(h)); break;
            case Phase.Burying:
                var plan = ChooseBury(h);
                h.Bury(plan.A, plan.B);
                h.Call(plan.Call);
                break;
            case Phase.Cracking:
                var answer = ChooseCrack(h);
                h.Respond(answer.Crack, answer.Blitz);
                break;
            case Phase.Playing: h.PlayCard(ChoosePlay(h)); break;
            default: throw new InvalidOperationException($"Nothing to decide while {h.Phase}.");
        }
    }
}
