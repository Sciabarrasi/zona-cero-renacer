using Godot;
using ZonaCero.Game.World;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Game;

public enum Tool { Select, Measure, Clean, Mark, Build, Demolish }

/// <summary>Line shown next to the pointer. Bad = the action is not possible.</summary>
public readonly record struct Tip(string Text, bool Bad);

/// <summary>Turns the mouse over the terrain into orders for the simulation.</summary>
public sealed partial class ToolController : Node3D
{
    private static readonly Color Good = new("bff0a8"), Bad = new("ff7a66"), Neutral = new("fff3cf"), Blue = new("7fd0ff");

    private GameSession _session = null!;
    private Vector2I? _dragStart;
    private bool _cleaning;

    public Tool Current { get; private set; }
    public BuildingDef? Blueprint { get; private set; }
    public Vector2I? Hovered { get; private set; }
    public List<Tip> Tips { get; } = [];
    public event Action? Changed;

    private Simulation Sim => _session.Sim;
    private WorldGrid Grid => Sim.State.Grid;

    public void Setup(GameSession session) => _session = session;

    public void Use(Tool tool, BuildingDef? blueprint = null)
    {
        Current = tool;
        Blueprint = blueprint;
        _dragStart = null;
        _cleaning = false;
        Changed?.Invoke();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (@event is not InputEventMouseButton button) return;
        if (button.ButtonIndex == MouseButton.Right && !button.Pressed && !_session.CameraRig.IsRotating)
        {
            if (_dragStart is not null) _dragStart = null;
            else if (Current != Tool.Select) Use(Tool.Select);
            else _session.Select(Selection.None);
        }
        if (button.ButtonIndex != MouseButton.Left) return;
        if (button.Pressed) Press(); else Release();
    }

