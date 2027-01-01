using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sheepshead.Core;

namespace Sheepshead.App;

public sealed record AppSettings
{
    public RuleSet Rules { get; init; } = new();

    /// <summary>How well each computer player plays, in the order of the seats after yours.</summary>
    public Skill[] Levels { get; init; } = [Core.Skill.Strong, Core.Skill.Strong, Core.Skill.Strong, Core.Skill.Strong];

    /// <summary>The one level for all of them in files from before each had its own. Never written.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public Skill? Skill { get; init; }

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

    /// <summary>Whether the picker, the partner, the first player to crack and, before the first card, the dealer get a colored panel. Their badges always show.</summary>
    public bool HighlightPlayers { get; init; } = true;

    /// <summary>Whether the panel of whoever takes a trick flashes before the next lead.</summary>
    public bool FlashTricks { get; init; } = true;

    /// <summary>Whether the panel with the hand's details stays open. Otherwise it is tucked away at the right edge.</summary>
    public bool PinDetails { get; init; } = true;

    /// <summary>A picker may look again at the cards they buried.</summary>
    public bool LookAtBuried { get; init; } = true;

    /// <summary>SHEEPSHEAD_DATA names another folder, so that trying things out leaves real results alone.</summary>
    public static readonly string Folder = Environment.GetEnvironmentVariable("SHEEPSHEAD_DATA") is { Length: > 0 } other ? other : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sheepshead");
    private static readonly string FilePath = Path.Combine(Folder, "settings.json");
    public static readonly string HistoryPath = Path.Combine(Folder, "history.jsonl"), DealsPath = Path.Combine(Folder, "deals.json"), ConfigurationsPath = Path.Combine(Folder, "configurations.json");
    public static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };

    public static AppSettings Load()
    {
        try
        {
            return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), Json)?.Cleaned() ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { return new(); }
    }

    /// <summary>These settings with anything impossible put right, in case the file was edited.</summary>
    public AppSettings Cleaned() => this is { Rules: not null, Names: { Length: Hand.Players } names } && names.All(n => !string.IsNullOrWhiteSpace(n))
        ? this with
        {
            Pace = Math.Clamp(Pace, 0, 5000), Skill = null,
            Levels = [.. Enumerable.Range(0, Hand.Players - 1).Select(i => Skill ?? (Levels is { Length: Hand.Players - 1 } ? Levels[i] : Core.Skill.Strong)).Select(l => Enum.IsDefined(l) ? l : Core.Skill.Strong)],
            FlashAfter = Math.Clamp(FlashAfter, 0, MaxFlashAfter), KeepDeals = Math.Clamp(KeepDeals, 0, MaxKeepDeals),
        }
        : new();

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
    }
}
