using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

/// <summary>
/// What the State that sent the expedition wants to see: each milestone is recognised once, with points to exchange
/// for supplies or for the blueprints of the best buildings. The missions guide; the milestones are there from the first
/// minute to the last, and the later they come the more they give.
/// </summary>
public static class MilestoneSystem
{
    public static double Progress(GameState state, MilestoneDef m) => ObjectiveSystem.Measure(state, m.Condition, m.Subject);

    public static void Step(GameState state, List<SimEvent> events)
    {
        foreach (var m in state.Config.Milestones)
        {
            if (state.CompletedMilestones.Contains(m.Id) || Progress(state, m) < m.Target) continue;
            state.CompletedMilestones.Add(m.Id);
            state.StatePoints += m.Points;
            events.Add(new SimEvent(SimEventType.MilestoneReached, Amount: m.Points, Text: m.Id));
        }
    }

    /// <summary>Whether the player can build it, as far as the State is concerned.</summary>
    public static bool Knows(GameState state, BuildingDef def) => def.Blueprint == 0 || state.Blueprints.Contains(def.Id);

    /// <summary>Why its blueprint cannot be obtained right now.</summary>
    public static Refusal BlueprintBlocker(GameState state, BuildingDef def)
    {
        if (state.GameOver) return Refusal.GameOver;
        if (Knows(state, def)) return Refusal.AlreadyKnown;
        if (def.Improves is { } previous && !Knows(state, state.Config.Building(previous))) return Refusal.NeedsPreviousBlueprint;
        return state.StatePoints < def.Blueprint ? Refusal.NotEnoughPoints : Refusal.None;
    }
}
