using Godot;
using ZonaCero.Game.World;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Game;

public enum Tool { Select, Measure, Clean, Build, Cable, Demolish, Furnish }

/// <summary>Line shown next to the pointer. Bad = the action is not possible.</summary>
public readonly record struct Tip(string Text, bool Bad);

/// <summary>Turns the mouse over the terrain into orders for the simulation.</summary>
public sealed partial class ToolController : Node3D
{
    /// <summary>Of the pointer in the interior of a building: with the roof hidden, one looks at the floor.</summary>
    private const float FloorHeight = FurnitureView.FloorHeight;
    private static readonly Color Good = new("bff0a8"), Bad = new("ff7a66"), Neutral = new("fff3cf"), Blue = new("7fd0ff");

    private GameSession _session = null!;
    private Vector2I? _dragStart;
    /// <summary>First building of the cable that is being laid, or -1.</summary>
    private int _cableFrom = -1;
    private int _turn;
    /// <summary>Of the preview: what goes by the river turns by itself, and a bridge has the length that it needs.</summary>
    private int _ghostTurn;
    private BridgeSystem.Span? _ghostSpan;

    public Tool Current { get; private set; }
    public BuildingDef? Blueprint { get; private set; }
    /// <summary>Which of the sizes of the blueprint.</summary>
    public int Size { get; private set; }
    /// <summary>Quarter turns of the blueprint.</summary>
    public int BuildTurn { get; private set; }

    /// <summary>Building whose inside is being changed, while that tool is in use.</summary>
    public Building? Room => Current == Tool.Furnish ? Sim.State.BuildingById(_roomId) : null;
    /// <summary>Piece in the hand: a new one or, if <see cref="Moving"/>, the selected one.</summary>
    public FurnitureDef? Piece { get; private set; }
    public bool Moving { get; private set; }
    /// <summary>Piece of the room that has been chosen, if it is still there.</summary>
    public Furniture? Picked => Room?.Furniture.Find(f => f.Id == _pickedId);
    private int _roomId = -1, _pickedId = -1;

    public Vector2I? Hovered { get; private set; }

    /// <summary>Cells that the building being placed would take up, or null.</summary>
    public Rect2I? BuildPlace
    {
        get
        {
            if (Current != Tool.Build || Blueprint is not { } def || Hovered is not { } cell) return null;
            var size = def.Footprint(Size, BuildTurn);
            var (x, y) = Corner(cell, size);
            return new Rect2I(x, y, size.Width, size.Height);
        }
    }
    public List<Tip> Tips { get; } = [];
    public event Action? Changed;

    private Simulation Sim => _session.Sim;
    private WorldGrid Grid => Sim.State.Grid;

    public void Setup(GameSession session) => _session = session;

    public void Use(Tool tool, BuildingDef? blueprint = null)
    {
        Current = tool;
        if (Blueprint != blueprint) (Size, BuildTurn) = (0, 0);
        Blueprint = blueprint;
        _dragStart = null;
        _cableFrom = -1;
        (Piece, Moving, _pickedId) = (null, false, -1);
        if (tool != Tool.Furnish) _roomId = -1;
        _session.ShowInside(_roomId);
        Changed?.Invoke();
    }

    public void ChooseSize(int size)
    {
        Size = size;
        Changed?.Invoke();
    }

    /// <summary>T: turns what is in the hand, be it a building or a piece of furniture.</summary>
    public void Rotate()
    {
        if (Current != Tool.Build) Turn();
        else if (Blueprint is { Turnable: true })
        {
            BuildTurn = (BuildTurn + 1) % 4;
            Changed?.Invoke();
        }
    }

    /// <summary>R: turns the piece or, when building, goes to the next size.</summary>
    public void Turn()
    {
        if (Current == Tool.Build && Blueprint is { SizeCount: > 1 } def) ChooseSize((Size + 1) % def.SizeCount);
        else if (Current != Tool.Furnish) return;
        else if (Piece is not null) _turn = (_turn + 1) % 4;
        else if (Picked is { } piece && Room is { } room)
        {
            // In its place if it fits there, whichever way.
            for (var by = 1; by < 4; by++)
                if (Sim.MoveFurniture(room.Id, piece.Id, piece.X, piece.Y, (piece.Turn + by) % 4).Ok) break;
            _session.FurnitureView.RefreshNow();
        }
    }

