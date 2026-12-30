using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Power, production and consumption of the buildings, and leaks from overflowing waste.</summary>
public static class ProductionSystem
{
    /// <summary>
    /// Buildings side by side or joined by corridors form a group. The largest one is the base, and only what belongs to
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
                for (var x = b.X; x < b.X + b.Def.Width; x++) { Visit(x, b.Y - 1); Visit(x, b.Y + b.Def.Height); }
                for (var y = b.Y; y < b.Y + b.Def.Height; y++) { Visit(b.X - 1, y); Visit(b.X + b.Def.Width, y); }
            }
            // With the same area, the oldest wins.
            if (group.Sum(b => b.Def.Width * b.Def.Height) is var area && area <= bestArea) continue;
            (best, bestArea) = (group, area);

            void Visit(int x, int y)
            {
                if (grid.Contains(x, y) && state.BuildingAt(grid.Index(x, y)) is { Completed: true, Def.NeedsConnection: true } next && seen.Add(next))
                    group.Add(next);
            }
        }
        foreach (var b in best) b.Connected = true;
    }

    public static void Step(GameState state, double dt)
    {
        var economy = state.Economy;
        var minutes = dt / 60;
        var crew = CrewEfficiency(state);

        WearOut(state, minutes);
        state.GuardsOnDuty = state.Colonists.Count(c => c is { Job: JobType.Operate, Arrived: true, Role: Role.Guard }
            && state.BuildingById(c.Target) is { Def.Security: true, WantsWorkers: true });

        // 1. How much each building could do with its workers.
        double produced = 0, demanded = 0;
        foreach (var b in state.Buildings)
        {
            b.Efficiency = Potential(state, b, crew.GetValueOrDefault(b.Id));
            produced += b.Efficiency * b.Produces.GetValueOrDefault(ResourceType.Energy) * minutes;
            demanded += b.Efficiency * b.Consumes.GetValueOrDefault(ResourceType.Energy) * minutes;
        }

        // 2. If there is not enough power, everyone slows down alike.
        var available = economy.Stock(ResourceType.Energy) + produced;
        var power = demanded <= available || demanded <= 0 ? 1 : available / demanded;
        state.PowerSupply = power;

        // 3. Generation first, so that this tick's energy can be used in this tick.
        foreach (var b in state.Buildings)
            if (b.Efficiency > 0 && b.Produces.TryGetValue(ResourceType.Energy, out var energy))
                economy.AddUnlimited(ResourceType.Energy, energy * b.Efficiency * minutes, b.Def.Id);

        foreach (var b in state.Buildings)
        {
            if (b.Efficiency <= 0) continue;
            var usesPower = b.Consumes.ContainsKey(ResourceType.Energy);
            if (usesPower) b.Efficiency *= power;

            var inputs = 1.0;
            // With little water, the crops get it before the workshops and the pumps.
            var growsFood = b.Produces.ContainsKey(ResourceType.Food);
            foreach (var (type, rate) in b.Consumes)
                if (type != ResourceType.Energy)
                {
                    var needed = rate * b.Efficiency * minutes;
                    if (needed > 0) inputs = Math.Min(inputs, Math.Max(0, economy.Stock(type) - ReserveFor(state, type) * (growsFood ? 0.5 : 1)) / needed);
                }
            b.Efficiency *= inputs;

            foreach (var (type, rate) in b.Consumes)
                economy.Take(type, rate * b.Efficiency * minutes, b.Def.Id);
            foreach (var (type, rate) in b.Produces)
                if (type != ResourceType.Energy)
                    state.Stats.Produced[type] = state.Stats.Produced.GetValueOrDefault(type)
                        + economy.Add(type, rate * b.Efficiency * minutes, b.Def.Id);

            if (inputs < 0.05) b.Status = BuildingStatus.NoInput;
            else if (usesPower && power < 0.05) b.Status = BuildingStatus.NoPower;
            else if (usesPower && power < 0.99) b.Status = BuildingStatus.LowPower;
        }

        var breathing = state.Buildings.Sum(b => b.Def.OxygenFor * b.Efficiency);
        state.OxygenCoverage = Math.Min(1, breathing / Math.Max(1, state.Colonists.Count));

        // Batteries hold what they hold.
        economy.SetStock(ResourceType.Energy,
            Math.Min(economy.Stock(ResourceType.Energy), economy.Capacity(ResourceType.Energy)));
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

        var stores = state.Buildings.Where(b => b.Completed && b.Def.StorageOf(ResourceType.Waste) > 0).ToList();
        if (stores.Count == 0) return;
        var leaked = economy.Take(ResourceType.Waste, overflow * Math.Min(1, config.LeakPerSecond * dt), "leak");
        foreach (var store in stores)
        {
            var cells = state.Grid.CellsWithin(
                state.Grid.Index((int)store.CenterX, (int)store.CenterY), config.LeakRadius).ToList();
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

    private static bool IsEssential(BuildingDef def) => def.Produces.ContainsKey(ResourceType.Energy) || def.Produces.ContainsKey(ResourceType.Water);

    private static Dictionary<int, double> CrewEfficiency(GameState state)
    {
        var crew = new Dictionary<int, double>();
        foreach (var c in state.Colonists)
            if (c.Job == JobType.Operate && c.Arrived && state.BuildingById(c.Target) is { } b)
                crew[c.Target] = crew.GetValueOrDefault(c.Target) + ColonistSystem.EfficiencyAs(state, c, b.Role);
        return crew;
    }

    /// <summary>Efficiency before looking at power and inputs. Also sets the status.</summary>
    private static double Potential(GameState state, Building b, double crew)
    {
        if (!b.Completed) { b.Status = BuildingStatus.UnderConstruction; return 0; }
        if (!b.Enabled) { b.Status = BuildingStatus.Disabled; return 0; }
        if (b.Def.Mine)
        {
            b.Status = !state.IsExplored(b) ? BuildingStatus.Unexplored
                : state.Economy.Fill(ResourceType.Ore) >= 0.98 ? BuildingStatus.StorageFull
                : state.Colonists.Any(c => c.Job == JobType.Mine && c.Target == b.Id && c.Arrived) ? BuildingStatus.Working : BuildingStatus.NoWorkers;
            return 0;
        }
        if (!b.Connected) { b.Status = BuildingStatus.Disconnected; return 0; }

        var condition = ConditionFactor(state, b);
        if (condition <= 0) { b.Status = BuildingStatus.Broken; return 0; }

        UpdateOutputBlocked(state, b);
        if (b.OutputBlocked) { b.Status = BuildingStatus.StorageFull; return 0; }

        b.Status = BuildingStatus.Working;
        if (b.Def.Workers == 0) return condition;
        if (crew <= 0) { b.Status = BuildingStatus.NoWorkers; return 0; }
        return condition * Math.Min(1, crew / b.Def.Workers);
    }

    private static void UpdateOutputBlocked(GameState state, Building b)
    {
        // Compactors have no product: what stops them is running out of waste.
        if (b.Consumes.ContainsKey(ResourceType.Waste))
        {
            var waste = state.Economy.Stock(ResourceType.Waste);
            b.OutputBlocked = b.OutputBlocked ? waste < 3 : waste <= 0.01;
            return;
        }

        var limit = b.OutputBlocked ? 0.9 : 0.9999;
        var hasOutput = false;
        foreach (var type in b.Produces.Keys)
        {
            if (type == ResourceType.Energy) return;
            hasOutput = true;
            if (state.Economy.Fill(type) < limit) { b.OutputBlocked = false; return; }
        }
        b.OutputBlocked = hasOutput;
    }
}
