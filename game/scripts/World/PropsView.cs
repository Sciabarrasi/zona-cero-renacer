using Godot;
using ZonaCero.Sim;

namespace ZonaCero.Game.World;

/// <summary>Repeated small things: grass, trees, rubble and buried hotspots. All drawn with MultiMesh.</summary>
public sealed partial class PropsView : Node3D
{
    private const int TuftsPerCell = 5;
    private const double RefreshSeconds = 1;

    private GameState _state = null!;
    private MultiMeshInstance3D _grass = null!, _flowers = null!, _deadTrees = null!, _liveTrees = null!, _rubble = null!, _hotspots = null!;
    private double _refresh;

    public void Setup(GameState state)
    {
        _state = state;
        _grass = Add(new LowPoly()
            .Cylinder(-0.12f, 0, 0, 0.09f, 0.42f, "6d9440", 3, 0).Cylinder(0.1f, 0, 0.08f, 0.08f, 0.55f, "7da648", 3, 0)
            .Cylinder(0.05f, 0, -0.13f, 0.08f, 0.36f, "5d8638", 3, 0).Build(), shadows: false);
        _flowers = Add(new LowPoly()
            .Cylinder(0, 0, 0, 0.03f, 0.35f, "6d9440", 3).Cylinder(0, 0.33f, 0, 0.1f, 0.09f, "f0e3a2", 5).Build(), shadows: false);
        _deadTrees = Add(new LowPoly()
            .Cylinder(0, 0, 0, 0.16f, 2.3f, "57504a", 5, 0.35f)
            .At(new Vector3(0, 1.2f, 0), 20, 0, 48).Cylinder(0, 0, 0, 0.07f, 1.0f, "57504a", 4, 0.3f)
            .At(new Vector3(0, 1.5f, 0), 140, 0, 42).Cylinder(0, 0, 0, 0.06f, 0.9f, "5f5750", 4, 0.3f)
            .At(new Vector3(0, 1.0f, 0), 250, 0, 55).Cylinder(0, 0, 0, 0.06f, 0.8f, "5f5750", 4, 0.3f).Build());
        _liveTrees = Add(new LowPoly()
            .Cylinder(0, 0, 0, 0.16f, 1.2f, "6b4f38", 5, 0.7f)
            .Dome(0, 1.05f, 0, 0.95f, "5f8f3e", 8, 3).Dome(0.35f, 1.6f, 0.2f, 0.7f, "74a549", 7, 3).Build());
        _rubble = Add(new LowPoly()
            .At(new Vector3(-0.3f, 0, 0.1f), 20, 0, 8).Box(0, 0, 0, 0.9f, 0.4f, 0.7f, "7d7a73")
            .At(new Vector3(0.4f, 0, -0.3f), 55, 12, 0).Box(0, 0, 0, 0.7f, 0.3f, 0.5f, "8f5a40")
            .At(new Vector3(0.2f, 0.25f, 0.2f), 100, 0, 25).Box(0, 0, 0, 1.1f, 0.12f, 0.14f, "5c605f")
            .At(new Vector3(0.45f, 0, 0.55f), 10).Box(0, 0, 0, 0.35f, 0.25f, 0.35f, "6b6862").Build());
        _hotspots = Add(new LowPoly()
            .Cylinder(0, 0, 0, 0.95f, 0.35f, "2c2a2b", 8, 0.6f)
            .At(new Vector3(0.1f, 0.2f, 0), 30, 20, 14).Box(0, 0, 0, 0.7f, 0.5f, 0.45f, "474349")
            .At(new Vector3(-0.35f, 0.2f, 0.25f), 70, 0, 30).Box(0, 0, 0, 0.4f, 0.35f, 0.3f, "3a363c").Origin()
            .Cylinder(0.75f, 0, 0.75f, 0.04f, 1.7f, "c9c4b6", 4)
            .At(new Vector3(0.75f, 1.45f, 0.79f), 0, 90).Cylinder(0, 0, 0, 0.42f, 0.05f, "e0b43f", 3)
            .At(new Vector3(0.75f, 1.45f, 0.85f), 0, 90).Cylinder(0, 0, 0, 0.17f, 0.03f, "2c2a2b", 3).Build());
        Refresh();
    }

