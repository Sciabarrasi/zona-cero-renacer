using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>The cables between buildings: a post at each end and two lines that hang between them.</summary>
public sealed partial class CablesView : Node3D
{
    private const float PostHeight = 3.7f;

    private readonly Dictionary<Cable, (MeshInstance3D Node, Vector3 From, Vector3 To)> _cables = [];
    private (int Count, int Next) _layout = (-1, -1);
    private readonly MeshInstance3D _ghost = new() { Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    private readonly StandardMaterial3D _ghostMaterial = new() { Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    private (Vector3, Vector3) _ghostEnds;
    private GameState _state = null!;

    public void Setup(GameState state)
    {
        _state = state;
        _ghost.MaterialOverride = _ghostMaterial;
        AddChild(_ghost);
    }

    public override void _Process(double delta)
    {
        // A corner that was free may be taken by a new building, and then its post goes to another one.
        var layout = (_state.Buildings.Count, _state.NextBuildingId);
        var changed = layout != _layout;
        _layout = layout;
        foreach (var cable in _state.Cables)
        {
            var known = _cables.TryGetValue(cable, out var old);
            if (known && !changed || _state.BuildingById(cable.A) is not { } a || _state.BuildingById(cable.B) is not { } b) continue;
            var (from, to) = Ends(new(a.X, a.Y, a.Width, a.Height), new(b.X, b.Y, b.Width, b.Height));
            if (known && (from, to) == (old.From, old.To)) continue;
            var node = known ? old.Node : new MeshInstance3D();
            node.Mesh = Line(from, to);
            if (!known) AddChild(node);
            _cables[cable] = (node, from, to);
        }
        if (_cables.Count == _state.Cables.Count) return;
        foreach (var gone in _cables.Keys.Where(c => !_state.Cables.Contains(c)).ToList())
        {
            _cables[gone].Node.QueueFree();
            _cables.Remove(gone);
        }
    }

    /// <summary>Where the two posts of a cable are.</summary>
    public (Vector3 From, Vector3 To)? PostsOf(Cable cable) => _cables.TryGetValue(cable, out var known) ? (known.From, known.To) : null;

    /// <summary>The cable that would be laid from a rectangle of cells to a building. Null hides it.</summary>
    public void ShowGhost((int X, int Y, int Width, int Height)? from, Building? to, bool ok)
    {
        _ghost.Visible = from is not null && to is not null;
        if (from is not { } f || to is null) return;
        var ends = Ends(new(f.X, f.Y, f.Width, f.Height), new(to.X, to.Y, to.Width, to.Height));
        if (_ghost.Mesh is null || ends != _ghostEnds) _ghost.Mesh = Line(ends.Item1, ends.Item2);
        _ghostEnds = ends;
        _ghostMaterial.AlbedoColor = ok ? new Color(1, 0.86f, 0.4f, 0.85f) : new Color(1, 0.4f, 0.35f, 0.7f);
    }

    /// <summary>
    /// The posts always stand at a corner, where there are no doors or windows to cover. Of all of them, the two closest
    /// ones that are out of any other building and whose lines do not go over the buildings they join.
    /// </summary>
    private (Vector3, Vector3) Ends(Rect2I a, Rect2I b)
    {
        var best = (Vector2.Zero, Vector2.Zero);
        var least = float.MaxValue;
        foreach (var (from, fromCost) in Corners(a, b))
            foreach (var (to, toCost) in Corners(b, a))
            {
                var cost = from.DistanceTo(to) + fromCost + toCost + (Crosses(a, from, to) ? 60 : 0) + (Crosses(b, from, to) ? 60 : 0);
                if (cost >= least) continue;
                least = cost;
                best = (from, to);
            }
        return (new Vector3(best.Item1.X, 0, best.Item1.Y), new Vector3(best.Item2.X, 0, best.Item2.Y));
    }

    /// <summary>A little out of each corner, so that the posts do not go through the roofs, and how bad a place it is.</summary>
    private IEnumerable<(Vector2 At, float Cost)> Corners(Rect2I r, Rect2I other)
    {
        const float edge = 0.28f;
        var metres = Metres(r).Grow(edge);
        foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) })
        {
            // The cell that touches the building only by that corner.
            var cell = new Vector2I(x == 0 ? r.Position.X - 1 : r.End.X, y == 0 ? r.Position.Y - 1 : r.End.Y);
            var cost = 0f;
            if (!_state.Grid.Contains(cell.X, cell.Y) || other.HasPoint(cell)) cost = 200;
            else if (_state.Grid.Index(cell.X, cell.Y) is var index && (_state.Grid.BuildingAt[index] >= 0 || !_state.Grid.IsLand(index))) cost = 200;
            else if (_state.Grid.Tree[index]) cost = 3;
            yield return (metres.Position + metres.Size * new Vector2(x, y), cost);
        }
    }

    private static Rect2 Metres(Rect2I r) => new((r.Position - Vector2.One * 0.5f) * Space.Cell, (Vector2)r.Size * Space.Cell);

    private static bool Crosses(Rect2I r, Vector2 from, Vector2 to)
    {
        var inner = Metres(r);
        for (var i = 1; i < 24; i++) if (inner.HasPoint(from.Lerp(to, i / 24f))) return true;
        return false;
    }

    private static Mesh Line(Vector3 from, Vector3 to)
    {
        const string wood = "6b4f38", black = "23282a", orange = "d9803b";
        var s = new LowPoly();
        var way = (to - from) with { Y = 0 };
        var length = way.Length();
        var side = length < 0.01f ? Vector3.Right : new Vector3(-way.Z, 0, way.X) / length;
        foreach (var end in new[] { from, to })
        {
            s.Beam(end, end + Vector3.Up * PostHeight, 0.16f, wood).Beam(end + Vector3.Up * (PostHeight - 0.25f) - side * 0.5f, end + Vector3.Up * (PostHeight - 0.25f) + side * 0.5f, 0.11f, wood);
            foreach (var hand in new[] { -0.42f, 0.42f }) s.Box(end.X + side.X * hand, PostHeight - 0.2f, end.Z + side.Z * hand, 0.12f, 0.16f, 0.12f, orange);
        }
        // It hangs more the longer it is.
        var sag = Math.Min(1.3f, 0.12f + length * 0.045f);
        var pieces = Math.Max(4, Mathf.CeilToInt(length / 1.6f));
        foreach (var hand in new[] { -0.42f, 0.42f })
        {
            Vector3 At(float t) => from + way * t + side * hand + Vector3.Up * (PostHeight - 0.06f - sag * 4 * t * (1 - t));
            for (var i = 0; i < pieces; i++) s.Beam(At(i / (float)pieces), At((i + 1) / (float)pieces), 0.07f, black);
        }
        return s.Build();
    }
}
