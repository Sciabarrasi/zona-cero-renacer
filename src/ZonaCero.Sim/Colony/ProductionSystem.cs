using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Power, production and consumption of the buildings, and leaks from overflowing waste.</summary>
public static class ProductionSystem
{
    /// <summary>
    /// Buildings side by side or joined by corridors or cables form a group. The largest one is the base, and only what belongs to
    /// it works. There is no centre: the first building that is finished is already a base.
    /// </summary>
    public static void RebuildConnections(GameState state)
    {
        var grid = state.Grid;
        foreach (var b in state.Buildings) b.Connected = !b.Def.NeedsConnection;

        var seen = new HashSet<Building>();
        List<Building> best = [];
        var bestArea = 0;
        foreach (var first in state.Buildings)
        {
            // Under construction it does not pass anything on.
            if (!first.Def.NeedsConnection || !first.Completed || !seen.Add(first)) continue;
            List<Building> group = [first];
            for (var i = 0; i < group.Count; i++)
            {
                var b = group[i];
                for (var x = b.X; x < b.X + b.Width; x++) { Visit(x, b.Y - 1); Visit(x, b.Y + b.Height); }
                for (var y = b.Y; y < b.Y + b.Height; y++) { Visit(b.X - 1, y); Visit(b.X + b.Width, y); }
                foreach (var cable in state.Cables)
                    if (cable.Reaches(b.Id)) Add(state.BuildingById(cable.Other(b.Id)));
            }
            // With the same area, the oldest wins.
            if (group.Sum(b => b.Area) is var area && area <= bestArea) continue;
            (best, bestArea) = (group, area);

            void Visit(int x, int y)
            {
                if (grid.Contains(x, y)) Add(state.BuildingAt(grid.Index(x, y)));
            }

            void Add(Building? next)
            {
                if (next is { Completed: true, Def.NeedsConnection: true } && seen.Add(next)) group.Add(next);
            }
        }
        foreach (var b in best) b.Connected = true;
    }

    public static void Step(GameState state, double dt)
    {
        var economy = state.Economy;
        var minutes = dt / 60;
        // Power in kW during a time in hours gives kWh.
        var hours = dt / state.Config.Balance.HourSeconds;

        WearOut(state, minutes);
        DistributionSystem.Step(state);
        AssignCrews(state);

        // 1. How much each station could do with its workers.
        double produced = 0, vital = 0, rest = 0;
        foreach (var b in state.Buildings)
        {
            Prepare(state, b);
            foreach (var s in b.Stations)
            {
                produced += s.Efficiency * s.Produces.GetValueOrDefault(ResourceType.Energy);
                var asked = s.Efficiency * s.Consumes.GetValueOrDefault(ResourceType.Energy);
                if (IsVital(s)) vital += asked; else rest += asked;
            }
        }
        (state.PowerProduced, state.PowerDemand) = (produced, vital + rest);

        // 2. If there is not enough power, water, food and oxygen go first. Within each group, everyone slows down alike.
        var available = economy.Stock(ResourceType.Energy) + produced * hours;
        var vitalPower = vital * hours <= available || vital <= 0 ? 1 : available / (vital * hours);
        var left = available - vital * vitalPower * hours;
        var restPower = rest * hours <= left || rest <= 0 ? 1 : left / (rest * hours);
        state.PowerSupply = vital + rest <= 0 ? 1 : (vital * vitalPower + rest * restPower) / (vital + rest);

        // 3. Generation first, so that this tick's energy can be used in this tick.
        foreach (var b in state.Buildings)
            foreach (var s in b.Stations)
                if (s.Efficiency > 0 && s.Produces.TryGetValue(ResourceType.Energy, out var energy))
                    economy.AddUnlimited(ResourceType.Energy, energy * s.Efficiency * hours, b.Def.Id);

        foreach (var b in state.Buildings)
        {
            foreach (var s in b.Stations)
                if (s.Efficiency > 0) Run(state, s, IsVital(s) ? vitalPower : restPower, dt);
            Summarize(b);
        }

        var breathing = state.Buildings.Sum(b => b.Def.OxygenFor * b.Efficiency);
        state.OxygenCoverage = Math.Min(1, breathing / Math.Max(1, state.Colonists.Count));

        // The energy that nobody uses is kept only as far as the crate, the depots and the collectors can hold it.
        economy.SetStock(ResourceType.Energy,
            Math.Min(economy.Stock(ResourceType.Energy), economy.Capacity(ResourceType.Energy)));
    }

