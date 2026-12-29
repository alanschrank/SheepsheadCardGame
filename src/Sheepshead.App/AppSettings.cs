using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sheepshead.Core;

namespace Sheepshead.App;

public sealed record AppSettings
{
    public RuleSet Rules { get; init; } = new();
    public Skill Skill { get; init; } = Skill.Strong;

    /// <summary>Your name first, then the others clockwise.</summary>
    public string[] Names { get; init; } = ["You", "Gretchen", "Otto", "Hildy", "Walt"];

    /// <summary>Pause between computer plays, in milliseconds.</summary>
    public int Pace { get; init; } = 700;
    public DeckStyle Deck { get; init; } = DeckStyle.Traditional;
    public DeckBack Back { get; init; } = DeckBack.Red;
    /// <summary>Seconds to wait for you before your name flashes; 0 for never.</summary>
    public int FlashAfter { get; init; } = 10;

    /// <summary>How many recent hands to keep for playing again.</summary>
    public int KeepDeals { get; init; } = 15;
    public const int MaxFlashAfter = 600, MaxKeepDeals = 200;
    public bool WaitAfterTrick { get; init; }
    [JsonIgnore] public DeckLook Look => new(Deck, Back);
    public bool PlayForcedCards { get; init; } = true;

    /// <summary>SHEEPSHEAD_DATA names another folder, so that trying things out leaves real results alone.</summary>
    private static readonly string Folder = Environment.GetEnvironmentVariable("SHEEPSHEAD_DATA") is { Length: > 0 } other ? other : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sheepshead");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    public static readonly string HistoryPath = Path.Combine(Folder, "history.jsonl"), DealsPath = Path.Combine(Folder, "deals.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static AppSettings Load()
    {
        try
        {
            var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json);
            return s is { Rules: not null, Names: { Length: Hand.Players } names } && names.All(n => !string.IsNullOrWhiteSpace(n)) ? s with { Pace = Math.Clamp(s.Pace, 0, 5000), Skill = Enum.IsDefined(s.Skill) ? s.Skill : Skill.Strong, FlashAfter = Math.Clamp(s.FlashAfter, 0, MaxFlashAfter), KeepDeals = Math.Clamp(s.KeepDeals, 0, MaxKeepDeals) } : new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}
