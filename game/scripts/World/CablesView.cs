using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>The cables between buildings: a post at each end and two lines that hang between them.</summary>
public sealed partial class CablesView : Node3D
{
    private const float PostHeight = 3.7f;

    private readonly Dictionary<Cable, MeshInstance3D> _cables = [];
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
        foreach (var cable in _state.Cables)
        {
            if (_cables.ContainsKey(cable) || _state.BuildingById(cable.A) is not { } a || _state.BuildingById(cable.B) is not { } b) continue;
            var (from, to) = Ends(a.X, a.Y, a.Width, a.Height, b);
            AddChild(_cables[cable] = new MeshInstance3D { Mesh = Line(from, to) });
        }
        if (_cables.Count == _state.Cables.Count) return;
        foreach (var gone in _cables.Keys.Where(c => !_state.Cables.Contains(c)).ToList())
        {
            _cables[gone].QueueFree();
            _cables.Remove(gone);
        }
    }

    /// <summary>The cable that would be laid from a rectangle of cells to a building. Null hides it.</summary>
    public void ShowGhost((int X, int Y, int Width, int Height)? from, Building? to, bool ok)
    {
        _ghost.Visible = from is not null && to is not null;
        if (from is not { } f || to is null) return;
        var ends = Ends(f.X, f.Y, f.Width, f.Height, to);
        if (_ghost.Mesh is null || ends != _ghostEnds) _ghost.Mesh = Line(ends.Item1, ends.Item2);
        _ghostEnds = ends;
        _ghostMaterial.AlbedoColor = ok ? new Color(1, 0.86f, 0.4f, 0.85f) : new Color(1, 0.4f, 0.35f, 0.7f);
    }

    /// <summary>The closest points of both outlines, a little out of each one so that the posts do not go through the roofs.</summary>
    private static (Vector3, Vector3) Ends(int x, int y, int width, int height, Building b)
    {
        const float edge = 0.14f;
        Vector2 Closest(Rect2 r, Vector2 p) => p.Clamp(r.Position, r.End);
        Rect2 Metres(int cx, int cy, int w, int h) => new Rect2((cx - 0.5f) * Space.Cell, (cy - 0.5f) * Space.Cell, w * Space.Cell, h * Space.Cell).Grow(edge);
        Rect2 a = Metres(x, y, width, height), c = Metres(b.X, b.Y, b.Width, b.Height);
        var from = Closest(a, c.GetCenter());
        var to = Closest(c, from);
        from = Closest(a, to);
        return (new Vector3(from.X, 0, from.Y), new Vector3(to.X, 0, to.Y));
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
