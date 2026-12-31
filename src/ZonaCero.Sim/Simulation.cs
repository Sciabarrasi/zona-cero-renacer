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

    /// <param name="tutorial">Guides the first steps, on ground that is still to be measured and without rain for a while.</param>
    public static Simulation NewGame(GameConfig config, ulong seed, Difficulty difficulty, bool tutorial = false)
    {
        var rng = new Rng(seed);
        var sector = config.Sectors[0];
        var grid = SectorGenerator.Generate(sector, rng);
        var state = new GameState { Config = config, Sector = sector, Grid = grid, Rng = rng, Difficulty = difficulty, Tutorial = tutorial };
        state.Rain.NextIn = tutorial ? config.Balance.Tutorial.RainAfterSeconds : config.Balance.Rain.FirstAfterSeconds;
        if (tutorial)
        {
            var start = grid.Index(sector.StartX, sector.StartY);
            for (var cell = 0; cell < grid.Count; cell++) grid.Measured[cell] &= !grid.IsLand(cell) || grid.Distance(cell, start) <= config.Balance.Tutorial.MeasuredRadius;
            grid.Recount();
        }
        foreach (var (role, count) in config.Balance.Arrivals.DefaultRequest) state.Request[role] = count;
        state.Raid.NextIn = config.Balance.Raids.FirstAfterSeconds;
        state.Stability = config.Balance.Stability.Start;
        state.IntroPending = true;
        state.Wind.Start(config.Balance.Wind, rng);

        foreach (var first in sector.StartBuildings) AddFinished(config.Building(first.Id), sector.StartX + first.Dx, sector.StartY + first.Dy);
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
                Id = state.NextBuildingId++, Def = def, Paid = new(def.Cost), BuiltSeconds = def.BuildSeconds, X = x, Y = y, Width = def.Width, Height = def.Height,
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
        SurveySystem.Step(State, _dt, _events);

        if (State.Tick % State.Config.Balance.TicksPerSecond == 0)
        {
            RainSystem.Step(State, 1, _events);
            ProductionSystem.LeakWaste(State, 1);
            StabilitySystem.Step(State, 1);
            ArrivalSystem.Step(State, 1, _events);
            SupplySystem.Step(State, 1, _events);
            AlarmSystem.Step(State, _events);
            ObjectiveSystem.Step(State, _events);
            MilestoneSystem.Step(State, _events);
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

        // Something to measure, and somewhere to stand.
        bool HasUnknown(int x, int y, int width, int height)
        {
            var (home, reachable) = (State.HomeZone, false);
            for (var i = 0; i < width * height && !reachable; i++) reachable = grid.Zone[grid.Index(x + i % width, y + i / width)] == home;
            if (!reachable) return false;
            for (var cy = y; cy < y + height; cy++)
                for (var cx = x; cx < x + width; cx++)
                    if (!grid.Measured[grid.Index(cx, cy)]) return true;
            return false;
        }
    }

    /// <summary>Marks or unmarks a rectangle for the colonists to clean. Returns how many cells changed.</summary>
    public int MarkForCleaning(int x1, int y1, int x2, int y2, bool marked)
    {
        var (changed, home) = (0, State.HomeZone);
        for (var y = Math.Min(y1, y2); y <= Math.Max(y1, y2); y++)
            for (var x = Math.Min(x1, x2); x <= Math.Max(x1, x2); x++)
            {
                if (!State.Grid.Contains(x, y)) continue;
                var cell = State.Grid.Index(x, y);
                var value = marked && State.Grid.Measured[cell] && State.Grid.Zone[cell] == home && Decontamination.IsWorthMarking(State, cell);
                if (State.Grid.Marked[cell] == value) continue;
                State.Grid.Marked[cell] = value;
                changed++;
            }
        return changed;
    }

    /// <param name="size">Which of its sizes, from the one by default (0) up.</param>
    public Dictionary<ResourceType, double> CostOf(BuildingDef def, int size = 0) => Economy.CostOf(def, State.CountOf(def.Id), size);

    /// <summary>
    /// The cable that would be laid with a building placed there, for those that take one by themselves. Null when it
    /// touches the base, when there is no base yet or when nothing is within reach.
    /// </summary>
    public Building? AutoCableTarget(BuildingDef def, int x, int y, int size = 0, int turn = 0)
    {
        var chosen = def.Footprint(size, turn);
        return !def.AutoCable || CableSystem.Touches(State, x, y, chosen.Width, chosen.Height) ? null
            : CableSystem.Closest(State, x, y, chosen.Width, chosen.Height);
    }

    /// <summary>What a bridge costs, which depends on its length.</summary>
    public Dictionary<ResourceType, double> CostOf(BuildingDef bridge, BridgeSystem.Span span) => CostOf(bridge).ToDictionary(c => c.Key, c => c.Value * span.Length);

    private CommandResult CanBridge(BuildingDef def, int x, int y, int turn, out BridgeSystem.Span span)
    {
        if (BridgeSystem.Find(State, x, y, turn, out span) is var refusal and not Refusal.None) return new(refusal);
        return State.Economy.MissingFor(CostOf(def, span)) is { } missing ? new(Refusal.MissingResource, Missing: missing) : CommandResult.Success;
    }

    /// <summary>
    /// How something that goes on the bank has to be turned to have the river in front, or -1 if there is none at its side.
    /// The front looks towards more Y without turns, and then towards less X, less Y and more X.
    /// </summary>
    public int TurnTowardsRiver(BuildingDef def, int x, int y)
    {
        var (best, most) = (-1, def.Width / 2);
        for (var turn = 0; turn < 4; turn++)
        {
            var river = 0;
            for (var i = 0; i < def.Width; i++)
            {
                var (cx, cy) = turn switch { 0 => (x + i, y + def.Height), 1 => (x - 1, y + i), 2 => (x + i, y - 1), _ => (x + def.Width, y + i) };
                if (State.Grid.Contains(cx, cy) && State.Grid.Water[State.Grid.Index(cx, cy)] == WaterKind.River) river++;
            }
            if (river > most) (best, most) = (turn, river);
        }
        return best;
    }

    /// <param name="x">First cell, once turned. For a bridge, any cell of the water that it has to cross.</param>
    /// <param name="turn">Quarter turns, from 0 to 3.</param>
    public CommandResult CanPlace(BuildingDef def, int x, int y, int size = 0, int turn = 0)
    {
        var (width, height) = (def.Footprint(size, turn).Width, def.Footprint(size, turn).Height);
        if (State.GameOver) return new(Refusal.GameOver);
        if (!MilestoneSystem.Knows(State, def)) return new(Refusal.NoBlueprint);
        if (def.Bridge) return CanBridge(def, x, y, turn, out _);
        var (grid, home) = (State.Grid, State.HomeZone);
        var worst = RadiationLevel.Safe;
        for (var cy = y; cy < y + height; cy++)
            for (var cx = x; cx < x + width; cx++)
            {
                if (!grid.Contains(cx, cy)) return new(Refusal.OutOfMap);
                var cell = grid.Index(cx, cy);
                if (grid.Rock[cell]) return new(Refusal.Rock);
                if (grid.Water[cell] != WaterKind.None && !grid.Bridged[cell]) return new(Refusal.Water);
                if (grid.BuildingAt[cell] >= 0) return new(Refusal.Occupied);
                if (!grid.Measured[cell]) return new(Refusal.NotMeasured);
                if (grid.Zone[cell] != home) return new(Refusal.Unreachable);
                if (grid.HasDrum[cell]) return new(Refusal.Drum);
                if (grid.HotspotAt(cell) is not null) return new(Refusal.Hotspot);
                if (grid.Debris[cell]) return new(Refusal.Debris);
                var level = State.Config.Balance.Radiation.LevelOf(grid.Dose[cell]);
                if (level > worst) worst = level;
            }
        if (def.Riverside && TurnTowardsRiver(def, x, y) < 0) return new(Refusal.NoRiverNear);
        if (def.MinerPost && MiningSystem.FindEntrance(State, x, y, width, height, out _) is var entrance and not Refusal.None) return new(entrance);
        if (worst > def.MaxLevel) return new(Refusal.TooRadioactive, Level: def.MaxLevel);
        if (State.Economy.MissingFor(CostOf(def, size)) is { } missing) return new(Refusal.MissingResource, Missing: missing);
        return CommandResult.Success;
    }

    public CommandResult Place(BuildingDef def, int x, int y, int size = 0, int turn = 0)
    {
        if (!def.Buildable) throw new ArgumentException($"'{def.Id}' cannot be built by the player.", nameof(def));
        var check = CanPlace(def, x, y, size, turn);
        if (!check.Ok) return check;
        if (def.Bridge)
        {
            CanBridge(def, x, y, turn, out var span);
            var price = CostOf(def, span);
            State.Economy.Pay(price);
            State.Buildings.Add(new Building { Id = State.NextBuildingId++, Def = def, X = span.X, Y = span.Y, Width = span.Width, Height = span.Height, Turn = span.AlongX ? 1 : 0, Paid = price });
            State.OnBuildingsChanged();
            return CommandResult.Success;
        }
        var cost = CostOf(def, size);
        var closest = AutoCableTarget(def, x, y, size, turn);
        State.Economy.Pay(cost);
        var footprint = def.Footprint(size, turn);
        var mine = def.MinerPost ? MineFor(x, y, footprint) : -1;
        var building = new Building { MineId = mine, Id = State.NextBuildingId++, Def = def, X = x, Y = y, Width = footprint.Width, Height = footprint.Height, Turn = def.Riverside ? TurnTowardsRiver(def, x, y) : def.Turnable ? turn & 3 : 0, Paid = cost };
        Interior.AddStarter(building, State.Config);
        State.Buildings.Add(building);
        for (var cy = y; cy < y + building.Height; cy++)
            for (var cx = x; cx < x + building.Width; cx++)
                State.Grid.Tree[State.Grid.Index(cx, cy)] = false;
        State.OnBuildingsChanged();
        // Without scrap for the cable the building stays there, and it can be joined later.
        if (closest is not null) LayCable(building.Id, closest.Id);
        return CommandResult.Success;
    }

    /// <summary>The mine of a new post: one that was left without any or the place in the mountain where its entrance will be.</summary>
    private int MineFor(int x, int y, SizeDef post)
    {
        MiningSystem.FindEntrance(State, x, y, post.Width, post.Height, out var entrance);
        if (entrance.Left is { } left) return left.Id;
        var def = State.Config.Mine;
        var ore = MiningSystem.OreAround(State, State.Grid.Index(entrance.X + def.Width / 2, entrance.Y + def.Height / 2));
        State.Buildings.Add(new Building { Id = State.NextBuildingId++, Def = def, X = entrance.X, Y = entrance.Y, Width = def.Width, Height = def.Height, Turn = entrance.Turn, Paid = [], OreTotal = ore, OreLeft = ore });
        return State.Buildings[^1].Id;
    }

    // ---- Cables ----

    public CommandResult CanLayCable(int from, int to)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (from == to || State.BuildingById(from) is not { } a || State.BuildingById(to) is not { } b || !CableSystem.CanHold(a) || !CableSystem.CanHold(b)
            || State.Cables.Contains(Cable.Between(from, to))) return new(Refusal.NoCableThere);
        if (CableSystem.Gap(a, b) > State.Config.Balance.Cables.MaxCells) return new(Refusal.TooFar);
        return State.Economy.MissingFor(CableSystem.CostOf(State, CableSystem.Gap(a, b))) is { } missing ? new(Refusal.MissingResource, Missing: missing) : CommandResult.Success;
    }

    public CommandResult LayCable(int from, int to)
    {
        var check = CanLayCable(from, to);
        if (!check.Ok) return check;
        State.Economy.Pay(CableSystem.CostOf(State, CableSystem.Gap(State.BuildingById(from)!, State.BuildingById(to)!)));
        State.Cables.Add(Cable.Between(from, to));
        State.OnBuildingsChanged();
        return CommandResult.Success;
    }

    public void RemoveCable(int from, int to)
    {
        if (State.Cables.Remove(Cable.Between(from, to))) State.OnBuildingsChanged();
    }

    // ---- Furniture ----

    public CommandResult CanFurnish(int buildingId, FurnitureDef def, int x, int y, int turn)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (State.BuildingById(buildingId) is not { } building) return new(Refusal.WrongRoom);
        if (Interior.Check(building, def, x, y, turn) is var refusal and not Refusal.None) return new(refusal);
        return State.Economy.MissingFor(def.Cost) is { } missing ? new(Refusal.MissingResource, Missing: missing) : CommandResult.Success;
    }

    public CommandResult Furnish(int buildingId, FurnitureDef def, int x, int y, int turn)
    {
        var check = CanFurnish(buildingId, def, x, y, turn);
        if (!check.Ok) return check;
        State.Economy.Pay(def.Cost);
        Interior.Add(State.BuildingById(buildingId)!, def, x, y, turn, new(def.Cost));
        State.OnFurnitureChanged();
        return CommandResult.Success;
    }

    /// <summary>Moving is free: only what is new costs something.</summary>
    public CommandResult MoveFurniture(int buildingId, int pieceId, int x, int y, int turn)
    {
        if (State.BuildingById(buildingId) is not { } building || building.Furniture.Find(f => f.Id == pieceId) is not { } piece) return new(Refusal.WrongRoom);
        if (Interior.Check(building, piece.Def, x, y, turn, except: piece) is var refusal and not Refusal.None) return new(refusal);
        (piece.X, piece.Y, piece.Turn) = (x, y, turn);
        return CommandResult.Success;
    }

    /// <summary>Returns part of what it cost. What came with the building was never paid for on its own.</summary>
    public void RemoveFurniture(int buildingId, int pieceId)
    {
        if (State.BuildingById(buildingId) is not { } building || building.Furniture.Find(f => f.Id == pieceId) is not { } piece) return;
        State.Economy.Grant(piece.Paid, State.Config.Balance.Tools.DemolishRefund);
        building.Furniture.Remove(piece);
        building.RefreshStations();
        State.OnFurnitureChanged();
    }

    public void SetFurnitureEnabled(int buildingId, int pieceId, bool enabled)
    {
        if (State.BuildingById(buildingId)?.Furniture.Find(f => f.Id == pieceId) is { } piece) piece.Enabled = enabled;
    }

    /// <summary>Which helicopters may land on a pad.</summary>
    public void SetPad(int buildingId, bool people, bool trade)
    {
        if (State.BuildingById(buildingId) is { Def.LandingPad: true } pad) (pad.AcceptsPeople, pad.AcceptsTrade) = (people, trade);
    }

    /// <summary>Returns everything if it was not finished or if it is of no use any more, and a part of it if it was.</summary>
    public CommandResult Demolish(int buildingId)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        // An unopened crate would be thrown away with everything inside.
        if (State.BuildingById(buildingId) is not { Def.Demolishable: true } building || building.Def.Crate && !building.Opened) return new(Refusal.NotDemolishable);
        if (building.Def.Crate && !CanRecycleCrate(building)) return new(Refusal.StillNeeded);
        if (building.Def.Bridge && BridgeSystem.IsNeeded(State, building)) return new(Refusal.BridgeInUse);
        // A miners' post is taken whole to the next mountain.
        var share = building.Completed && !MiningSystem.IsUseless(State, building) ? State.Config.Balance.Tools.DemolishRefund : 1;
        State.Economy.Grant(building.Paid, share);
        foreach (var piece in building.Furniture) State.Economy.Grant(piece.Paid, share);
        State.Buildings.Remove(building);
        // The mountain keeps its shape if nobody got to open it.
        if (building.Def.MinerPost && MiningSystem.MineOf(State, building) is { } mine && MiningSystem.IsClosed(State, mine)) State.Buildings.Remove(mine);
        State.Cables.RemoveAll(c => c.Reaches(buildingId));
        State.OnBuildingsChanged();
        // Whoever was going to cross looks for something else to do.
        if (building.Def.Bridge)
            foreach (var c in State.Colonists.Where(c => c.Path.Skip(c.PathStep).Any(cell => !State.Grid.IsWalkable(cell))))
                (c.Job, c.Target, c.Path, c.PathStep, c.DecisionTimer) = (JobType.None, -1, [], 0, 0);
        return CommandResult.Success;
    }

    /// <summary>Until there is somewhere else to keep each thing, the crate is the only store.</summary>
    public bool CanRecycleCrate(Building crate) =>
        crate.Def.Storage.Keys.All(type => State.Economy.Capacity(type) > crate.StorageOf(type));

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
        State.ArrivalIn = ArrivalSystem.FlightSeconds(State);
        _events.Add(new SimEvent(SimEventType.ArrivalAnnounced, Amount: State.ArrivalIn));
        return CommandResult.Success;
    }

    // ---- The State ----

    /// <summary>Crates of a kind wanted on the next supply flight. The total never exceeds what the helicopter can carry.</summary>
    public void SetOrder(string crate, int count)
    {
        if (State.Config.Supplies.Crates.All(c => c.Id != crate)) return;
        var others = State.Order.Where(o => o.Key != crate).Sum(o => o.Value);
        State.Order[crate] = Math.Clamp(count, 0, Math.Max(0, State.Config.Supplies.CratesPerFlight - others));
    }

    public void SetOrderSize(int size) => State.OrderSize = Math.Clamp(size, 0, State.Config.Supplies.Sizes.Count - 1);

    /// <summary>Pays the order made with <see cref="SetOrder"/> and calls the helicopter that brings it.</summary>
    public CommandResult RequestSupplies()
    {
        if (SupplySystem.Blocker(State) is var refusal and not Refusal.None) return new(refusal);
        State.CargoPrice = SupplySystem.Price(State);
        State.StatePoints -= State.CargoPrice;
        State.Cargo.Clear();
        foreach (var (type, amount) in SupplySystem.Contents(State)) State.Cargo[type] = amount;
        State.Order.Clear();
        State.SupplyIn = SupplySystem.FlightSeconds(State);
        _events.Add(new SimEvent(SimEventType.SuppliesAnnounced, Amount: State.SupplyIn));
        return CommandResult.Success;
    }

    /// <summary>Exchanges points for the blueprint of a building. It is for ever.</summary>
    public CommandResult BuyBlueprint(BuildingDef def)
    {
        if (MilestoneSystem.BlueprintBlocker(State, def) is var refusal and not Refusal.None) return new(refusal);
        State.StatePoints -= def.Blueprint;
        State.Blueprints.Add(def.Id);
        _events.Add(new SimEvent(SimEventType.BlueprintObtained, Text: def.Id));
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

    /// <summary>From here on, alone. The missions still open when the base stands.</summary>
    public void SkipTutorial() => State.Tutorial = false;

    /// <summary>Tells everybody what to do in view of a danger, or that it is over.</summary>
    public CommandResult SetAlarm(AlarmLevel level)
    {
        if (State.GameOver) return new(Refusal.GameOver);
        if (!AlarmSystem.Available(State)) return new(Refusal.NoAlarm);
        AlarmSystem.Set(State, level, _events);
        return CommandResult.Success;
    }
}