    public override void _Process(double delta)
    {
        _refresh -= delta;
        if (_refresh <= 0) Refresh();
    }

    public void Refresh()
    {
        _refresh = RefreshSeconds;
        var grid = _state.Grid;
        List<Transform3D> grass = [], flowers = [], dead = [], live = [], rubble = [], hotspots = [];
        for (var cell = 0; cell < grid.Count; cell++)
        {
            if (grid.Debris[cell]) rubble.Add(Placed(cell, 1, 0.35f, 0.8f + 0.4f * Space.Hash(cell, 2)));

            var green = (float)grid.Vegetation[cell];
            if (grid.Tree[cell])
            {
                var size = 0.75f + 0.6f * Space.Hash(cell, 3);
                if (green < 0.3f) dead.Add(Placed(cell, 4, 0.4f, size));
                // It grows from the dry trunk, without a sudden change of size.
                else live.Add(Placed(cell, 4, 0.4f, size * Mathf.Lerp(0.5f, 1.15f, (green - 0.3f) / 0.7f)));
            }

            if (green < 0.1f || grid.BuildingAt[cell] >= 0 && _state.BuildingAt(cell) is { Def.Seals: true }) continue;
            for (var i = 0; i < TuftsPerCell; i++)
            {
                // Tufts come up one after another.
                var growth = Mathf.Clamp((green - 0.1f - 0.1f * i) / 0.4f, 0, 1);
                if (growth <= 0) break;
                grass.Add(Placed(cell, 10 + i * 3, 0.95f, growth * (0.7f + 0.7f * Space.Hash(cell, 40 + i))));
            }
            if (green > 0.85f && Space.Hash(cell, 60) < 0.22f) flowers.Add(Placed(cell, 61, 0.8f, (green - 0.85f) / 0.15f));
        }
        foreach (var h in grid.Hotspots)
            if (h.Active && grid.Measured[h.Cell])
                hotspots.Add(new Transform3D(Basis.Identity, Space.ToWorld(grid, h.Cell)));

        Fill(_grass, grass);
        Fill(_flowers, flowers);
        Fill(_deadTrees, dead);
        Fill(_liveTrees, live);
        Fill(_rubble, rubble);
        Fill(_hotspots, hotspots);
    }

    private Transform3D Placed(int cell, int salt, float spread, float scale)
    {
        var offset = new Vector3(Space.Hash(cell, salt) * 2 - 1, 0, Space.Hash(cell, salt + 1) * 2 - 1) * spread;
        var basis = Basis.FromEuler(new Vector3(0, Space.Hash(cell, salt + 2) * Mathf.Tau, 0)).Scaled(Vector3.One * scale);
        return new Transform3D(basis, Space.ToWorld(_state.Grid, cell) + offset);
    }

    private MultiMeshInstance3D Add(Mesh mesh, bool shadows = true)
    {
        var node = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = mesh },
            CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(node);
        return node;
    }

    private static void Fill(MultiMeshInstance3D node, List<Transform3D> items)
    {
        var multimesh = node.Multimesh;
        // The capacity only grows: changing it recreates the buffer.
        if (multimesh.InstanceCount < items.Count) multimesh.InstanceCount = Math.Max(items.Count, multimesh.InstanceCount * 2);
        multimesh.VisibleInstanceCount = items.Count;
        node.Visible = items.Count > 0;
        if (items.Count == 0) return;

        // One single upload: a call per instance would be noticeable with thousands of tufts.
        var buffer = new float[multimesh.InstanceCount * 12];
        for (var i = 0; i < items.Count; i++)
        {
            var (b, o) = (items[i].Basis, items[i].Origin);
            var at = i * 12;
            (buffer[at], buffer[at + 1], buffer[at + 2], buffer[at + 3]) = (b.X.X, b.Y.X, b.Z.X, o.X);
            (buffer[at + 4], buffer[at + 5], buffer[at + 6], buffer[at + 7]) = (b.X.Y, b.Y.Y, b.Z.Y, o.Y);
            (buffer[at + 8], buffer[at + 9], buffer[at + 10], buffer[at + 11]) = (b.X.Z, b.Y.Z, b.Z.Z, o.Z);
        }
        multimesh.Buffer = buffer;
    }
}