    /// <summary>What people cannot live without.</summary>
    public static bool IsVital(Station s) =>
        s.Building.Def.OxygenFor > 0 || s.Produces.ContainsKey(ResourceType.Water) || s.Produces.ContainsKey(ResourceType.RawWater) || s.Produces.ContainsKey(ResourceType.Food);

    /// <summary>Puts whoever is on duty in each building at its machines, the most urgent first.</summary>
    private static void AssignCrews(GameState state)
    {
        var crews = new Dictionary<int, List<Colonist>>();
        foreach (var c in state.Colonists)
            if (c is { Job: JobType.Operate, Arrived: true })
            {
                if (!crews.TryGetValue(c.Target, out var crew)) crews[c.Target] = crew = [];
                crew.Add(c);
            }

        state.GuardsOnDuty = 0;
        foreach (var b in state.Buildings)
        {
            var crew = crews.GetValueOrDefault(b.Id) ?? [];
            foreach (var s in b.Stations) s.Crew = 0;

            // One person looks after several crops at once.
            var care = b.Stations.Where(s => s.Care > 0 && s.IsOpen).ToList();
            if (care.Count > 0)
            {
                var gardeners = crew.Where(c => ColonistSystem.CanDo(state, c, care[0].Role)).Sum(c => ColonistSystem.EfficiencyAs(state, c, care[0].Role));
                var share = Math.Min(1, gardeners / care.Sum(s => s.Care));
                foreach (var s in care) s.Crew = share;
            }

            foreach (var s in b.Stations.Where(s => s.Workers > 0 && s.IsOpen).OrderBy(s => Urgency(state, s)).ToList())
                for (var post = 0; post < s.Workers; post++)
                {
                    var index = crew.FindIndex(c => ColonistSystem.CanDo(state, c, s.Role));
                    if (index < 0) break;
                    s.Crew += ColonistSystem.EfficiencyAs(state, crew[index], s.Role) / s.Workers;
                    if (s.Item is { Def.Security: true } && crew[index].Role == Role.Guard && b is { Completed: true, Connected: true, Enabled: true }) state.GuardsOnDuty++;
                    crew.RemoveAt(index);
                }
            foreach (var s in b.Stations) if (s.Item is not null) s.Item.Attended = s.Crew > 0;
        }
    }

    /// <summary>The lower, the sooner it gets somebody.</summary>
    private static double Urgency(GameState state, Station s)
    {
        var fill = s.Goods.Count == 0 ? 0 : s.Goods.Min(state.Economy.Fill);
        return fill - (s.Item is { Attended: true } ? 0.1 : 0) + (LacksInput(state, s) ? 10 : 0);
    }

    public static bool LacksInput(GameState state, Station s)
    {
        foreach (var type in s.Consumes.Keys)
            if (type != ResourceType.Energy && state.Economy.Stock(type) - ReserveFor(state, type) * ReserveShare(s) <= 0.02) return true;
        return false;
    }

    /// <summary>With little water, the crops get it before the workshops and the pumps.</summary>
    private static double ReserveShare(Station s) => s.Produces.ContainsKey(ResourceType.Food) ? 0.5 : 1;

