using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sheepshead.Core;

/// <summary>The outcome of one hand. Seats are 0 to 4; <see cref="Picker"/> is null in a leaster, <see cref="Partner"/> when the picker was alone.</summary>
public sealed record HandRecord
{
    public DateTime Played { get; init; }
    public PartnerMethod Game { get; init; }
    public int? Picker { get; init; }
    public int? Partner { get; init; }
    public int PickerPoints { get; init; }
    public int Multiplier { get; init; } = 1;
    public int[] Scores { get; init; } = [];

    [JsonIgnore] public bool PickerWon => Picker is { } p && Scores[p] > 0;

    [JsonIgnore] public bool IsValid => Scores is { Length: Hand.Players } && Picker is null or >= 0 and < Hand.Players && Partner is null or >= 0 and < Hand.Players;

    public static HandRecord From(Hand h, DateTime played)
    {
        if (h.Result is not { Redeal: false } r) throw new InvalidOperationException("Only a hand that was played out has a result.");
        return new HandRecord
        {
            Played = played, Game = h.Rules.Partner, Picker = h.Picker, Partner = h.PartnerSeat,
            PickerPoints = r.PickerPoints, Multiplier = h.Multiplier, Scores = r.Scores,
        };
    }
}

public sealed record SeatTotals(int Points, int Wins, int Losses, int Picked, int PickedWon)
{
    public int PickedLost => Picked - PickedWon;

    /// <summary>Share of a count in percent, or null when there is nothing to divide by.</summary>
    public static double? Percent(int part, int whole) => whole == 0 ? null : 100.0 * part / whole;
}

/// <summary>Every finished hand, kept in a file with one line of JSON per hand.</summary>
public sealed class GameHistory
{
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string path;
    private readonly List<HandRecord> records = [];

    public GameHistory(string path)
    {
        this.path = path;
        if (!File.Exists(path)) return;
        foreach (var line in File.ReadLines(path))
        {
            // Skip a damaged line, for example after a power cut, rather than losing the rest.
            try { if (JsonSerializer.Deserialize<HandRecord>(line, Json) is { IsValid: true } r) records.Add(r); }
            catch (JsonException) { }
        }
    }

    /// <summary>Oldest first.</summary>
    public IReadOnlyList<HandRecord> Records => records;

    public void Add(HandRecord record)
    {
        records.Add(record);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.AppendAllText(path, JsonSerializer.Serialize(record, Json) + "\n");
    }

    public void Clear()
    {
        File.Delete(path);
        records.Clear();
    }

    /// <summary>A hand counts as won with a positive score and as lost with a negative one.</summary>
    public SeatTotals Totals(int seat) => new(
        records.Sum(r => r.Scores[seat]), records.Count(r => r.Scores[seat] > 0), records.Count(r => r.Scores[seat] < 0),
        records.Count(r => r.Picker == seat), records.Count(r => r.Picker == seat && r.PickerWon));
}
