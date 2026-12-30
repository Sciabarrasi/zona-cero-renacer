namespace ZonaCero.Sim;

public enum SimEventType
{
    CellReclaimed,
    BuildingCompleted,
    ArrivalAnnounced,
    ColonistsArrived,
    ArrivalCancelled,
    ColonistDied,
    ColonistFellIll,
    ColonistTreated,
    RainAnnounced,
    RainStarted,
    RainEnded,
    RaidSpotted,
    RaidRepelled,
    RaidStole,
    CrateOpened,
    ObjectiveCompleted,
    GameLost,
}

/// <summary>Something that just happened, for the presentation to show or play. Not part of the saved state.</summary>
public readonly record struct SimEvent(
    SimEventType Type, int Cell = -1, double Amount = 0, string Text = "", string Detail = "");