    /// <summary>Works for one tick with the power there is.</summary>
    private static void Run(GameState state, Station s, double power, double dt)
    {
        var economy = state.Economy;
        var minutes = dt / 60;
        var usesPower = s.Consumes.ContainsKey(ResourceType.Energy);
        if (usesPower) s.Efficiency *= power;

        var inputs = 1.0;
        foreach (var (type, rate) in s.Consumes)
            if (type != ResourceType.Energy)
            {
                var needed = rate * s.Efficiency * minutes;
                if (needed > 0) inputs = Math.Min(inputs, Math.Max(0, economy.Stock(type) - ReserveFor(state, type) * ReserveShare(s)) / needed);
            }
        s.Efficiency *= inputs;

        var source = s.Building.Def.Id;
        foreach (var (type, rate) in s.Consumes)
            economy.Take(type, rate * s.Efficiency * (type == ResourceType.Energy ? dt / state.Config.Balance.HourSeconds : minutes), source);

        if (s.Item is { Def.CycleSeconds: > 0 } crop) Grow(state, crop, s.Efficiency * dt, minutes * s.Efficiency, source);
        else
            foreach (var (type, rate) in s.Produces)
                // The waste comes out whether it fits or not.
                if (type == ResourceType.Waste) economy.AddUnlimited(type, rate * s.Efficiency * minutes, source);
                else if (type != ResourceType.Energy)
                    Count(state, type, economy.Add(type, rate * s.Efficiency * minutes, source));

        if (inputs < 0.05) s.Status = BuildingStatus.NoInput;
        else if (usesPower && power < 0.05) s.Status = BuildingStatus.NoPower;
        else if (usesPower && power < 0.99) s.Status = BuildingStatus.LowPower;
    }

    /// <summary>Crops give everything at once, when they are ready. The balance shows their average instead.</summary>
    private static void Grow(GameState state, Furniture crop, double seconds, double minutes, string source)
    {
        crop.Growth += seconds / crop.Def.CycleSeconds;
        foreach (var (type, rate) in crop.Def.Produces) state.Economy.Flows.Record(type, source, rate * minutes);
        if (crop.Growth < 1) return;
        crop.Growth = 0;
        foreach (var (type, rate) in crop.Def.Produces)
            Count(state, type, state.Economy.AddQuietly(type, rate * crop.Def.CycleSeconds / 60));
    }

    private static void Count(GameState state, ResourceType type, double amount) =>
        state.Stats.Produced[type] = state.Stats.Produced.GetValueOrDefault(type) + amount;

    /// <summary>Overall state of a building, for the player.</summary>
    private static void Summarize(Building b)
    {
        if (b.Status != BuildingStatus.Working || b.Stations.Count == 0) return;
        var open = b.Stations.Where(s => s.Enabled).ToList();
        if (open.Count == 0) { b.Status = BuildingStatus.Disabled; b.Efficiency = 0; return; }
        b.Efficiency = open.Average(s => s.Efficiency);
        // If something works, the building works; if nothing does, the first reason that can be solved.
        b.Status = b.Efficiency > 0 && open.Any(s => s.Efficiency > 0 && s.Status is BuildingStatus.Working or BuildingStatus.LowPower)
            ? open.Any(s => s.Status == BuildingStatus.LowPower) ? BuildingStatus.LowPower : BuildingStatus.Working
            : open.Min(s => s.Status);
    }

    /// <summary>People drink and eat before any machine: this is a minute of what they need.</summary>
    public static double ReserveFor(GameState state, ResourceType type) => state.Colonists.Count * type switch
    {
        ResourceType.Water => state.Config.Balance.Colonists.WaterPerMinute,
        ResourceType.Food => state.Config.Balance.Colonists.FoodPerMinute,
        _ => 0,
    };

    /// <summary>What does not fit in the waste stores ends up on the ground around them.</summary>
    public static void LeakWaste(GameState state, double dt)
    {
        var config = state.Config.Balance.Waste;
        var economy = state.Economy;
        var overflow = economy.Stock(ResourceType.Waste) - economy.Capacity(ResourceType.Waste);
        if (overflow <= 0) return;

        var stores = state.Buildings.Where(b => b.Completed && b.StorageOf(ResourceType.Waste) > 0).ToList();
        if (stores.Count == 0) return;
        var leaked = economy.Take(ResourceType.Waste, overflow * Math.Min(1, config.LeakPerSecond * dt), "leak");
        foreach (var store in stores)
        {
            var cells = state.Grid.CellsWithin(
                state.Grid.Index((int)store.CenterX, (int)store.CenterY), config.LeakRadius).Where(state.Grid.IsLand).ToList();
            if (cells.Count == 0) continue;
            foreach (var cell in cells)
                state.Grid.Ground[cell] += leaked / config.WastePerContamination / stores.Count / cells.Count;
        }
    }

