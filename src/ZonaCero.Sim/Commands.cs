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
}

public readonly record struct CommandResult(
    Refusal Refusal, ResourceType? Missing = null, RadiationLevel? Level = null)
{
    public bool Ok => Refusal == Refusal.None;
    public static CommandResult Success => new(Refusal.None);
}
