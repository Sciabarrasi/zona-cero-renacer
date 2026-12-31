namespace ZonaCero.Sim;

/// <summary>Why an order of the player was not carried out. Each one has its text in the translations.</summary>
public enum Refusal
{
    None,
    OutOfMap,
    NotMeasured,
    Rock,
    Occupied,
    Debris,
    Hotspot,
    /// <summary>A drum is buried there.</summary>
    Drum,
    /// <summary>Rivers and swamps.</summary>
    Water,
    /// <summary>Nobody can walk there: it takes a bridge.</summary>
    Unreachable,
    TooRadioactive,
    MissingResource,
    NotDemolishable,
    StillNeeded,
    /// <summary>There is no security centre.</summary>
    NoAlarm,
    GameOver,
    AlreadyOpened,
    NoLandingPad,
    PadClosed,
    PadClosedToSupplies,
    /// <summary>A helicopter of the other kind is on its way to the only pad.</summary>
    PadBusy,
    SuppliesComing,
    SuppliesCooldown,
    EmptyOrder,
    NotEnoughPoints,
    /// <summary>The State has not handed over the blueprint of that building.</summary>
    NoBlueprint,
    NeedsPreviousBlueprint,
    AlreadyKnown,
    FlightComing,
    FlightCooldown,
    EmptyRequest,
    TooManyRequested,
    LowStability,
    NoBeds,
    LowWater,
    LowFood,
    WrongRoom,
    DoesNotFit,
    NoCableThere,
    TooFar,
    /// <summary>A miners' post goes at the foot of a mountain.</summary>
    NoMountainNear,
    /// <summary>There is a mountain, but another mine already takes up that stretch.</summary>
    MineTooClose,
    /// <summary>What goes on the bank needs a river at its side.</summary>
    NoRiverNear,
    /// <summary>A bridge goes over a river or a swamp.</summary>
    NoWater,
    /// <summary>There is no firm ground at one of its ends.</summary>
    NoBank,
    BridgeTooLong,
    /// <summary>Somebody is on the bridge, or could not come back without it.</summary>
    BridgeInUse,
}

public readonly record struct CommandResult(
    Refusal Refusal, ResourceType? Missing = null, RadiationLevel? Level = null)
{
    public bool Ok => Refusal == Refusal.None;
    public static CommandResult Success => new(Refusal.None);
}
