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
}

public readonly record struct CommandResult(
    Refusal Refusal, ResourceType? Missing = null, RadiationLevel? Level = null)
{
    public bool Ok => Refusal == Refusal.None;
    public static CommandResult Success => new(Refusal.None);
}
