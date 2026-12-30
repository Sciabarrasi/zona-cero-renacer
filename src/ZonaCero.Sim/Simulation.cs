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

    public static Simulation NewGame(GameConfig config, ulong seed, Difficulty difficulty)
    {
        var rng = new Rng(seed);
        var sector = config.Sectors[0];
        var (grid, mines) = SectorGenerator.Generate(sector, rng);
        var state = new GameState { Config = config, Sector = sector, Grid = grid, Rng = rng, Difficulty = difficulty };
        state.Rain.NextIn = config.Balance.Rain.FirstAfterSeconds;
        foreach (var (role, count) in config.Balance.Arrivals.DefaultRequest) state.Request[role] = count;
        state.Raid.NextIn = config.Balance.Raids.FirstAfterSeconds;
        state.Stability = config.Balance.Stability.Start;
        state.IntroPending = true;
        state.Wind.Start(config.Balance.Wind, rng);

        foreach (var start in sector.StartBuildings) AddFinished(config.Building(start.Id), sector.StartX + start.Dx, sector.StartY + start.Dy);
        foreach (var (x, y) in mines) AddFinished(config.Buildings.First(b => b.Mine), x, y);
        state.OnBuildingsChanged();

        foreach (var (type, amount) in config.Balance.Start.Resources) state.Economy.SetStock(type, amount);
        var placed = 0;
        foreach (var (role, count) in config.Balance.Start.Colonists[difficulty])
            for (var i = 0; i < count; i++, placed++)
                ArrivalSystem.AddColonist(state, sector.StartX - 2 + placed % 5, sector.StartY + 4 + placed / 5, role);

        for (var cell = 0; cell < state.Grid.Count; cell++)
        {
            TerrainSystem.UpdateReclaimed(state, cell);
            // Cells that were never dirty do not pay for being cleaned.
            state.Grid.Salvaged[cell] = state.Grid.Reclaimed[cell] && !state.Grid.Debris[cell];
        }
        RadiationSystem.UpdateDose(state);
        // Nothing is produced yet, but every building already knows its situation.
        ProductionSystem.Step(state, 0);
        return new Simulation(state);

        void AddFinished(BuildingDef def, int x, int y)
        {
            state.Buildings.Add(new Building
            {
                Id = state.NextBuildingId++, Def = def, Paid = new(def.Cost), BuiltSeconds = def.BuildSeconds, X = x, Y = y,
            });
            for (var cy = y; cy < y + def.Height; cy++)
                for (var cx = x; cx < x + def.Width; cx++)
                    grid.Debris[grid.Index(cx, cy)] = grid.Tree[grid.Index(cx, cy)] = false;
        }
    }

    /// <summary>One fixed step. The order of the systems is part of the rules of the game.</summary>
    public void Tick()
    {
        if (State.GameOver) return;
        State.Tick++;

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
        RaidSystem.Step(State, _dt, _events);
        SurveySystem.Step(State, _dt);

        if (State.Tick % State.Config.Balance.TicksPerSecond == 0)
        {
            RainSystem.Step(State, 1, _events);
            ProductionSystem.LeakWaste(State, 1);
            StabilitySystem.Step(State, 1);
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

    /// <summary>
    /// Asks the dosimetrists to measure a rectangle, rounded to whole blocks, or withdraws the order.
    /// Returns how many blocks changed.
    /// </summary>
    public int OrderSurvey(int x1, int y1, int x2, int y2, bool wanted)
    {
        if (!wanted)
            return State.Surveys.RemoveAll(s => s.X <= Math.Max(x1, x2) && s.Y <= Math.Max(y1, y2)
                && s.X + s.Width > Math.Min(x1, x2) && s.Y + s.Height > Math.Min(y1, y2));

        var grid = State.Grid;
        var size = State.Config.Balance.Survey.BlockCells;
        var changed = 0;
        for (var y = Math.Max(0, Math.Min(y1, y2)) / size * size; y <= Math.Min(grid.Height - 1, Math.Max(y1, y2)); y += size)
            for (var x = Math.Max(0, Math.Min(x1, x2)) / size * size; x <= Math.Min(grid.Width - 1, Math.Max(x1, x2)); x += size)
            {
                int width = Math.Min(size, grid.Width - x), height = Math.Min(size, grid.Height - y);
                if (State.Surveys.Any(s => s.X == x && s.Y == y) || !HasUnknown(x, y, width, height)) continue;
                State.Surveys.Add(new Survey { Id = State.NextSurveyId++, X = x, Y = y, Width = width, Height = height });
                changed++;
            }
        return changed;

        bool HasUnknown(int x, int y, int width, int height)
        {
            for (var cy = y; cy < y + height; cy++)
                for (var cx = x; cx < x + width; cx++)
                    if (!grid.Measured[grid.Index(cx, cy)]) return true;
            return false;
        }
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
                if (grid.Rock[cell]) return new(Refusal.Rock);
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
        // An unopened crate would be thrown away with everything inside.
        if (State.BuildingById(buildingId) is not { Def.Demolishable: true } building || building.Def.Crate && !building.Opened) return new(Refusal.NotDemolishable);
        if (building.Def.Crate && !CanRecycleCrate(building)) return new(Refusal.StillNeeded);
        State.Economy.Grant(building.Paid, building.Completed ? State.Config.Balance.Tools.DemolishRefund : 1);
        State.Buildings.Remove(building);
        State.OnBuildingsChanged();
        return CommandResult.Success;
    }

    /// <summary>Until there is somewhere else to keep each thing, the crate is the only store.</summary>
    public bool CanRecycleCrate(Building crate) =>
        crate.Def.Storage.Keys.All(type => State.Economy.Capacity(type) > crate.Def.StorageOf(type));

    public void SetEnabled(int buildingId, bool enabled)
    {
        if (State.BuildingById(buildingId) is { } building) building.Enabled = enabled;
    }

    /// <param name="priority">0 = never, 1 to 3 = low to high.</param>
    public void SetPriority(JobType job, int priority)
    {
        if (State.Priorities.ContainsKey(job)) State.Priorities[job] = Math.Clamp(priority, 0, 3);
    }

    /// <summary>People of a speciality wanted on the next flight. The total never exceeds the seats of the helicopter.</summary>
    public void SetRequest(Role role, int count)
    {
        var others = State.Request.Where(r => r.Key != role).Sum(r => r.Value);
        State.Request[role] = Math.Clamp(count, 0, Math.Max(0, ArrivalSystem.Seats(State) - others));
    }

    /// <summary>Calls the helicopter with the group chosen with <see cref="SetRequest"/>.</summary>
    public CommandResult RequestReinforcements()
    {
        if (ArrivalSystem.Blocker(State) is var refusal and not Refusal.None) return new(refusal);
        State.ArrivalIn = State.Config.Balance.Arrivals.FlightSeconds;
        _events.Add(new SimEvent(SimEventType.ArrivalAnnounced, Amount: State.ArrivalIn));
        return CommandResult.Success;
    }

    /// <summary>Hands out the contents of the supply crate. What remains is scrap.</summary>
    public CommandResult OpenCrate(int buildingId)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (State.BuildingById(buildingId) is not { Def.Crate: true, Opened: false } crate) return new(Refusal.AlreadyOpened);
        crate.Opened = true;
        State.Economy.Grant(State.Config.Balance.Start.Crate);
        _events.Add(new SimEvent(SimEventType.CrateOpened, Cell: State.Grid.Index(crate.X, crate.Y)));
        return CommandResult.Success;
    }

    public void FinishIntro() => State.IntroPending = false;

    public void SetRecipe(int buildingId, int recipe)
    {
        if (State.BuildingById(buildingId) is not { } building || recipe < 0 || recipe >= building.Def.Recipes.Count) return;
        building.Recipe = recipe;
        building.OutputBlocked = false;
    }
}