    /// <summary>Lets go of what is in the hand or, with nothing in it, of the tool.</summary>
    public void StepBack()
    {
        if (_dragStart is not null) _dragStart = null;
        else if (_cableFrom >= 0) _cableFrom = -1;
        else if (Piece is not null || Picked is not null) Hold(null);
        else Use(Tool.Select);
    }

    // ---- Interior ----

    public void Furnish(int buildingId)
    {
        _roomId = buildingId;
        Use(Tool.Furnish);
    }

    /// <summary>Takes a new piece from the catalogue, or nothing.</summary>
    public void Hold(FurnitureDef? piece)
    {
        (Piece, Moving, _pickedId) = (piece, false, -1);
        Changed?.Invoke();
    }

    /// <summary>Takes the selected piece to put it somewhere else.</summary>
    public void MovePicked()
    {
        if (Picked is not { } piece) return;
        (Piece, Moving, _turn) = (piece.Def, true, piece.Turn);
        Changed?.Invoke();
    }

    public void RemovePicked()
    {
        if (Picked is not { } piece) return;
        Sim.RemoveFurniture(_roomId, piece.Id);
        Hold(null);
        _session.FurnitureView.RefreshNow();
    }

    /// <summary>Corner of the piece in the hand so that the pointer holds it by its middle.</summary>
    private (int X, int Y) PieceCorner(Building room, FurnitureDef piece)
    {
        var (x, y) = FurnitureView.TileAt(room, PointAt(FloorHeight));
        var (width, height) = _turn % 2 == 0 ? (piece.Width, piece.Height) : (piece.Height, piece.Width);
        // Out of the building it stays at the edge, so that the walls are easy to follow.
        return (Math.Clamp(Mathf.RoundToInt(x - width / 2f), 0, Math.Max(0, Interior.Width(room) - width)),
            Math.Clamp(Mathf.RoundToInt(y - height / 2f), 0, Math.Max(0, Interior.Height(room) - height)));
    }

    private void PressInside(Building room, Vector2I cell)
    {
        if (Piece is { } piece)
        {
            var (x, y) = PieceCorner(room, piece);
            var done = Moving ? Sim.MoveFurniture(room.Id, _pickedId, x, y, _turn) : Sim.Furnish(room.Id, piece, x, y, _turn);
            if (!done.Ok) return;
            if (Moving) (Piece, Moving) = (null, false);
        }
        else
        {
            var (x, y) = FurnitureView.TileAt(room, PointAt(FloorHeight));
            var found = room.Furniture.Find(f => f.Covers(Mathf.FloorToInt(x), Mathf.FloorToInt(y)));
            _pickedId = found?.Id ?? -1;
            // Far from the building, the click means something else.
            if (found is null && !new Rect2I(room.X, room.Y, room.Width, room.Height).Grow(1).HasPoint(cell)) { Use(Tool.Select); return; }
        }
        _session.FurnitureView.RefreshNow();
        Changed?.Invoke();
    }

    private void PreviewInside(Building room)
    {
        var view = _session.FurnitureView;
        if (Piece is not { } piece)
        {
            view.ShowEditor(room, null, 0, 0, 0, false, Picked);
            return;
        }
        var (x, y) = PieceCorner(room, piece);
        var check = Moving ? new CommandResult(Interior.Check(room, piece, x, y, _turn, Picked)) : Sim.CanFurnish(room.Id, piece, x, y, _turn);
        view.ShowEditor(room, piece, x, y, _turn, check.Ok, Moving ? Picked : null);
        Tips.Add(new(Moving ? Text.FurnitureName(piece.Id) : $"{Text.FurnitureName(piece.Id)}: {CostText(piece.Cost)}", false));
        Tips.Add(check.Ok ? new(Text.T("FURNISH_TIP"), false) : new(Reason(check), true));
    }

    // ---- Cables ----

