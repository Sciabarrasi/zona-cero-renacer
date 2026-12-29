namespace ZonaCero.Sim;

/// <summary>Why an order of the player was not carried out. Each one has its text in the translations.</summary>
public enum Refusal
{
    None,
    OutOfMap,
    TooSoon,
    NotMeasured,
    AlreadyClean,
    WasteFull,
    Occupied,
    Debris,
    Hotspot,
    TooRadioactive,
    MissingResource,
    NotDemolishable,
    GameOver,
}

public readonly record struct CommandResult(
    Refusal Refusal, ResourceType? Missing = null, RadiationLevel? Level = null)
{
    public bool Ok => Refusal == Refusal.None;
    public static CommandResult Success => new(Refusal.None);
}
