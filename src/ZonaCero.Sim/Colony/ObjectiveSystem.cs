using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

/// <summary>One active objective per track: something for now, something for later and a long-term goal.</summary>
public static class ObjectiveSystem
{
    public static IEnumerable<ObjectiveDef> Active(GameState state)
    {
        foreach (var track in Enum.GetValues<ObjectiveTrack>())
            if (state.Config.Objectives.FirstOrDefault(o => o.Track == track && !state.CompletedObjectives.Contains(o.Id)) is { } next)
                yield return next;
    }

    public static void Step(GameState state, List<SimEvent> events)
    {
        foreach (var objective in Active(state).ToList())
        {
            if (Progress(state, objective) < objective.Target) continue;
            state.CompletedObjectives.Add(objective.Id);
            state.Economy.Grant(objective.Reward);
            events.Add(new SimEvent(SimEventType.ObjectiveCompleted, Text: objective.Id));
        }
    }

    public static double Progress(GameState state, ObjectiveDef o) => o.Condition switch
    {
        ObjectiveCondition.MeasuredCells => state.Grid.MeasuredCount,
        ObjectiveCondition.CleanedCells => state.Stats.CleanedCells,
        ObjectiveCondition.BuildingBuilt => state.Buildings.Count(b => b.Def.Id == o.Subject && b.Completed),
        ObjectiveCondition.BuildingWorking => state.Buildings.Count(b => b.Def.Id == o.Subject && b.Efficiency > 0),
        ObjectiveCondition.Population => state.Colonists.Count,
        ObjectiveCondition.ReclaimedPercent => state.Grid.ReclaimedPercent,
        ObjectiveCondition.Beds => state.Beds,
        ObjectiveCondition.Arrivals => state.Stats.Arrivals,
        ObjectiveCondition.HotspotsRemoved => state.Stats.HotspotsRemoved,
        ObjectiveCondition.MinesFound => state.MinesFound,
        ObjectiveCondition.OreDelivered => state.Stats.OreDelivered,
        ObjectiveCondition.CrateOpened => state.Buildings.Any(b => b.Def.Crate && !b.Opened) ? 0 : 1,
        ObjectiveCondition.Furnished => state.Buildings.Where(b => b.Completed).Sum(b => b.Furniture.Count(f => f.Def.Id == o.Subject)),
        ObjectiveCondition.Stability => state.Stability,
        ObjectiveCondition.ResourceProduced => state.Stats.Produced.GetValueOrDefault(Enum.Parse<ResourceType>(o.Subject!, ignoreCase: true)),
        _ => throw new ArgumentOutOfRangeException(nameof(o)),
    };
}
