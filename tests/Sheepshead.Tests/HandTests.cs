using Sheepshead.Core;

namespace Sheepshead.Tests;

public class HandTests
{
    internal static Card C(string s) => new(
        s[^1] switch { 'C' => Suit.Clubs, 'S' => Suit.Spades, 'H' => Suit.Hearts, _ => Suit.Diamonds },
        s[..^1] switch { "7" => Rank.Seven, "8" => Rank.Eight, "9" => Rank.Nine, "10" => Rank.Ten, "J" => Rank.Jack, "Q" => Rank.Queen, "K" => Rank.King, _ => Rank.Ace });

    internal static Card[] Cs(string s) => [.. s.Split(' ').Select(C)];

    /// <summary>Dealer is seat 4, so seat 0 acts and leads first. Unlisted cards fill the empty seats in deck order.</summary>
    private static Hand Setup(RuleSet rules, string blind, params string?[] hands)
    {
        var used = hands.Where(h => h is not null).SelectMany(h => Cs(h!)).Concat(Cs(blind)).ToHashSet();
        var rest = new Queue<Card>(Card.Deck.Where(c => !used.Contains(c)));
        var all = Enumerable.Range(0, 5).Select(i => i < hands.Length && hands[i] is { } h ? Cs(h) : Enumerable.Range(0, 6).Select(_ => rest.Dequeue()).ToArray()).ToArray();
        return Hand.FromCards(rules, 4, all, Cs(blind));
    }

    private static readonly RuleSet Ace = new();
    private static readonly RuleSet Jack = new() { Partner = PartnerMethod.JackOfDiamonds };

    private static List<CallOption> PickAndBury(Hand h, string bury)
    {
        h.Pick();
        var b = Cs(bury);
        h.Bury(b[0], b[1]);
        return h.CallOptions();
    }

    [Fact]
    public void Deck_has_120_points_14_trump_in_the_right_order()
    {
        Assert.Equal(120, Card.Deck.Sum(c => c.Points));
        var trump = Card.Deck.Where(c => c.IsTrump).OrderByDescending(c => c.Power);
        Assert.Equal(Cs("QC QS QH QD JC JS JH JD AD 10D KD 9D 8D 7D"), trump);
        Assert.Equal(Cs("AC 10C KC 9C 8C 7C"), Card.Deck.Where(c => c.Group == Suit.Clubs).OrderByDescending(c => c.Power));
        Assert.All(Card.Deck, c => Assert.Equal(c, Card.Deck[c.Index]));
    }

    [Fact]
    public void Called_ace_needs_a_card_of_the_suit_and_an_ace_the_picker_lacks()
    {
        var h = Setup(Ace, "7H 8H", "QC QS JC AC 9C 9S");
        var calls = PickAndBury(h, "7H 8H");
        Assert.Equal([new CallOption(C("AS")), new CallOption(null)], calls);
    }

    [Fact]
    public void Without_a_card_of_a_callable_suit_the_picker_calls_with_a_face_down_card()
    {
        var h = Setup(Ace, "7H 8H", "QC QS JC JS QD 7D");
        var calls = PickAndBury(h, "7H 8H");
        Assert.Equal(3 * 6 + 1, calls.Count);
        Assert.All(calls.Where(c => !c.Alone), c => Assert.NotNull(c.Under));
    }

    [Fact]
    public void With_all_three_aces_the_picker_calls_a_ten()
    {
        var h = Setup(Ace, "7H 10H", "QC QS JC AC AS AH");
        var calls = PickAndBury(h, "7H 10H");
        Assert.Equal([new CallOption(C("10C")), new CallOption(C("10S")), new CallOption(null)], calls);
    }

    [Fact]
    public void Called_suit_is_protected_until_led_and_the_ace_must_then_be_played()
    {
        // Seat 1 picks, keeps 9S and calls the ace of spades, which seat 2 holds.
        var h = Setup(Ace, "7H 8H", "KS 7C 8C 9C 10C KC", "QC QS JC JS 9S 7D", "AS 10S 8S AC QH 9H");
        h.Pass();
        PickAndBury(h, "7H 8H");
        h.Call(new CallOption(C("AS")));
        Assert.Equal(2, h.PartnerSeat);

        h.PlayCard(C("7C"));
        Assert.DoesNotContain(C("9S"), h.LegalPlays()); // the picker's only spade must be kept
        h.PlayCard(C("7D"));
        h.PlayCard(C("AC"));
        h.PlayCard(h.LegalPlays()[0]);
        h.PlayCard(h.LegalPlays()[0]);
        Assert.False(h.PartnerRevealed);

        while (h.Turn != 0 || h.CurrentTrick is not null) { h = Force(h); if (h.Phase == Phase.Done) return; }
        static Hand Force(Hand x) { x.PlayCard(x.LegalPlays()[^1]); return x; }
    }