    /// <summary>Radiation ages the electronics, switched on or not.</summary>
    private static void WearOut(GameState state, double minutes)
    {
        var config = state.Config.Balance.Wear;
        foreach (var b in state.Buildings)
            if (b.Def.Electrical && b.Completed)
                b.Condition = Math.Max(0, b.Condition - minutes * (config.BasePerMinute
                    + config.PerDosePerMinute * state.Grid.Dose[state.Grid.Index((int)b.CenterX, (int)b.CenterY)]));
    }

    /// <summary>
    /// Performance according to the condition: full while it is decent, then it falls to zero. What gives energy
    /// or water never stops completely: with them, there is always a way to make the spare that repairs the rest.
    /// </summary>
    public static double ConditionFactor(GameState state, Building b) => !b.Def.Electrical ? 1
        : Math.Clamp(b.Condition / state.Config.Balance.Wear.WeakBelow, IsEssential(b.Def) ? state.Config.Balance.Wear.EssentialMinimum : 0, 1);

    private static bool IsEssential(BuildingDef def) => def.Produces.Keys.Any(type => type is ResourceType.Energy or ResourceType.Water or ResourceType.RawWater);

    /// <summary>Status of the building, and efficiency of its stations before looking at power and inputs.</summary>
    private static void Prepare(GameState state, Building b)
    {
        b.Status = Obstacle(state, b);
        b.Efficiency = 0;
        if (b.Status != BuildingStatus.Working)
        {
            foreach (var s in b.Stations) (s.Status, s.Efficiency) = (b.Status, 0);
            return;
        }
        b.Efficiency = ConditionFactor(state, b);
        var source = Daylight.OutputOf(state, b.Def.PowerSource);
        foreach (var s in b.Stations)
        {
            UpdateOutputBlocked(state, s);
            s.Efficiency = 0;
            if (!s.Enabled) s.Status = BuildingStatus.Disabled;
            else if (s.OutputBlocked) s.Status = BuildingStatus.StorageFull;
            else if (source <= 0) s.Status = b.Def.PowerSource == PowerSource.Sun ? BuildingStatus.NoSun : BuildingStatus.NoWind;
            else if (s.NeedsPeople && s.Crew <= 0) s.Status = BuildingStatus.NoWorkers;
            else (s.Status, s.Efficiency) = (BuildingStatus.Working, b.Efficiency * source * (s.UsesNetwork ? b.Service : 1) * (s.NeedsPeople ? Math.Min(1, s.Crew) : 1));
        }
    }

    /// <summary>What keeps the whole building from working, or Working if nothing does.</summary>
    private static BuildingStatus Obstacle(GameState state, Building b)
    {
        if (b.Def.Mine)
            return MiningSystem.PostOf(state, b) is not { Completed: true } ? MiningSystem.IsExhausted(b) ? BuildingStatus.Exhausted : BuildingStatus.NoPost
                : !b.Completed ? BuildingStatus.OpeningMine
                : b.OreLeft <= 0 ? BuildingStatus.Exhausted
                : state.Economy.Fill(ResourceType.Ore) >= 0.98 ? BuildingStatus.StorageFull
                : state.Colonists.Any(c => c.Job == JobType.Mine && c.Target == b.Id && c.Arrived) ? BuildingStatus.Working : BuildingStatus.NoWorkers;
        if (!b.Completed) return BuildingStatus.UnderConstruction;
        if (!b.Enabled) return BuildingStatus.Disabled;
        if (!b.Connected) return BuildingStatus.Disconnected;
        if (ConditionFactor(state, b) <= 0) return BuildingStatus.Broken;
        return b.Def.Interior && b.Furniture.Count == 0 ? BuildingStatus.Empty : BuildingStatus.Working;
    }

    private static void UpdateOutputBlocked(GameState state, Station s)
    {
        // Compactors have no product: what stops them is running out of waste.
        if (s.Consumes.ContainsKey(ResourceType.Waste))
        {
            var waste = state.Economy.Stock(ResourceType.Waste);
            s.OutputBlocked = s.OutputBlocked ? waste < 3 : waste <= 0.01;
            return;
        }

        var limit = s.OutputBlocked ? 0.9 : 0.9999;
        var hasOutput = false;
        foreach (var type in s.Goods)
        {
            if (type == ResourceType.Energy) return;
            hasOutput = true;
            if (state.Economy.Fill(type) < limit) { s.OutputBlocked = false; return; }
        }
        s.OutputBlocked = hasOutput;
    }
}