    public override void _Process(double delta)
    {
        Hovered = CellUnderMouse(out var point);
        if (_cleaning && !Input.IsMouseButtonPressed(MouseButton.Left)) _cleaning = false;
        if (_cleaning && Hovered is { } cell && !_session.Paused && Sim.CleanManually(cell.X, cell.Y).Ok)
            _session.OnTerrainTouched(cell);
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
            case Tool.Measure:
                if (Sim.Measure(cell.X, cell.Y).Ok) _session.OnTerrainTouched(cell);
                break;
            case Tool.Clean:
                _cleaning = true;
                break;
            case Tool.Mark:
                _dragStart = cell;
                break;
            case Tool.Build when Blueprint is { DragPlace: true }:
                _dragStart = cell;
                break;
            case Tool.Build when Blueprint is { } def:
                var (x, y) = Corner(def, cell);
                if (!Sim.Place(def, x, y).Ok) break;
                _session.OnTerrainTouched(cell);
                if (!Input.IsKeyPressed(Key.Shift)) Use(Tool.Select);
                break;
            case Tool.Demolish:
                if (Sim.State.BuildingAt(Grid.Index(cell.X, cell.Y)) is { } building && Sim.Demolish(building.Id).Ok)
                    _session.OnTerrainTouched(cell);
                break;
        }
    }

    private void Release()
    {
        _cleaning = false;
        if (_dragStart is not { } start) return;
        _dragStart = null;
        if (Hovered is not { } end) return;
        if (Current == Tool.Mark)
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
        terrain.GridLines = Current is Tool.Build or Tool.Mark;
        var ghosts = new List<(int, int, bool)>();

        if (Hovered is not { } cell)
        {
            terrain.ShowCursor(null, Neutral);
            _session.BuildingsView.ShowGhosts(null, []);
            return;
        }

        var index = Grid.Index(cell.X, cell.Y);
        var rect = new Rect2I(cell, Vector2I.One);
        var color = Neutral;
        switch (Current)
        {
            case Tool.Measure:
                var radius = Sim.State.Config.Balance.Tools.MeasureRadius;
                rect = new Rect2I(cell - Vector2I.One * radius, Vector2I.One * (2 * radius + 1));
                color = Blue;
                Tips.Add(new(Text.T("MEASURE_TIP"), false));
                AddDose(index);
                break;
            case Tool.Clean:
                AddDose(index);
                var check = Sim.CanClean(cell.X, cell.Y);
                color = check.Ok ? Good : Bad;
                Tips.Add(_session.Paused && check.Ok ? new(Text.T("PLACE_PAUSED"), true)
                    : new(check.Ok ? Text.T("CLEAN_TIP") : Reason(check), !check.Ok));
                break;
            case Tool.Mark:
                rect = Between(_dragStart ?? cell, cell);
                color = Blue;
                Tips.Add(new(Text.T(Input.IsKeyPressed(Key.Shift) ? "UNMARK_TIP" : "MARK_TIP"), false));
                AddDose(index);
                break;
            case Tool.Demolish:
                color = Bad;
                if (Sim.State.BuildingAt(index) is { } building)
                {
                    rect = new Rect2I(building.X, building.Y, building.Def.Width, building.Def.Height);
                    Tips.Add(building.Def.Demolishable
                        ? new(Text.T("DEMOLISH_TIP", Text.BuildingName(building.Def.Id)), false)
                        : new(Text.T("REASON_NotDemolishable"), true));
                }
                break;
            case Tool.Build when Blueprint is { } def:
                (rect, color) = PreviewBuilding(def, cell, ghosts);
                break;
            default:
                if (_session.ColonistsView.At(point) is { } colonist) Tips.Add(new(colonist.Name, false));
                else if (Sim.State.BuildingAt(index) is { } b)
                {
                    rect = new Rect2I(b.X, b.Y, b.Def.Width, b.Def.Height);
                    Tips.Add(new(Text.BuildingName(b.Def.Id), false));
                }
                AddDose(index);
                break;
        }
        terrain.ShowCursor(rect, color);
        _session.BuildingsView.ShowGhosts(Blueprint, ghosts);
    }

    private (Rect2I, Color) PreviewBuilding(BuildingDef def, Vector2I cell, List<(int, int, bool)> ghosts)
    {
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

        var (x, y) = Corner(def, cell);
        var check = Sim.CanPlace(def, x, y);
        ghosts.Add((x, y, check.Ok));
        Tips.Add(new($"{Text.BuildingName(def.Id)}: {CostText(Sim.CostOf(def))}", false));

        double? worst = null;
        for (var cy = y; cy < y + def.Height; cy++)
            for (var cx = x; cx < x + def.Width; cx++)
                if (Grid.Contains(cx, cy) && Grid.Measured[Grid.Index(cx, cy)])
                    worst = Math.Max(worst ?? 0, Grid.Dose[Grid.Index(cx, cy)]);
        if (worst is { } dose) Tips.Add(new($"{Text.Dose(dose)} · {Text.T("LEVEL_" + LevelOf(dose))}", LevelOf(dose) > def.MaxLevel));

        if (!check.Ok) Tips.Add(new(Reason(check), true));
        else if (def.NeedsConnection && !TouchesNetwork(def, x, y)) Tips.Add(new(Text.T("PLACE_NOT_CONNECTED"), true));
        else Tips.Add(new(Text.T("PLACE_OK"), false));
        return (new Rect2I(x, y, def.Width, def.Height), check.Ok ? Good : Bad);
    }

    private bool TouchesNetwork(BuildingDef def, int x, int y)
    {
        for (var cy = y - 1; cy <= y + def.Height; cy++)
            for (var cx = x - 1; cx <= x + def.Width; cx++)
            {
                var corner = (cx < x || cx >= x + def.Width) && (cy < y || cy >= y + def.Height);
                if (!corner && Grid.Contains(cx, cy)
                    && Sim.State.BuildingAt(Grid.Index(cx, cy)) is { Def.NeedsConnection: true } next
                    && (next.Connected || !next.Completed)) return true;
            }
        return false;
    }

    private void AddDose(int cell)
    {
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
        string.Join(", ", cost.Select(c => $"{Text.Number(c.Value)} {Text.T("RESOURCE_" + c.Key).ToLower()}"));

    /// <summary>The pointer holds the building by its middle.</summary>
    private static (int X, int Y) Corner(BuildingDef def, Vector2I cell) => (cell.X - (def.Width - 1) / 2, cell.Y - (def.Height - 1) / 2);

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

    private Vector3 MousePoint()
    {
        CellUnderMouse(out var point);
        return point;
    }

    /// <summary>The playable ground is flat, so it is enough to cut the plane at height zero.</summary>
    private Vector2I? CellUnderMouse(out Vector3 point)
    {
        point = Vector3.Zero;
        if (GetViewport().GuiGetHoveredControl() is not null && _dragStart is null) return null;
        var mouse = GetViewport().GetMousePosition();
        var camera = _session.CameraRig.Camera;
        if (new Plane(Vector3.Up, 0).IntersectsRay(camera.ProjectRayOrigin(mouse), camera.ProjectRayNormal(mouse)) is not { } hit) return null;
        point = hit;
        var cell = Space.ToCell(hit);
        return Grid.Contains(cell.X, cell.Y) ? cell : null;
    }
}
