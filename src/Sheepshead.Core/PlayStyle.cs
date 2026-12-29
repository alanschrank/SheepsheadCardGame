namespace Sheepshead.Core;

/// <summary>The numbers behind the rules of thumb for playing a card. Most are in card points.</summary>
public sealed record PlayStyle
{
    /// <summary>Chosen by hand. Casual plays this way, and Strong expects everyone to.</summary>
    public static readonly PlayStyle Casual = new();

    /// <summary>Found by the tuning tool over millions of simulated hands. Expert expects everyone to play this way.</summary>
    public static readonly PlayStyle Tuned = new()
    {
        KeepQueen = 10,
        KeepJack = 1.5,
        KeepTrump = 0.148,
        KeepAce = 2,
        PartnerKeep = 0.82,
        OpponentKeep = 1.18,
        PickerTrust = 0.19,
        OpponentTrust = 0.67,
        TrumpIn = 0.85,
        Yield = 0.7,
        OwnPoints = 0.7,
        PointsToCome = 3,
        TrickValue = -4.08,
        GoVoid = 4.2,
        LeadYield = 0.6,
        LeadOwnPoints = 1,
        LeadPoints = 4.8,
        LeadKeep = 1.1,
        PickerLeadTrump = 7.704,
        PartnerLeadTrump = 16.016,
        LeadTrumpLater = -0.54,
        PickerLeadHigh = 1.8,
        PartnerLeadHigh = 0,
        OpponentLeadTrump = 8.464,
        LeadCalledSuit = 14,
        LeadLongSuit = -3,
    };

    // What a card is worth keeping, and how much that counts for the picker's partner and the opponents.
    public double KeepQueen { get; init; } = 7;
    public double KeepJack { get; init; } = 4.5;
    public double KeepTrump { get; init; } = 2.5;
    public double KeepAce { get; init; } = 2;
    public double PartnerKeep { get; init; } = 1;
    public double OpponentKeep { get; init; } = 1;

    // How far to trust a player whose side is not known yet.
    public double PickerTrust { get; init; } = 0.25;
    public double OpponentTrust { get; init; } = 0.67;

    /// <summary>How readily a player without the suit led trumps in.</summary>
    public double TrumpIn { get; init; } = 0.85;

    // Following.
    public double Yield { get; init; } = 0.7;
    public double OwnPoints { get; init; } = 1;
    public double PointsToCome { get; init; } = 3;
    public double TrickValue { get; init; }
    public double GoVoid { get; init; }

    // Leading.
    /// <summary>Opponents of the picker lead fail if they can, unless leading a top trump will probably clear the trump still out.</summary>
    public bool OpponentsSaveTrump { get; init; } = true;
    public double LeadYield { get; init; } = 0.6;
    public double LeadOwnPoints { get; init; } = 1;
    public double LeadPoints { get; init; } = 8;
    public double LeadKeep { get; init; } = 0.5;
    public double PickerLeadTrump { get; init; } = 9;
    public double PartnerLeadTrump { get; init; } = 14;
    public double LeadTrumpLater { get; init; }
    public double PickerLeadHigh { get; init; }
    public double PartnerLeadHigh { get; init; }
    public double OpponentLeadTrump { get; init; } = 10;
    public double LeadCalledSuit { get; init; } = 14;
    public double LeadLongSuit { get; init; }
}
