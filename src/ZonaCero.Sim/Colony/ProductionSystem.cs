using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Power, production and consumption of the buildings, and leaks from overflowing waste.</summary>
public static class ProductionSystem
{
    /// <summary>A building works only if it is linked, side by side or through corridors, to the shelter.</summary>
    public static void RebuildConnections(GameState state)
    {
        var grid = state.Grid;
        foreach (var b in state.Buildings) b.Connected = !b.Def.NeedsConnection;

        var pending = new Queue<Building>();
        // The first building is always the shelter.
        if (state.Buildings.Count > 0)
        {
            state.Buildings[0].Connected = true;
            pending.Enqueue(state.Buildings[0]);
        }

        while (pending.Count > 0)
        {
            var b = pending.Dequeue();
            for (var x = b.X; x < b.X + b.Def.Width; x++) { Visit(x, b.Y - 1); Visit(x, b.Y + b.Def.Height); }
            for (var y = b.Y; y < b.Y + b.Def.Height; y++) { Visit(b.X - 1, y); Visit(b.X + b.Def.Width, y); }
        }

        void Visit(int x, int y)
        {
            if (!grid.Contains(x, y)) return;
            var next = state.BuildingAt(grid.Index(x, y));
            // Under construction it does not pass anything on.
            if (next is null || next.Connected || !next.Completed) return;
            next.Connected = true;
            pending.Enqueue(next);
        }
    }

    public static void Step(GameState state, double dt)
    {
        var economy = state.Economy;
        var minutes = dt / 60;
        var crew = CrewEfficiency(state);

        // 1. How much each building could do with its workers.
        double produced = 0, demanded = 0;
        foreach (var b in state.Buildings)
        {
            b.Efficiency = Potential(state, b, crew.GetValueOrDefault(b.Id));
            produced += b.Efficiency * b.Def.Produces.GetValueOrDefault(ResourceType.Energy) * minutes;
            demanded += b.Efficiency * b.Def.Consumes.GetValueOrDefault(ResourceType.Energy) * minutes;
        }

        // 2. If there is not enough power, everyone slows down alike.
        var available = economy.Stock(ResourceType.Energy) + produced;
        var power = demanded <= available || demanded <= 0 ? 1 : available / demanded;

        // 3. Generation first, so that this tick's energy can be used in this tick.
        foreach (var b in state.Buildings)
            if (b.Efficiency > 0 && b.Def.Produces.TryGetValue(ResourceType.Energy, out var energy))
                economy.AddUnlimited(ResourceType.Energy, energy * b.Efficiency * minutes, b.Def.Id);

        foreach (var b in state.Buildings)
        {
            if (b.Efficiency <= 0) continue;
            var usesPower = b.Def.Consumes.ContainsKey(ResourceType.Energy);
            if (usesPower) b.Efficiency *= power;

            var inputs = 1.0;
            foreach (var (type, rate) in b.Def.Consumes)
                if (type != ResourceType.Energy)
                {
                    var needed = rate * b.Efficiency * minutes;
                    if (needed > 0) inputs = Math.Min(inputs, economy.Stock(type) / needed);
                }
            b.Efficiency *= inputs;

            foreach (var (type, rate) in b.Def.Consumes)
                economy.Take(type, rate * b.Efficiency * minutes, b.Def.Id);
            foreach (var (type, rate) in b.Def.Produces)
                if (type != ResourceType.Energy)
                    economy.Add(type, rate * b.Efficiency * minutes, b.Def.Id);

            if (inputs < 0.05) b.Status = BuildingStatus.NoInput;
            else if (usesPower && power < 0.05) b.Status = BuildingStatus.NoPower;
            else if (usesPower && power < 0.99) b.Status = BuildingStatus.LowPower;
        }

        // Batteries hold what they hold.
        economy.SetStock(ResourceType.Energy,
            Math.Min(economy.Stock(ResourceType.Energy), economy.Capacity(ResourceType.Energy)));
    }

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

    private static Dictionary<int, double> CrewEfficiency(GameState state)
    {
        var crew = new Dictionary<int, double>();
        foreach (var c in state.Colonists)
            if (c.Job == JobType.Operate && c.Arrived)
                crew[c.Target] = crew.GetValueOrDefault(c.Target) + ColonistSystem.Efficiency(state, c);
        return crew;
    }

    /// <summary>Efficiency before looking at power and inputs. Also sets the status.</summary>
    private static double Potential(GameState state, Building b, double crew)
    {
        if (!b.Completed) { b.Status = BuildingStatus.UnderConstruction; return 0; }
        if (!b.Enabled) { b.Status = BuildingStatus.Disabled; return 0; }
        if (!b.Connected) { b.Status = BuildingStatus.Disconnected; return 0; }

        UpdateOutputBlocked(state, b);
        if (b.OutputBlocked) { b.Status = BuildingStatus.StorageFull; return 0; }

        b.Status = BuildingStatus.Working;
        if (b.Def.Workers == 0) return 1;
        if (crew <= 0) { b.Status = BuildingStatus.NoWorkers; return 0; }
        return Math.Min(1, crew / b.Def.Workers);
    }

    private static void UpdateOutputBlocked(GameState state, Building b)
    {
        // Compactors have no product: what stops them is running out of waste.
        if (b.Def.Consumes.ContainsKey(ResourceType.Waste))
        {
            var waste = state.Economy.Stock(ResourceType.Waste);
            b.OutputBlocked = b.OutputBlocked ? waste < 3 : waste <= 0.01;
            return;
        }

        var limit = b.OutputBlocked ? 0.9 : 0.9999;
        var hasOutput = false;
        foreach (var type in b.Def.Produces.Keys)
        {
            if (type == ResourceType.Energy) return;
            hasOutput = true;
            if (state.Economy.Fill(type) < limit) { b.OutputBlocked = false; return; }
        }
        b.OutputBlocked = hasOutput;
    }
}
