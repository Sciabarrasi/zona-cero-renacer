namespace ZonaCero.Sim.Colony;

/// <summary>
/// What the security centre tells everybody to do. Yellow: whoever is outside, in. Orange: the same, with the guards at
/// their posts and the stores locked. Red: everybody stops whatever they are doing, indoors too.
/// </summary>
public enum AlarmLevel { None, Yellow, Orange, Red }

/// <summary>The alarm is given by the player, and lifted by the player or when the danger it was given for is over.</summary>
public static class AlarmSystem
{
    /// <summary>Somebody has to have built the place where it sounds.</summary>
    public static bool Available(GameState state) => state.Buildings.Any(b => b is { Completed: true, Def.Alarm: true });

    /// <summary>Whether the danger that each level is for is here or about to arrive.</summary>
    public static bool InDanger(GameState state, AlarmLevel level) => level switch
    {
        AlarmLevel.Yellow => state.Rain.Active || state.Rain.Announced,
        AlarmLevel.Orange => state.Raid is { Active: true, Leaving: false },
        AlarmLevel.Red => Irradiated(state),
        _ => false,
    };

    /// <summary>The level that the current danger asks for, if there is any and the alarm can be given.</summary>
    public static AlarmLevel Suggested(GameState state)
    {
        if (!Available(state)) return AlarmLevel.None;
        // Orange also gets people out of the rain.
        foreach (var level in new[] { AlarmLevel.Orange, AlarmLevel.Yellow, AlarmLevel.Red })
            if (InDanger(state, level)) return level;
        return AlarmLevel.None;
    }

    /// <summary>The stores are locked, so looters find much less.</summary>
    public static bool StoresLocked(GameState state) => state.Alarm is AlarmLevel.Orange or AlarmLevel.Red;

    /// <summary>People safe indoors.</summary>
    public static int Sheltered(GameState state) => state.Colonists.Count(c => HealthSystem.IsIndoors(state, ColonistSystem.CellOf(state, c)));

    public static void Set(GameState state, AlarmLevel level, List<SimEvent> events)
    {
        if (state.Alarm == level) return;
        state.Alarm = level;
        state.AlarmServed = false;
        // Nobody finishes a thought first.
        foreach (var c in state.Colonists) c.DecisionTimer = 0;
        events.Add(new SimEvent(level == AlarmLevel.None ? SimEventType.AlarmLifted : SimEventType.AlarmGiven, Text: level.ToString()));
    }

    public static void Step(GameState state, List<SimEvent> events)
    {
        if (state.Alarm == AlarmLevel.None) return;
        if (!Available(state)) Set(state, AlarmLevel.None, events);
        else if (InDanger(state, state.Alarm)) state.AlarmServed = true;
        else if (state.AlarmServed) Set(state, AlarmLevel.None, events);
    }

    private static bool Irradiated(GameState state)
    {
        var config = state.Config.Balance.Alarm;
        // Once given, until everybody is well.
        return state.Alarm == AlarmLevel.Red ? state.Colonists.Any(c => c.Radiation >= config.RadiationUntil)
            : state.Colonists.Count(c => c.Radiation >= config.RadiationFrom) >= Math.Max(1, state.Colonists.Count * config.RadiationShare);
    }
}
