using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>
/// First, raising the base: with the tutorial, step by step; without it, in silence. When the essential buildings stand,
/// the missions open: several short ones to choose from, one for later and the main story. They only give a bonus.
/// </summary>
public static class ObjectiveSystem
{
    private static readonly ObjectiveTrack[] MissionTracks = [ObjectiveTrack.Short, ObjectiveTrack.Medium, ObjectiveTrack.Long];

    /// <summary>The base stands on its own, and the main story begins.</summary>
    public static bool MissionsOpen(GameState state) =>
        state.Config.Objectives.All(o => !o.Essential || state.CompletedObjectives.Contains(o.Id));

    public static IEnumerable<ObjectiveDef> Steps(GameState state) => state.Config.Objectives.Where(o => o.Track == ObjectiveTrack.Tutorial);

    public static IEnumerable<ObjectiveDef> Missions(GameState state) => state.Config.Objectives.Where(o => o.Track != ObjectiveTrack.Tutorial);

    /// <summary>What the player is being asked for right now. Nothing while the base is being raised without the tutorial.</summary>
    public static IEnumerable<ObjectiveDef> Active(GameState state)
    {
        if (!MissionsOpen(state)) return state.Tutorial ? Pending(state, ObjectiveTrack.Tutorial).Take(1) : [];
        return MissionTracks.SelectMany(track => Pending(state, track).Take(track == ObjectiveTrack.Short ? state.Config.Balance.Missions.ShortAtOnce : 1));
    }

    private static IEnumerable<ObjectiveDef> Pending(GameState state, ObjectiveTrack track) =>
        state.Config.Objectives.Where(o => o.Track == track && !state.CompletedObjectives.Contains(o.Id) && IsPossible(state, o));

    /// <summary>The maps of the first versions have neither rivers nor drums: nobody is asked for what they cannot do.</summary>
    private static bool IsPossible(GameState state, ObjectiveDef o) => o.Condition switch
    {
        ObjectiveCondition.DrumsRemoved => state.Stats.DrumsRemoved + state.Grid.Drums.Count >= o.Target,
        ObjectiveCondition.BuildingBuilt or ObjectiveCondition.BuildingWorking when o.Subject is { } id && state.Config.Building(id) is { } def =>
            def.Bridge ? state.Grid.HasWater : !(def.Riverside || def.StorageOf(ResourceType.RawWater) > 0) || state.Grid.HasRiver,
        _ => true,
    };

    public static void Step(GameState state, List<SimEvent> events)
    {
        if (!MissionsOpen(state))
        {
            // In any order: nobody has to wait for a step to do the next one.
            foreach (var step in Pending(state, ObjectiveTrack.Tutorial).Where(o => Progress(state, o) >= o.Target).ToList())
            {
                state.CompletedObjectives.Add(step.Id);
                if (state.Tutorial) events.Add(new SimEvent(SimEventType.TutorialStepDone, Text: step.Id));
            }
            if (!MissionsOpen(state)) return;
            state.Tutorial = false;
            events.Add(new SimEvent(SimEventType.MissionsOpened));
            return;
        }

        foreach (var objective in Active(state).ToList())
        {
            if (Progress(state, objective) < objective.Target) continue;
            state.CompletedObjectives.Add(objective.Id);
            state.Economy.Grant(objective.Reward);
            events.Add(new SimEvent(SimEventType.ObjectiveCompleted, Text: objective.Id));
        }
    }

    public static double Progress(GameState state, ObjectiveDef o) => Measure(state, o.Condition, o.Subject);

    /// <summary>How far the colony has got in something that can be asked of it.</summary>
    public static double Measure(GameState state, ObjectiveCondition condition, string? subject) => condition switch
    {
        ObjectiveCondition.SiteMeasured => SitePercent(state, cell => state.Grid.Measured[cell]),
        ObjectiveCondition.SiteCleaned => SitePercent(state, cell => state.Grid.Reclaimed[cell] && !state.Grid.Debris[cell]),
        ObjectiveCondition.PowerSourceBuilt => state.Buildings.Count(b => b.Completed && b.Def.Produces.ContainsKey(ResourceType.Energy)),
        ObjectiveCondition.BuildingBuilt => state.Buildings.Count(b => b.Def.Id == subject && b.Completed),
        ObjectiveCondition.BuildingWorking => state.Buildings.Count(b => b.Def.Id == subject && b.Efficiency > 0),
        ObjectiveCondition.Population => state.Colonists.Count,
        ObjectiveCondition.ReclaimedPercent => state.Grid.ReclaimedPercent,
        ObjectiveCondition.Beds => state.Beds,
        ObjectiveCondition.Arrivals => state.Stats.Arrivals,
        ObjectiveCondition.HotspotsRemoved => state.Stats.HotspotsRemoved,
        ObjectiveCondition.DrumsRemoved => state.Stats.DrumsRemoved,
        ObjectiveCondition.MinesOpened => state.MinesOpened,
        ObjectiveCondition.OreDelivered => state.Stats.OreDelivered,
        ObjectiveCondition.CrateOpened => state.Buildings.Any(b => b.Def.Crate && !b.Opened) ? 0 : 1,
        ObjectiveCondition.Furnished => state.Buildings.Where(b => b.Completed).Sum(b => b.Furniture.Count(f => f.Def.Id == subject)),
        ObjectiveCondition.Stability => state.Stability,
        ObjectiveCondition.ResourceProduced => state.Stats.Produced.GetValueOrDefault(Enum.Parse<ResourceType>(subject!, ignoreCase: true)),
        ObjectiveCondition.Day => state.Day,
        ObjectiveCondition.RaidsRepelled => state.Stats.RaidsRepelled,
        ObjectiveCondition.Buildings => state.Buildings.Count(b => b is { Completed: true, Def: { Buildable: true, DragPlace: false } }),
        ObjectiveCondition.AdvancedBuilt => state.Buildings.Where(b => b is { Completed: true, Def.Blueprint: > 0 }).DistinctBy(b => b.Def.Id).Count(),
        _ => throw new ArgumentOutOfRangeException(nameof(condition)),
    };

    /// <summary>Share, from 0 to 100, of the place chosen for the first buildings.</summary>
    private static double SitePercent(GameState state, Func<int, bool> done)
    {
        var (site, grid) = (state.Sector.Site, state.Grid);
        var (total, ready) = (0, 0);
        for (var y = state.Sector.StartY + site.Dy; y < state.Sector.StartY + site.Dy + site.Height; y++)
            for (var x = state.Sector.StartX + site.Dx; x < state.Sector.StartX + site.Dx + site.Width; x++)
            {
                if (!grid.Contains(x, y) || !grid.IsLand(grid.Index(x, y))) continue;
                total++;
                if (done(grid.Index(x, y))) ready++;
            }
        return total == 0 ? 100 : 100.0 * ready / total;
    }
}
