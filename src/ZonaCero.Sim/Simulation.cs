using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim;

/// <summary>
/// The game without graphics. Advances in fixed ticks and receives the player's orders.
/// Same seed and same orders at the same ticks = same game.
/// </summary>
public sealed class Simulation
{
    private readonly ColonistSystem _colonists = new();
    private readonly List<SimEvent> _events = [];
    private readonly double _dt;
    private readonly int _fieldTicks;
    private readonly int _dustTicks;

    public Simulation(GameState state)
    {
        State = state;
        var balance = state.Config.Balance;
        _dt = 1.0 / balance.TicksPerSecond;
        _fieldTicks = Math.Max(1, (int)Math.Round(balance.Radiation.FieldUpdateSeconds * balance.TicksPerSecond));
        _dustTicks = Math.Max(1, (int)Math.Round(balance.Dust.StepSeconds * balance.TicksPerSecond));
        Alerts = AlertSystem.Evaluate(state);
    }

    public GameState State { get; }
    public IReadOnlyList<Alert> Alerts { get; private set; }
    public double TickSeconds => _dt;

    public static Simulation NewGame(GameConfig config, ulong seed)
    {
        var rng = new Rng(seed);
        var sector = config.Sectors[0];
        var state = new GameState { Config = config, Sector = sector, Grid = SectorGenerator.Generate(sector, rng), Rng = rng };
        state.Wind.Start(config.Balance.Wind, rng);

        foreach (var start in sector.StartBuildings)
        {
            var def = config.Building(start.Id);
            state.Buildings.Add(new Building
            {
                Id = state.NextBuildingId++, Def = def, Paid = [], BuiltSeconds = def.BuildSeconds,
                X = sector.StartX + start.Dx, Y = sector.StartY + start.Dy,
            });
        }
        state.OnBuildingsChanged();

        foreach (var (type, amount) in config.Balance.Start.Resources) state.Economy.SetStock(type, amount);
        for (var i = 0; i < config.Balance.Start.Colonists; i++)
            ArrivalSystem.AddColonist(state, sector.StartX - 2 + i, sector.StartY + 3);

        for (var cell = 0; cell < state.Grid.Count; cell++)
        {
            TerrainSystem.UpdateReclaimed(state, cell);
            // Cells that were never dirty do not pay for being cleaned.
            state.Grid.Salvaged[cell] = state.Grid.Reclaimed[cell] && !state.Grid.Debris[cell];
        }
        RadiationSystem.UpdateDose(state);
        return new Simulation(state);
    }

    /// <summary>One fixed step. The order of the systems is part of the rules of the game.</summary>
    public void Tick()
    {
        if (State.GameOver) return;
        State.Tick++;
        State.MeasureCooldown = Math.Max(0, State.MeasureCooldown - _dt);
        State.CleanCooldown = Math.Max(0, State.CleanCooldown - _dt);

        if (State.Tick % _dustTicks == 0)
        {
            var step = _dustTicks * _dt;
            State.Wind.Step(State.Config.Balance.Wind, State.Rng, step);
            DustSystem.Step(State, step);
            TerrainSystem.Step(State, step);
        }
        if (State.Tick % _fieldTicks == 0) RadiationSystem.UpdateDose(State);

        ProductionSystem.Step(State, _dt);
        _colonists.Step(State, _dt, _events);

        if (State.Tick % State.Config.Balance.TicksPerSecond == 0)
        {
            ProductionSystem.LeakWaste(State, 1);
            ArrivalSystem.Step(State, 1, _events);
            ObjectiveSystem.Step(State, _events);
            Alerts = AlertSystem.Evaluate(State);
        }
        State.Economy.Flows.Advance(_dt);

        if (State.Colonists.Count == 0)
        {
            State.GameOver = true;
            _events.Add(new SimEvent(SimEventType.GameLost));
        }
    }

    /// <summary>Events since the last call.</summary>
    public List<SimEvent> DrainEvents()
    {
        var events = new List<SimEvent>(_events);
        _events.Clear();
        return events;
    }

    // ---- Orders of the player ----

