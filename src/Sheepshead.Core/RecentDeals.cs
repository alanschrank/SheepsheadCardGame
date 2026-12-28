using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sheepshead.Core;

/// <summary>A deal that was played, with how it went, so that it can be shown and played again.</summary>
public sealed record SavedDeal
{
    public required RuleSet Rules { get; init; }
    public required int Dealer { get; init; }
    public required int BaseMultiplier { get; init; }

    /// <summary>Six cards per seat and then the two of the blind, as positions in <see cref="Card.Deck"/>.</summary>
    public required int[] Cards { get; init; }
    public required HandRecord Result { get; init; }

    [JsonIgnore]
    public bool IsValid => Rules is not null && Result is { IsValid: true } && Dealer is >= 0 and < Hand.Players && BaseMultiplier > 0
        && Cards is { Length: 32 } && Cards.Order().SequenceEqual(Enumerable.Range(0, 32));

    public Card[] CardsOf(int seat) => [.. Cards.Skip(seat * 6).Take(6).Select(i => Card.Deck[i])];

    /// <summary>The same cards, dealer and rules, ready to be played from the start.</summary>
    public Hand Deal() => Hand.FromCards(Rules, Dealer, [.. Enumerable.Range(0, Hand.Players).Select(CardsOf)], [.. Cards.Skip(30).Select(i => Card.Deck[i])], BaseMultiplier);

    public static SavedDeal From(Hand h, DateTime played) => new()
    {
        Rules = h.Rules, Dealer = h.Dealer, BaseMultiplier = h.BaseMultiplier, Result = HandRecord.From(h, played),
        Cards = [.. h.Dealt.SelectMany(c => c).Concat(h.DealtBlind).Select(c => c.Index)],
    };
}

/// <summary>The last few deals, kept in a file.</summary>
public sealed class RecentDeals
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string path;
    private readonly List<SavedDeal> deals = [];

    public RecentDeals(string path, int limit)
    {
        this.path = path;
        Limit = limit;
        if (!File.Exists(path)) return;
        // These are a convenience, not a record, so a damaged file just means starting over.
        try { deals.AddRange((JsonSerializer.Deserialize<List<SavedDeal?>>(File.ReadAllText(path), Json) ?? []).OfType<SavedDeal>().Where(d => d.IsValid)); }
        catch (JsonException) { }
        Trim();
    }

    /// <summary>How many deals to keep.</summary>
    public int Limit { get; private set; }

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<SavedDeal> Deals => deals;

    public void Add(SavedDeal deal)
    {
        deals.Add(deal);
        Trim();
        Save();
    }

    public void SetLimit(int limit)
    {
        Limit = limit;
        if (Trim()) Save();
    }

    public void Clear()
    {
        File.Delete(path);
        deals.Clear();
    }

    private bool Trim()
    {
        var extra = deals.Count - Limit;
        if (extra > 0) deals.RemoveRange(0, extra);
        return extra > 0;
    }

    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        // Write beside it and swap, so that a crash never leaves half a file.
        File.WriteAllText(path + ".new", JsonSerializer.Serialize(deals, Json));
        File.Move(path + ".new", path, true);
    }
}
