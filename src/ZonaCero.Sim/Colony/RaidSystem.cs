namespace ZonaCero.Sim.Colony;

/// <summary>A group of looters that comes from outside for the supplies. They take things; they do not attack people.</summary>
public sealed class Raid
{
    /// <summary>Seconds until the next group sets out.</summary>
    public double NextIn { get; set; }
    /// <summary>People in the group. 0 = nobody around.</summary>
    public int Size { get; set; }
    public List<int> Path { get; set; } = [];
    /// <summary>Cells walked along the path, backwards when leaving.</summary>
    public double Progress { get; set; }
    public bool Leaving { get; set; }
    public bool Active => Size > 0;
}

/// <summary>Armed guards on duty are enough to turn them back, without a shot.</summary>
public static class RaidSystem
{
    /// <summary>Guards needed to turn a group back.</summary>
    public static int GuardsNeeded(GameState state, int size) => (int)Math.Ceiling(size / state.Config.Balance.Raids.LootersPerGuard);

    /// <summary>Each guard needs a weapon of their own.</summary>
    public static int ArmedGuards(GameState state) => Math.Min(state.GuardsOnDuty, (int)Math.Ceiling(state.Economy.Stock(ResourceType.Weapons) - 1e-9));

    public static int SizeFor(GameState state) => (int)Math.Min(state.Config.Balance.Raids.MaxSize, 2 + state.Colonists.Count / state.Config.Balance.Raids.PeoplePerLooter);

    public static (double X, double Y) Position(GameState state)
    {
        var raid = state.Raid;
        var index = Math.Clamp((int)raid.Progress, 0, raid.Path.Count - 1);
        var next = Math.Min(index + 1, raid.Path.Count - 1);
        var part = Math.Clamp(raid.Progress - index, 0, 1);
        double x = state.Grid.X(raid.Path[index]), y = state.Grid.Y(raid.Path[index]);
        return (x + (state.Grid.X(raid.Path[next]) - x) * part, y + (state.Grid.Y(raid.Path[next]) - y) * part);
    }

    public static void Step(GameState state, double dt, List<SimEvent> events)
    {
        var raid = state.Raid;
        var config = state.Config.Balance.Raids;
        if (!raid.Active)
        {
            raid.NextIn -= dt;
            if (raid.NextIn <= 0) Start(state, events);
            return;
        }

        raid.Progress += (raid.Leaving ? -1 : 1) * config.SpeedCellsPerSecond * dt;
        if (raid.Leaving)
        {
            if (raid.Progress > 0) return;
            (raid.Size, raid.Path, raid.Leaving, raid.Progress) = (0, [], false, 0);
            raid.NextIn = state.Rng.Range(config.MinGapSeconds, config.MaxGapSeconds);
            return;
        }

        var left = raid.Path.Count - 1 - raid.Progress;
        if (left <= config.WatchCells && ArmedGuards(state) >= GuardsNeeded(state, raid.Size))
        {
            raid.Leaving = true;
            state.Stats.RaidsRepelled++;
            // The weapons also need maintenance.
            state.Economy.Take(ResourceType.Weapons, config.WeaponWear * GuardsNeeded(state, raid.Size), "security");
            events.Add(new SimEvent(SimEventType.RaidRepelled, Amount: raid.Size));
        }
        else if (left <= 0) Steal(state, events);
    }

    private static void Start(GameState state, List<SimEvent> events)
    {
        var entrances = ArrivalSystem.Entrances(state).ToList();
        if (entrances.Count == 0)
        {
            state.Raid.NextIn = state.Config.Balance.Raids.MinGapSeconds;
            return;
        }
        // They go for the biggest store there is.
        var target = state.Buildings.LastOrDefault(b => b.Completed && b.Def.Id == "depot" && IsReachable(b))
            ?? state.Buildings.Find(b => b.Completed && b.StorageOf(ResourceType.Scrap) > 0 && IsReachable(b));
        var goal = target is null ? state.CampCell : state.Grid.Index((int)target.CenterX, (int)target.CenterY);
        var raid = state.Raid;
        raid.Path = new Pathfinder().Find(state, entrances[state.Rng.Range(0, entrances.Count)], goal);
        // They stop outside, next to the wall.
        var outside = target is null ? -1 : raid.Path.FindIndex(cell => state.Grid.BuildingAt[cell] == target.Id);
        if (outside > 1) raid.Path.RemoveRange(outside, raid.Path.Count - outside);
        (raid.Size, raid.Progress, raid.Leaving) = (SizeFor(state), 0, false);
        events.Add(new SimEvent(SimEventType.RaidSpotted, Amount: raid.Size));

        bool IsReachable(Building b) => state.Grid.Zone[state.Grid.Index((int)b.CenterX, (int)b.CenterY)] == state.HomeZone;
    }

    private static void Steal(GameState state, List<SimEvent> events)
    {
        var config = state.Config.Balance.Raids;
        var share = AlarmSystem.StoresLocked(state) ? state.Config.Balance.Alarm.LockedStealShare : config.StealShare;
        state.Raid.Leaving = true;
        state.Stats.Robberies++;
        state.Shock += state.Config.Balance.Stability.ShockPerRobbery;
        foreach (var type in config.Steals)
            state.Economy.Pay(new Dictionary<ResourceType, double> { [type] = state.Economy.Stock(type) * share });
        events.Add(new SimEvent(SimEventType.RaidStole, Amount: share * 100));
    }
}