    private void PressCable(Vector2I cell)
    {
        if (Sim.State.BuildingAt(Grid.Index(cell.X, cell.Y)) is not { } b || !CableSystem.CanHold(b)) return;
        if (_cableFrom < 0 || Sim.State.BuildingById(_cableFrom) is null) { _cableFrom = b.Id; return; }
        if (b.Id == _cableFrom) { _cableFrom = -1; return; }
        if (Sim.State.Cables.Contains(Cable.Between(_cableFrom, b.Id))) Sim.RemoveCable(_cableFrom, b.Id);
        else if (!Sim.LayCable(_cableFrom, b.Id).Ok) return;
        // The next one starts here, to go from building to building.
        _cableFrom = b.Id;
        _session.Hud.RefreshNow();
    }

    private Rect2I PreviewCable(Vector2I cell, ref Color color)
    {
        var over = Sim.State.BuildingAt(Grid.Index(cell.X, cell.Y));
        if (over is not null && !CableSystem.CanHold(over)) over = null;
        var from = _cableFrom < 0 ? null : Sim.State.BuildingById(_cableFrom);
        color = over is null ? Neutral : Good;
        if (from is null) Tips.Add(new(Text.T(over is null ? "CABLE_TIP_FIRST" : "CABLE_TIP_START", over is null ? "" : Text.BuildingName(over.Def.Id)), false));
        else if (over is null || over == from)
        {
            Tips.Add(new(Text.T("CABLE_TIP_SECOND", Text.BuildingName(from.Def.Id)), false));
            _session.CablesView.ShowGhost(null, null, false);
            return new Rect2I(from.X, from.Y, from.Width, from.Height);
        }
        else if (Sim.State.Cables.Contains(Cable.Between(from.Id, over.Id)))
        {
            color = Bad;
            Tips.Add(new(Text.T("CABLE_TIP_REMOVE", Text.BuildingName(over.Def.Id)), false));
            _session.CablesView.ShowGhost((from.X, from.Y, from.Width, from.Height), over, false);
        }
        else
        {
            var check = Sim.CanLayCable(from.Id, over.Id);
            if (!check.Ok) color = Bad;
            _session.CablesView.ShowGhost((from.X, from.Y, from.Width, from.Height), over, check.Ok);
            Tips.Add(new(Text.T("CABLE_TIP_LAY", Text.BuildingName(over.Def.Id), CostText(CableSystem.CostOf(Sim.State, CableSystem.Gap(from, over)))), false));
            if (!check.Ok) Tips.Add(new(Reason(check), true));
        }
        return over is null ? new Rect2I(cell, Vector2I.One) : new Rect2I(over.X, over.Y, over.Width, over.Height);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton button) return;
        if (button.ButtonIndex == MouseButton.Right && !button.Pressed && !_session.CameraRig.IsRotating)
        {
            if (Current != Tool.Select) StepBack();
            else _session.Select(Selection.None);
        }
        if (button.ButtonIndex != MouseButton.Left) return;
        if (button.Pressed) Press(); else Release();
    }

    public override void _Process(double delta)
    {
        Hovered = CellUnderMouse(out var point);
        ShowPreview(point);
    }

    private void Press()
    {
        if (Hovered is not { } cell) return;
        switch (Current)
        {
            case Tool.Select:
                _session.SelectAt(cell, MousePoint());
                break;
            case Tool.Measure or Tool.Clean:
                _dragStart = cell;
                break;
            case Tool.Build when Blueprint is { DragPlace: true }:
                _dragStart = cell;
                break;
            case Tool.Build when Blueprint is { } def:
                var (x, y) = Corner(cell, def.Footprint(Size, BuildTurn));
                if (!Sim.Place(def, x, y, Size, BuildTurn).Ok) break;
                _session.OnTerrainTouched(cell);
                if (!Input.IsKeyPressed(Key.Shift)) Use(Tool.Select);
                break;
            case Tool.Cable:
                PressCable(cell);
                break;
            case Tool.Furnish when Room is { } room:
                PressInside(room, cell);
                break;
            case Tool.Demolish:
                if (Sim.State.BuildingAt(Grid.Index(cell.X, cell.Y)) is not { } building) break;
                var demolished = Sim.Demolish(building.Id);
                if (demolished.Ok) _session.OnTerrainTouched(cell);
                else if (demolished.Refusal == Refusal.BridgeInUse) _session.Hud.Toast(Reason(demolished), "alert");
                break;
        }
    }

    private void Release()
    {
        if (_dragStart is not { } start) return;
        _dragStart = null;
        if (Hovered is not { } end) return;
        if (Current == Tool.Measure)
        {
            Sim.OrderSurvey(start.X, start.Y, end.X, end.Y, !Input.IsKeyPressed(Key.Shift));
            _session.OnTerrainTouched(end);
        }
        else if (Current == Tool.Clean)
        {
            Sim.MarkForCleaning(start.X, start.Y, end.X, end.Y, !Input.IsKeyPressed(Key.Shift));
            _session.OnTerrainTouched(end);
        }
        else if (Current == Tool.Build && Blueprint is { } def)
        {
            foreach (var place in Line(def, start, end))
                if (Sim.Place(def, place.X, place.Y).Ok) _session.OnTerrainTouched(place);
        }
    }

    private void ShowPreview(Vector3 point)
    {
        Tips.Clear();
        var terrain = _session.Terrain;
        terrain.GridLines = Current is Tool.Build or Tool.Clean;
        var ghosts = new List<(int, int, bool)>();
        (_ghostTurn, _ghostSpan) = (BuildTurn, null);
        _session.CablesView.ShowGhost(null, null, false);
        if (Current == Tool.Furnish && Room is null) Use(Tool.Select); // It has been demolished.
        if (Room is not { } room) _session.FurnitureView.ShowEditor(null, null, 0, 0, 0, false, null);
        else
        {
            terrain.ShowCursor(null, Neutral);
            _session.BuildingsView.ShowGhosts(null, 0, 0, []);
            if (Hovered is null) _session.FurnitureView.ShowEditor(room, null, 0, 0, 0, false, Picked);
            else PreviewInside(room);
            return;
        }

        if (Hovered is not { } cell)
        {
            terrain.ShowCursor(null, Neutral);
            _session.BuildingsView.ShowGhosts(null, 0, 0, []);
            return;
        }

        var index = Grid.Index(cell.X, cell.Y);
        var rect = new Rect2I(cell, Vector2I.One);
        var color = Neutral;
        switch (Current)
        {
            case Tool.Measure:
                rect = Blocks(_dragStart ?? cell, cell);
                color = Blue;
                AddOrder("MEASURE_TIP", "UNMEASURE_TIP", Role.Dosimetrist);
                AddReach(index);
                AddDose(index);
                break;
            case Tool.Clean:
                rect = Between(_dragStart ?? cell, cell);
                color = Good;
                AddOrder("CLEAN_TIP", "UNCLEAN_TIP", Role.Decontaminator);
                AddReach(index);
                AddDose(index);
                break;
            case Tool.Demolish:
                color = Bad;
                if (Sim.State.BuildingAt(index) is { } building)
                {
                    rect = new Rect2I(building.X, building.Y, building.Width, building.Height);
                    Tips.Add(!building.Def.Demolishable || building.Def is { Crate: true } && !building.Opened ? new(Text.T("REASON_NotDemolishable"), true)
                        : building.Def.Crate && !Sim.CanRecycleCrate(building) ? new(Text.T("REASON_StillNeeded"), true)
                        : new(Text.T("DEMOLISH_TIP", Text.BuildingName(building.Def.Id)), false));
                }
                break;
            case Tool.Cable:
                rect = PreviewCable(cell, ref color);
                break;
            case Tool.Build when Blueprint is { } def:
                (rect, color) = PreviewBuilding(def, cell, ghosts);
                break;
            default:
                if (_session.ColonistsView.At(point) is { } colonist) Tips.Add(new($"{colonist.Name} · {Text.T("ROLE_" + colonist.Role)}", false));
                else if (Sim.State.BuildingAt(index) is { } b)
                {
                    rect = new Rect2I(b.X, b.Y, b.Width, b.Height);
                    Tips.Add(new(Text.BuildingName(b.Def.Id), false));
                }
                // Looking around should not cover the view with numbers: the dose is in the heat map and in the panel.
                if (terrain.HeatMap) AddDose(index);
                break;
        }
        terrain.ShowCursor(rect, color);
        _session.BuildingsView.ShowGhosts(Blueprint, Size, _ghostTurn, ghosts, _ghostSpan);
    }

    /// <summary>From one bank to the other, wherever the pointer is over the water.</summary>
    private (Rect2I, Color) PreviewBridge(BuildingDef def, Vector2I cell, List<(int, int, bool)> ghosts)
    {
        var found = BridgeSystem.Find(Sim.State, cell.X, cell.Y, BuildTurn, out var span);
        var check = Sim.CanPlace(def, cell.X, cell.Y, 0, BuildTurn);
        if (found == Refusal.NoWater) Tips.Add(new(Text.T("BRIDGE_TIP"), false));
        else
        {
            _ghostSpan = span;
            ghosts.Add((span.X, span.Y, check.Ok));
            Tips.Add(new($"{Text.T("BRIDGE_OF", span.Length)}: {CostText(Sim.CostOf(def, span))}", false));
            Tips.Add(new(Text.T("BRIDGE_TURN_TIP"), false));
        }
        if (!check.Ok) Tips.Add(new(Reason(check), true));
        return (new Rect2I(span.X, span.Y, span.Width, span.Height), check.Ok ? Good : Bad);
    }

    /// <summary>How much of the energy and the water would arrive there.</summary>
    private void AddService(BuildingDef def, double x, double y)
    {
        if (!Ui.NetworkMarks.UsesNetwork(def)) return;
        var nodes = DistributionSystem.Nodes(Sim.State);
        var service = def.Distribution ? DistributionSystem.ServiceOfStation(Sim.State, nodes, x, y) : DistributionSystem.ServiceAt(Sim.State, nodes, x, y);
        if (def.Distribution) Tips.Add(new(Text.T(service > 0.995 ? "STATION_TIP" : "STATION_TIP_FAR", Text.Whole(service * 100)), service <= 0.995));
        else if (service < 0.995) Tips.Add(new(Text.T("SERVICE_TIP", Text.Whole(service * 100)), service < Sim.State.Config.Balance.Distribution.WarnBelow));
    }

    /// <summary>Orders on the other side of the water are of no use without a bridge.</summary>
    private void AddReach(int cell)
    {
        if (Grid.IsLand(cell) && Grid.Zone[cell] != Sim.State.HomeZone) Tips.Add(new(Text.T("CELL_UNREACHABLE"), true));
    }

    private (Rect2I, Color) PreviewBuilding(BuildingDef def, Vector2I cell, List<(int, int, bool)> ghosts)
    {
        if (def.Bridge) return PreviewBridge(def, cell, ghosts);
        var line = _dragStart is { } start ? Line(def, start, cell) : null;
        if (line is not null)
        {
            // Each piece is checked against what is left after paying for the previous ones.
            var cost = Sim.CostOf(def);
            var affordable = cost.Min(c => Sim.State.Economy.Stock(c.Key) / c.Value);
            CommandResult? firstProblem = null;
            var valid = 0;
            foreach (var place in line)
            {
                var piece = Sim.CanPlace(def, place.X, place.Y);
                var ok = piece.Ok && valid + 1 <= affordable;
                if (ok) valid++;
                else firstProblem ??= piece.Ok ? new CommandResult(Refusal.MissingResource, cost.Keys.First()) : piece;
                ghosts.Add((place.X, place.Y, ok));
            }
            Tips.Add(new($"{Text.BuildingName(def.Id)} ×{valid}: {CostText(cost.ToDictionary(c => c.Key, c => c.Value * valid))}", false));
            if (firstProblem is { } problem) Tips.Add(new(Reason(problem), true));
            return (Between(line[0], line[^1]), valid > 0 ? Good : Bad);
        }

        var size = def.Footprint(Size, BuildTurn);
        var (x, y) = Corner(cell, size);
        var check = Sim.CanPlace(def, x, y, Size, BuildTurn);
        if (def.Riverside) _ghostTurn = Math.Max(0, Sim.TurnTowardsRiver(def, x, y));
        ghosts.Add((x, y, check.Ok));
        Tips.Add(new($"{Text.BuildingName(def.Id)}: {CostText(Sim.CostOf(def, Size))}", false));
        if (def.SizeCount > 1) Tips.Add(new(Text.T("SIZE_TIP", size.Width, size.Height), false));
        else if (def.Turnable) Tips.Add(new(Text.T("TURN_TIP"), false));

        if (def.MinerPost && MiningSystem.FindEntrance(Sim.State, x, y, size.Width, size.Height, out var entrance) == Refusal.None)
            Tips.Add(new(Text.T("VEIN_TIP", Text.Amount(ResourceType.Ore, entrance.Left?.OreLeft ?? MiningSystem.OreAround(Sim.State, Grid.Index(entrance.X + Sim.State.Config.Mine.Width / 2, entrance.Y + Sim.State.Config.Mine.Height / 2)), 0)), false));
        AddService(def, x + (size.Width - 1) / 2.0, y + (size.Height - 1) / 2.0);

        double? worst = null;
        for (var cy = y; cy < y + size.Height; cy++)
            for (var cx = x; cx < x + size.Width; cx++)
                if (Grid.Contains(cx, cy) && Grid.Measured[Grid.Index(cx, cy)])
                    worst = Math.Max(worst ?? 0, Grid.Dose[Grid.Index(cx, cy)]);
        if (worst is { } dose) Tips.Add(new($"{Text.Dose(dose)} · {Text.T("LEVEL_" + LevelOf(dose))}", LevelOf(dose) > def.MaxLevel));

        // What costs more than the stores can hold will never be paid by waiting.
        if (check.Missing is { } type && Sim.State.Economy.Capacity(type) < Sim.CostOf(def, Size)[type]) Tips.Add(new(Text.T("COST_OVER_STORES", Text.AmountOf(type, Sim.CostOf(def, Size)[type])), true));
        else if (!check.Ok) Tips.Add(new(Reason(check), true));
        else if (Sim.AutoCableTarget(def, x, y, Size, BuildTurn) is { } target)
        {
            var cost = CableSystem.CostOf(Sim.State, CableSystem.Gap(x, y, size.Width, size.Height, target));
            var after = Sim.CostOf(def, Size);
            var paid = cost.All(c => Sim.State.Economy.Stock(c.Key) >= c.Value + after.GetValueOrDefault(c.Key));
            _session.CablesView.ShowGhost((x, y, size.Width, size.Height), target, paid);
            Tips.Add(new(Text.T(paid ? "PLACE_WITH_CABLE" : "PLACE_NO_CABLE", Text.BuildingName(target.Def.Id), CostText(cost)), !paid));
        }
        else if (def.NeedsConnection && Sim.State.Buildings.Any(b => b.Def.NeedsConnection) && !CableSystem.Touches(Sim.State, x, y, size.Width, size.Height))
            Tips.Add(new(Text.T("PLACE_NOT_CONNECTED"), true));
        return (new Rect2I(x, y, size.Width, size.Height), check.Ok ? Good : Bad);
    }

    /// <summary>What dragging does, and who will do the work.</summary>
    private void AddOrder(string order, string withdraw, Role role)
    {
        Tips.Add(new(Text.T(Input.IsKeyPressed(Key.Shift) ? withdraw : order), false));
        var workers = Sim.State.Colonists.Count(c => c.Role == role);
        Tips.Add(new($"{Text.T("ROLE_" + role)}: {workers}", workers == 0));
    }

    /// <summary>The rectangle of whole blocks that a survey would cover.</summary>
    private Rect2I Blocks(Vector2I a, Vector2I b)
    {
        var size = Sim.State.Config.Balance.Survey.BlockCells;
        var r = Between(a, b);
        var first = r.Position / size * size;
        var last = (r.End - Vector2I.One) / size * size + Vector2I.One * size;
        return new Rect2I(first, last.Min(new Vector2I(Grid.Width, Grid.Height)) - first);
    }

    private void AddDose(int cell)
    {
        if (Grid.Rock[cell]) { Tips.Add(new(Text.T("CELL_ROCK"), false)); return; }
        if (Grid.Water[cell] is var water and not WaterKind.None) { Tips.Add(new(Text.T(water == WaterKind.River ? "CELL_RIVER" : "CELL_SWAMP"), false)); return; }
        if (!Grid.Measured[cell]) Tips.Add(new(Text.T("LEVEL_UNKNOWN"), false));
        else Tips.Add(new($"{Text.Dose(Grid.Dose[cell])} · {Text.T("LEVEL_" + LevelOf(Grid.Dose[cell]))}", false));
    }

    private RadiationLevel LevelOf(double dose) => Sim.State.Config.Balance.Radiation.LevelOf(dose);

    public static string Reason(CommandResult result) => result.Refusal switch
    {
        Refusal.MissingResource => Text.T("REASON_MissingResource", Text.T("RESOURCE_" + result.Missing)),
        Refusal.TooRadioactive => Text.T("REASON_TooRadioactive", Text.T("LEVEL_" + result.Level)),
        _ => Text.T("REASON_" + result.Refusal),
    };

    public static string CostText(IReadOnlyDictionary<ResourceType, double> cost) =>
        string.Join(", ", cost.Select(c => Text.AmountOf(c.Key, c.Value)));

    /// <summary>The pointer holds the building by its middle.</summary>
    private static (int X, int Y) Corner(Vector2I cell, SizeDef size) => (cell.X - (size.Width - 1) / 2, cell.Y - (size.Height - 1) / 2);

    /// <summary>Corridors and the like go in an L; pines fill the rectangle.</summary>
    private static List<Vector2I> Line(BuildingDef def, Vector2I from, Vector2I to)
    {
        var cells = new List<Vector2I>();
        if (def.DragArea)
        {
            var r = Between(from, to);
            for (var y = r.Position.Y; y < r.End.Y; y++)
                for (var x = r.Position.X; x < r.End.X; x++)
                    cells.Add(new Vector2I(x, y));
            return cells;
        }
        var at = from;
        cells.Add(at);
        var alongXFirst = Math.Abs(to.X - from.X) >= Math.Abs(to.Y - from.Y);
        for (var leg = 0; leg < 2; leg++)
            while (alongXFirst == (leg == 0) ? at.X != to.X : at.Y != to.Y)
            {
                if (alongXFirst == (leg == 0)) at.X += Math.Sign(to.X - at.X); else at.Y += Math.Sign(to.Y - at.Y);
                cells.Add(at);
            }
        return cells;
    }

    private static Rect2I Between(Vector2I a, Vector2I b)
    {
        var first = new Vector2I(Math.Min(a.X, b.X), Math.Min(a.Y, b.Y));
        return new Rect2I(first, new Vector2I(Math.Abs(a.X - b.X) + 1, Math.Abs(a.Y - b.Y) + 1));
    }

    /// <summary>Where the pointer meets a horizontal plane.</summary>
    private Vector3 PointAt(float height)
    {
        var mouse = GetViewport().GetMousePosition();
        var camera = _session.CameraRig.Camera;
        return new Plane(Vector3.Up, height).IntersectsRay(camera.ProjectRayOrigin(mouse), camera.ProjectRayNormal(mouse)) ?? Vector3.Zero;
    }

    private Vector3 MousePoint()
    {
        CellUnderMouse(out var point);
        return point;
    }

    /// <summary>Where the mouse would be, for the pictures of DevTools: the real one belongs to whoever is using the computer.</summary>
    public Vector2? Pointer { get; set; }

    /// <summary>The playable ground is flat, so it is enough to cut the plane at height zero.</summary>
    private Vector2I? CellUnderMouse(out Vector3 point)
    {
        point = Vector3.Zero;
        if (Pointer is null && GetViewport().GuiGetHoveredControl() is not null && _dragStart is null) return null;
        var mouse = Pointer ?? GetViewport().GetMousePosition();
        var camera = _session.CameraRig.Camera;
        if (new Plane(Vector3.Up, 0).IntersectsRay(camera.ProjectRayOrigin(mouse), camera.ProjectRayNormal(mouse)) is not { } hit) return null;
        point = hit;
        var cell = Space.ToCell(hit);
        return Grid.Contains(cell.X, cell.Y) ? cell : null;
    }
}
