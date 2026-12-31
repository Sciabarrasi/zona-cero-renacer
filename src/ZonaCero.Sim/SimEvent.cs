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
    /// <summary>A mine has given all its ore.</summary>
    MineExhausted,
    /// <summary>The measurements have shown a place with buried drums.</summary>
    DumpFound,
    DrumUnearthed,
    TutorialStepDone,
    MissionsOpened,
    ObjectiveCompleted,
    /// <summary>Text = milestone, Amount = points.</summary>
    MilestoneReached,
    /// <summary>Amount = seconds.</summary>
    SuppliesAnnounced,
    SuppliesArrived,
    /// <summary>There is nowhere to land. Amount = points given back.</summary>
    SuppliesCancelled,
    /// <summary>Text = building.</summary>
    BlueprintObtained,
    /// <summary>The first security centre is ready.</summary>
    AlarmReady,
    /// <summary>Text = level.</summary>
    AlarmGiven,
    AlarmLifted,
    GameLost,
}

/// <summary>Something that just happened, for the presentation to show or play. Not part of the saved state.</summary>
public readonly record struct SimEvent(
    SimEventType Type, int Cell = -1, double Amount = 0, string Text = "", string Detail = "");