    [Fact]
    public void Ace_holder_must_play_it_when_the_suit_is_led_and_may_not_lead_under_it()
    {
        var h = Setup(Ace, "7H 8H", "KS 7C 8C 9C 10C KC", "QC QS JC JS 9S 7D", "AS 10S 8S AC QH 9H");
        h.Pass();
        PickAndBury(h, "7H 8H");
        h.Call(new CallOption(C("AS")));
        Assert.Equal(Cs("AS AC QH 9H"), h.LegalPlays(2));
        h.PlayCard(C("KS"));
        Assert.Equal([C("9S")], h.LegalPlays());
        h.PlayCard(C("9S"));
        Assert.Equal([C("AS")], h.LegalPlays());
        h.PlayCard(C("AS"));
        Assert.True(h.PartnerRevealed);
    }

    [Fact]
    public void Face_down_card_answers_the_called_suit_and_never_wins()
    {
        var h = Setup(Ace, "7H 8H", "KS 7C 8C 9C 10C KC", "QC QS JC JS QD 7D", "AS 10S 8S AC QH 9H");
        h.Pass();
        PickAndBury(h, "7H 8H");
        h.Call(new CallOption(C("AS"), C("QD")));
        h.PlayCard(C("KS"));
        Assert.Equal([C("QD")], h.LegalPlays());
        h.PlayCard(C("QD"));
        h.PlayCard(C("AS"));
        // The other two are arbitrary; the point is that the face-down queen does not beat the king it followed.
        Assert.NotEqual(1, h.CurrentTrick!.Plays[h.BestPlay(h.CurrentTrick)].Seat);
        Assert.Equal(0u, h.SeenMask & C("QD").Bit);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Stand_in_card_is_known_to_all_only_when_the_rules_turn_it_up(bool faceUp)
    {
        var h = Setup(Ace with { UnderFaceUp = faceUp }, "7H 8H", "KS 7C 8C 9C 10C KC", "QC QS JC JS QD 7D", "AS 10S 8S AC QH 9H");
        h.Pass();
        PickAndBury(h, "7H 8H");
        h.Call(new CallOption(C("AS"), C("QD")));
        h.PlayCard(C("KS"));
        Assert.Equal(0u, h.SeenMask & C("QD").Bit); // still waiting on the table
        h.PlayCard(C("QD"));
        Assert.NotEqual(1, h.CurrentTrick!.Plays[h.BestPlay(h.CurrentTrick)].Seat);
        Assert.Equal(faceUp, (h.SeenMask & C("QD").Bit) != 0);

        // What another player imagines has the right card when it was shown, and usually another one when it was not.
        var rng = new Random(5);
        var right = Enumerable.Range(0, 200).Count(_ => Sampler.Sample(h, 2, rng) is { } s && s.Under == C("QD") && s.Tricks[0].Plays[1].Card == C("QD"));
        if (faceUp) Assert.Equal(200, right); else Assert.InRange(right, 0, 100);
        foreach (var s in Enumerable.Range(0, 50).Select(_ => Sampler.Sample(h, 2, rng)))
            Assert.Equal(32, s.Hands.SelectMany(x => x).Concat(s.Buried).Concat(s.Tricks[0].Plays.Select(p => p.Card)).Distinct().Count());
    }

    [Fact]
    public void Jack_of_diamonds_partner_and_calling_up()
    {
        var h = Setup(Jack, "7H 8H", "QC QS JC AC 9C 9S");
        Assert.Contains(new CallOption(C("JD")), PickAndBury(h, "7H 8H"));

        h = Setup(Jack, "7H 8H", "QC QS JD JH 9C 9S");
        Assert.Contains(new CallOption(C("JS")), PickAndBury(h, "7H 8H"));

        h = Setup(Jack, "JC JS", "QC QS JD JH 9C 9S");
        Assert.Equal([new CallOption(null)], PickAndBury(h, "9C 9S"));

        h = Setup(Jack with { CallUp = false }, "7H 8H", "QC QS JD JH 9C 9S");
        PickAndBury(h, "7H 8H");
        h.Call(new CallOption(C("JD")));
        Assert.Null(h.PartnerSeat); // secretly alone
        Assert.False(h.DeclaredAlone);
    }

    [Theory]
    [InlineData(NoPickRule.Leaster, Phase.Playing)]
    [InlineData(NoPickRule.Doubler, Phase.Done)]
    [InlineData(NoPickRule.Redeal, Phase.Done)]
    [InlineData(NoPickRule.DealerMustPick, Phase.Picking)]
    public void All_passing_follows_the_house_rule(NoPickRule rule, Phase expected)
    {
        var h = Hand.Deal(Ace with { NoPick = rule }, 4, new Random(1));
        for (var i = 0; i < 4; i++) h.Pass();
        if (rule == NoPickRule.DealerMustPick) Assert.Throws<InvalidOperationException>(() => h.Pass());
        else h.Pass();
        Assert.Equal(expected, h.Phase);
        Assert.Equal(rule == NoPickRule.Leaster, h.IsLeaster);
    }

    [Fact]
    public void Doublers_stack_and_reset()
    {
        var table = new Table(new Random(3));
        var rules = Ace with { NoPick = NoPickRule.Doubler };
        var dealer = table.Dealer;
        for (var n = 0; n < 2; n++) { var h = table.Deal(rules); for (var i = 0; i < 5; i++) h.Pass(); table.Record(h); }
        Assert.Equal(dealer, table.Dealer);
        var hand = table.Deal(rules);
        Assert.Equal(4, hand.Multiplier);
        hand.Pick();
        while (hand.Phase != Phase.Done) new Ai(Skill.Casual, new Random(1)).Act(hand);
        table.Record(hand);
        Assert.Equal(0, table.Doublers);
        Assert.All(table.Scores, s => Assert.Equal(0, s % 4));
    }

    [Theory]
    [InlineData("7C 8C 9C 7S 8S 9S", true)]
    [InlineData("7C 9C 8S 7H 8H 9H", true)]
    [InlineData("7C 8C 9C 7S 8S KS", false)] // points
    [InlineData("7C 8C 9C 7S 8S 10H", false)]
    [InlineData("7C 8C 9C 7S 8S 7D", false)] // trump without points
    [InlineData("7C 8C 9C 7S 8S JH", false)]
    public void A_hand_without_trump_and_points_is_dealt_again(string cards, bool worthless)
    {
        Assert.False(Ace.RedealWorthless);
        foreach (var seat in Enumerable.Range(0, 5))
        {
            var hands = new string?[5];
            hands[seat] = cards;
            var on = Setup(Ace with { RedealWorthless = true }, "AC AS", hands);
            Assert.Equal(worthless, on.WorthlessSeats.Contains(seat));
            if (worthless) Assert.True(on.MustRedeal);
            Assert.False(Setup(Ace, "AC AS", hands).MustRedeal);
        }
    }

    [Fact]
    public void Worthless_hands_come_as_often_as_they_should()
    {
        // C(9,6) of the C(32,6) hands, for any of five players, who can never have one at the same time: 1 deal in 2158.
        var rng = new Random(5);
        var rules = Ace with { RedealWorthless = true };
        Assert.InRange(Enumerable.Range(0, 100_000).Count(_ => Hand.Deal(rules, 0, rng).MustRedeal), 25, 70);
    }

    /// <summary>The stakes of hands of which some are passed (P) and others played.</summary>
    [Theory]
    [InlineData(PassedHandRule.EachDoubles, "PPPxx", new[] { 1, 2, 4, 8, 1 })]
    [InlineData(PassedHandRule.EachDoubles, "PPPPPPPx", new[] { 1, 2, 4, 8, 16, 32, 32, 32 })]
    [InlineData(PassedHandRule.Once, "PPPxx", new[] { 1, 2, 2, 2, 1 })]
    [InlineData(PassedHandRule.OneHandEach, "PPxxx", new[] { 1, 2, 2, 2, 1 })]
    [InlineData(PassedHandRule.OneHandEach, "PPxPxxx", new[] { 1, 2, 2, 2, 2, 2, 1 })]
    public void Passed_hands_double_by_rule(PassedHandRule rule, string hands, int[] stakes)
    {
        var table = new Table(new Random(3));
        var rules = Ace with { NoPick = NoPickRule.Doubler, PassedHands = rule };
        var seen = new List<int>();
        foreach (var kind in hands)
        {
            var h = table.Deal(rules);
            seen.Add(h.Multiplier);
            if (kind == 'P') for (var i = 0; i < 5; i++) h.Pass();
            else h.Pick();
            while (h.Phase != Phase.Done) new Ai(Skill.Casual, new Random(1)).Act(h);
            table.Record(h);
        }
        Assert.Equal(stakes, seen);
    }
}