    public CommandResult Measure(int x, int y)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (!State.Grid.Contains(x, y)) return new(Refusal.OutOfMap);
        if (State.MeasureCooldown > 0) return new(Refusal.TooSoon);
        var tools = State.Config.Balance.Tools;
        foreach (var cell in State.Grid.CellsWithin(State.Grid.Index(x, y), tools.MeasureRadius))
        {
            if (State.Grid.Measured[cell]) continue;
            State.Grid.Measured[cell] = true;
            State.Grid.MeasuredCount++;
        }
        State.MeasureCooldown = tools.MeasureCooldownSeconds;
        return CommandResult.Success;
    }

    public CommandResult CanClean(int x, int y)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (!State.Grid.Contains(x, y)) return new(Refusal.OutOfMap);
        var cell = State.Grid.Index(x, y);
        if (!State.Grid.Measured[cell]) return new(Refusal.NotMeasured);
        if (!Decontamination.IsDirty(State, cell)) return new(Refusal.AlreadyClean);
        if (State.Economy.Fill(ResourceType.Waste) >= State.Config.Balance.Waste.ManualStopsAtFill)
            return new(Refusal.WasteFull);
        return CommandResult.Success;
    }

    public CommandResult CleanManually(int x, int y)
    {
        var check = CanClean(x, y);
        if (!check.Ok) return check;
        if (State.CleanCooldown > 0) return new(Refusal.TooSoon);
        var cell = State.Grid.Index(x, y);
        var wasReclaimed = State.Grid.Reclaimed[cell];
        Decontamination.Clean(State, cell, State.Config.Balance.Tools.ManualCleanPower, byColonist: false);
        if (State.Grid.Reclaimed[cell] && !wasReclaimed) _events.Add(new SimEvent(SimEventType.CellReclaimed, Cell: cell));
        State.CleanCooldown = State.Config.Balance.Tools.ManualCleanIntervalSeconds;
        return CommandResult.Success;
    }

    /// <summary>Marks or unmarks a rectangle for the colonists to clean. Returns how many cells changed.</summary>
    public int MarkForCleaning(int x1, int y1, int x2, int y2, bool marked)
    {
        var changed = 0;
        for (var y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
            for (var x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
            {
                if (!State.Grid.Contains(x, y)) continue;
                var cell = State.Grid.Index(x, y);
                var value = marked && State.Grid.Measured[cell] && Decontamination.IsWorthMarking(State, cell);
                if (State.Grid.Marked[cell] == value) continue;
                State.Grid.Marked[cell] = value;
                changed++;
            }
        return changed;
    }

    public Dictionary<ResourceType, double> CostOf(BuildingDef def) => Economy.CostOf(def, State.CountOf(def.Id));

    public CommandResult CanPlace(BuildingDef def, int x, int y)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        var grid = State.Grid;
        var worst = RadiationLevel.Safe;
        for (var cy = y; cy < y + def.Height; cy++)
            for (var cx = x; cx < x + def.Width; cx++)
            {
                if (!grid.Contains(cx, cy)) return new(Refusal.OutOfMap);
                var cell = grid.Index(cx, cy);
                if (grid.BuildingAt[cell] >= 0) return new(Refusal.Occupied);
                if (!grid.Measured[cell]) return new(Refusal.NotMeasured);
                if (grid.HotspotAt(cell) is not null) return new(Refusal.Hotspot);
                if (grid.Debris[cell]) return new(Refusal.Debris);
                var level = State.Config.Balance.Radiation.LevelOf(grid.Dose[cell]);
                if (level > worst) worst = level;
            }
        if (worst > def.MaxLevel) return new(Refusal.TooRadioactive, Level: def.MaxLevel);
        if (State.Economy.MissingFor(CostOf(def)) is { } missing) return new(Refusal.MissingResource, Missing: missing);
        return CommandResult.Success;
    }

    public CommandResult Place(BuildingDef def, int x, int y)
    {
        if (!def.Buildable) throw new ArgumentException($"'{def.Id}' cannot be built by the player.", nameof(def));
        var check = CanPlace(def, x, y);
        if (!check.Ok) return check;
        var cost = CostOf(def);
        State.Economy.Pay(cost);
        State.Buildings.Add(new Building { Id = State.NextBuildingId++, Def = def, X = x, Y = y, Paid = cost });
        for (var cy = y; cy < y + def.Height; cy++)
            for (var cx = x; cx < x + def.Width; cx++)
                State.Grid.Tree[State.Grid.Index(cx, cy)] = false;
        State.OnBuildingsChanged();
        return CommandResult.Success;
    }

    /// <summary>Returns everything if it was not finished, and a part of it if it was.</summary>
    public CommandResult Demolish(int buildingId)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (State.BuildingById(buildingId) is not { Def.Demolishable: true } building) return new(Refusal.NotDemolishable);
        State.Economy.Grant(building.Paid, building.Completed ? State.Config.Balance.Tools.DemolishRefund : 1);
        State.Buildings.Remove(building);
        State.OnBuildingsChanged();
        return CommandResult.Success;
    }

    public void SetEnabled(int buildingId, bool enabled)
    {
        if (State.BuildingById(buildingId) is { } building) building.Enabled = enabled;
    }

    /// <param name="priority">0 = never, 1 to 3 = low to high.</param>
    public void SetPriority(JobType job, int priority)
    {
        if (State.Priorities.ContainsKey(job)) State.Priorities[job] = Math.Clamp(priority, 0, 3);
    }
}
