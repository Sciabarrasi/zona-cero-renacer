using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>One node per building, kept in step with the simulation. Also draws the preview when placing.</summary>
public sealed partial class BuildingsView : Node3D
{
    private sealed class Visual
    {
        public required MeshInstance3D Mesh { get; init; }
        public required MeshInstance3D Roof { get; init; }
        public required Sprite3D Icon { get; init; }
        /// <summary>Only in wind turbines: what faces the wind and what turns.</summary>
        public Node3D? Head { get; init; }
        public Node3D? Blades { get; init; }
        /// <summary>Only in collectors: how full they are.</summary>
        public MeshInstance3D? Gauge { get; init; }
        public BuildingStatus? Status { get; set; }
        public double Progress { get; set; } = -1;
    }

    private static readonly Dictionary<BuildingStatus, string> StatusIcons = new()
    {
        [BuildingStatus.UnderConstruction] = "build",
        [BuildingStatus.Disabled] = "pause",
        [BuildingStatus.Disconnected] = "link",
        [BuildingStatus.NoWorkers] = "worker",
        [BuildingStatus.NoPower] = "energy",
        [BuildingStatus.LowPower] = "energy",
        [BuildingStatus.NoInput] = "alert",
        [BuildingStatus.Empty] = "alert",
        [BuildingStatus.Exhausted] = "pick",
        [BuildingStatus.Broken] = "bolt_off",
    };

    private readonly Dictionary<int, Visual> _visuals = [];
    private readonly List<MeshInstance3D> _ghosts = [];
    private readonly StandardMaterial3D _ghostMaterial = new()
    {
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.5f, 1, 0.6f, 0.5f),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
    };
    private GameState _state = null!;
    private (int Count, int Next) _layout = (-1, -1);
    private float _spin;

    /// <summary>True = the buildings are seen from above without their roofs.</summary>
    public bool RoofsHidden { get; set; }
    /// <summary>Building that is not on the ground yet, or -1.</summary>
    public int HiddenId { get; set; } = -1;
    /// <summary>Building whose inside is being furnished, or -1. Its roof is hidden whatever the rest do.</summary>
    public int EditedId { get; set; } = -1;

    public void Setup(GameState state) => _state = state;

    public override void _Process(double delta)
    {
        _spin += (float)delta;
        // Doors and corridors depend on the neighbours, which change only when something is built or demolished.
        var layout = (_state.Buildings.Count, _state.NextBuildingId);
        var changed = layout != _layout;
        _layout = layout;
        foreach (var building in _state.Buildings) Update(building, changed, (float)delta);
        if (_visuals.Count == _state.Buildings.Count) return;
        var alive = _state.Buildings.Select(b => b.Id).ToHashSet();
        foreach (var id in _visuals.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            _visuals[id].Mesh.QueueFree();
            _visuals.Remove(id);
        }
    }

    /// <summary>Preview of what would be built. An empty list hides it.</summary>
    public void ShowGhosts(BuildingDef? def, int size, int turn, IReadOnlyList<(int X, int Y, bool Ok)> places, BridgeSystem.Span? bridge = null)
    {
        while (_ghosts.Count < places.Count)
        {
            var ghost = new MeshInstance3D { CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
            AddChild(ghost);
            _ghosts.Add(ghost);
        }
        for (var i = 0; i < _ghosts.Count; i++)
        {
            _ghosts[i].Visible = def is not null && i < places.Count;
            if (def is null || i >= places.Count) continue;
            var (shape, cells) = (def.SizeAt(size), def.Footprint(size, turn));
            // As long as it has to be, and always drawn from north to south.
            if (bridge is { } span) (shape, cells, turn) = (new SizeDef { Width = 2, Height = span.Length }, new SizeDef { Width = span.Width, Height = span.Height }, span.AlongX ? 1 : 0);
            _ghosts[i].Mesh = BuildingMeshes.Ghost(def, shape.Width, shape.Height);
            _ghosts[i].Position = Center(places[i].X, places[i].Y, cells.Width, cells.Height);
            _ghosts[i].Rotation = new Vector3(0, FurnitureView.YawOf(turn), 0);
            _ghosts[i].MaterialOverride = _ghostMaterial;
            _ghosts[i].Transparency = places[i].Ok ? 0 : 0.5f;
        }
        var ok = places.Count > 0 && places.All(p => p.Ok);
        _ghostMaterial.AlbedoColor = ok ? new Color(0.55f, 1, 0.65f, 0.6f) : new Color(1, 0.4f, 0.35f, 0.6f);
    }

    public static Vector3 Center(Building b) => Space.ToWorld(b.CenterX, b.CenterY);
    private static Vector3 Center(int x, int y, int width, int height) => Space.ToWorld(x + (width - 1) / 2.0, y + (height - 1) / 2.0);

    private void Update(Building b, bool layoutChanged, float delta)
    {
        if (!_visuals.TryGetValue(b.Id, out var visual)) visual = Create(b);
        // Its entrance is boarded up when it runs out.
        if (b.Def.Mine && b.Status != visual.Status) layoutChanged = true;

        if (layoutChanged && ShapeOf(b) is var shape && shape.Body != visual.Mesh.Mesh)
        {
            (visual.Mesh.Mesh, visual.Roof.Mesh) = (shape.Body, shape.Roof);
            visual.Status = null;
        }
        if (visual.Head is not null && b.Completed)
        {
            // It faces where the wind comes from, and stops when there is not enough.
            var facing = Mathf.Atan2(-(float)Math.Cos(_state.Wind.Angle), -(float)Math.Sin(_state.Wind.Angle)) - visual.Mesh.Rotation.Y;
            visual.Head.Rotation = new Vector3(0, Mathf.LerpAngle(visual.Head.Rotation.Y, facing, 1 - Mathf.Exp(-delta * 0.8f)), 0);
            visual.Blades!.RotateZ(-delta * (float)(b.Status == BuildingStatus.Working ? 0.8 + 3.6 * Sim.World.Daylight.WindOutput(_state) : 0));
        }
        if (visual.Gauge is { } gauge)
        {
            var economy = _state.Economy;
            gauge.Visible = b.Completed;
            gauge.Scale = new Vector3(1, Mathf.Clamp((float)economy.Fill(ResourceType.Energy), 0.02f, 1), 1);
        }

        if (b.BuildProgress != visual.Progress)
        {
            visual.Progress = b.BuildProgress;
            // It rises from the ground while it is being built. A mine is part of the mountain, which was already there.
            visual.Mesh.Scale = new Vector3(1, b.Def.Mine ? 1 : 0.12f + 0.88f * (float)b.BuildProgress, 1);
            visual.Mesh.Transparency = visual.Roof.Transparency = b.Completed || b.Def.Mine ? 0 : 0.35f;
        }
        // The lid of the crate is its roof, and once open it stays open.
        visual.Roof.Visible = b.Def.Crate ? !b.Opened : !RoofsHidden && b.Id != EditedId;
        visual.Mesh.Visible = b.Id != HiddenId && !(b.Def.Mine && MiningSystem.IsClosed(_state, b));
        if (b.Def.Crate)
        {
            visual.Icon.Visible = !b.Opened && !_state.IntroPending;
            return;
        }

        if (b.Status == visual.Status) return;
        visual.Status = b.Status;
        var lit = b.Status is BuildingStatus.Working or BuildingStatus.LowPower or BuildingStatus.StorageFull or BuildingStatus.NoWind or BuildingStatus.NoSun;
        SetLights(visual.Mesh, lit);
        SetLights(visual.Roof, lit);

        // Corridors and pines come by the dozen, and there are more mines than teams: icons there would be noise.
        var quiet = b.Def.DragPlace && b.Status is not BuildingStatus.Disconnected;
        visual.Icon.Visible = !quiet && !b.Def.Mine && StatusIcons.ContainsKey(b.Status);
        if (!visual.Icon.Visible) return;
        visual.Icon.Texture = GD.Load<Texture2D>($"res://icons/{StatusIcons[b.Status]}.svg");
        visual.Icon.Modulate = b.Status is BuildingStatus.UnderConstruction or BuildingStatus.Disabled
            ? new Color("e8e4d8") : b.Status == BuildingStatus.Broken ? new Color("ff6a58") : new Color("ffb04a");
    }

    private static void SetLights(MeshInstance3D node, bool lit)
    {
        if (node.Mesh is not { } mesh) return;
        for (var i = 0; i < mesh.GetSurfaceCount(); i++)
            if (mesh.SurfaceGetMaterial(i) == LowPoly.LightOffMaterial)
                node.SetSurfaceOverrideMaterial(i, lit ? LowPoly.LightOnMaterial : null);
    }

    private Visual Create(Building b)
    {
        var shape = ShapeOf(b);
        var mesh = new MeshInstance3D
        {
            Mesh = shape.Body, Position = Center(b), Rotation = new Vector3(0, FurnitureView.YawOf(b.Turn), 0),
        };
        var roof = new MeshInstance3D { Mesh = shape.Roof };
        mesh.AddChild(roof);
        if (b.Def.Id == "pine")
            mesh.RotationDegrees = new Vector3(0, 360 * Space.Hash(b.Id, 5), 0);
        var icon = new Sprite3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = 0.0004f, FixedSize = true, NoDepthTest = true,
            Position = Center(b) + Vector3.Up * 5.8f, Visible = false, TopLevel = true, RenderPriority = 5,
        };
        if (b.Def.Crate) (icon.Texture, icon.Modulate, icon.PixelSize) = (Ui.Make.Icon("crate"), new Color("ffe28a"), 0.0006f);
        mesh.AddChild(icon);
        AddChild(mesh);

        Node3D? head = null, blades = null;
        MeshInstance3D? gauge = null;
        if (b.Def.Id == "wind_turbine")
        {
            var (headMesh, bladesMesh) = BuildingMeshes.Turbine();
            head = new MeshInstance3D { Mesh = headMesh, Position = new Vector3(0, BuildingMeshes.HubHeight, 0) };
            blades = new MeshInstance3D { Mesh = bladesMesh, Position = new Vector3(0, 0, BuildingMeshes.HubReach), Rotation = new Vector3(0, 0, Mathf.Tau * Space.Hash(b.Id, 3)) };
            head.AddChild(blades);
            mesh.AddChild(head);
        }
        if (b.Def.Id == "energy_collector")
        {
            gauge = new MeshInstance3D { Mesh = GaugeMesh, Position = new Vector3(0, 0.46f, 1.74f) };
            mesh.AddChild(gauge);
        }
        return _visuals[b.Id] = new Visual { Mesh = mesh, Roof = roof, Icon = icon, Head = head, Blades = blades, Gauge = gauge };
    }

    /// <summary>A metre and a half tall when full. Its origin is at its foot, to scale it.</summary>
    private static readonly Lazy<Mesh> Gauges = new(() =>
    {
        var mesh = new LowPoly().Box(0, 0, 0, 0.42f, 1.55f, 0.04f, "8fe07a", light: true).Build();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { AlbedoColor = new Color("8fe07a"), EmissionEnabled = true, Emission = new Color("7ad862"), EmissionEnergyMultiplier = 1.2f });
        return mesh;
    });
    private static Mesh GaugeMesh => Gauges.Value;

    private BuildingShape ShapeOf(Building b) => b.Def.Corridor
        ? BuildingMeshes.Corridor([LinkOf(b, 0), LinkOf(b, 1), LinkOf(b, 2), LinkOf(b, 3)])
        : MiningSystem.IsExhausted(b) ? BuildingMeshes.ExhaustedMine(b.Def)
        : BuildingMeshes.For(b.Def, b.Turn % 2 == 0 ? b.Width : b.Height, b.Turn % 2 == 0 ? b.Height : b.Width, BuildingMeshes.IsRoom(b.Def) ? DoorsOf(b) : []);

    private static readonly Vector2I[] Ways = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];

    /// <summary>A direction of the map, as it is seen from a building with those quarter turns.</summary>
    private static Vector2I Unturn(Vector2I way, int turn)
    {
        for (var i = 0; i < turn; i++) way = new(way.Y, -way.X);
        return way;
    }

    /// <summary>A door in a side of the map, in the axes of the shape of the building, which is turned with it.</summary>
    private static Door Turned(Door door, int turn)
    {
        var along = Unturn(door.Side < 2 ? new(0, 1) : new(1, 0), turn);
        return door with { Side = Array.IndexOf(Ways, Unturn(Ways[door.Side], turn)), Offset = door.Offset * (along.X + along.Y) };
    }

    private Building? At(int x, int y) => _state.Grid.Contains(x, y) ? _state.BuildingAt(_state.Grid.Index(x, y)) : null;

    private static bool IsWalkedInto(Building b) => BuildingMeshes.IsRoom(b.Def) || b.Def.Id == "shelter";

    private Link LinkOf(Building corridor, int side)
    {
        var way = Ways[side];
        return At(corridor.X + way.X, corridor.Y + way.Y) switch
        {
            { Def.Corridor: true } => Link.Corridor,
            { } room when IsWalkedInto(room) => OpensInto(corridor.X, corridor.Y, way, room) ? Link.Room : Link.None,
            { Def.NeedsConnection: true } => Link.Pipe,
            _ => Link.None,
        };
    }

    /// <summary>A corridor that runs along a wall opens into the building only once, in the middle of that stretch.</summary>
    private bool OpensInto(int x, int y, Vector2I way, Building room)
    {
        var along = new Vector2I(Math.Abs(way.Y), Math.Abs(way.X));
        int before = 0, after = 0;
        while (Touches(-(before + 1))) before++;
        while (Touches(after + 1)) after++;
        return before == (before + after) / 2;

        bool Touches(int step)
        {
            int cx = x + along.X * step, cy = y + along.Y * step;
            return At(cx, cy) is { Def.Corridor: true } && At(cx + way.X, cy + way.Y) == room;
        }
    }

    /// <summary>One towards each corridor and each room next to it, and another one to the outside, at the front if possible. In the axes of its shape.</summary>
    private List<Door> DoorsOf(Building b)
    {
        var doors = new List<Door>();
        for (var side = 0; side < 4; side++)
        {
            var way = Ways[side];
            var length = side < 2 ? b.Height : b.Width;
            var shared = new Dictionary<Building, List<int>>();
            for (var i = 0; i < length; i++)
            {
                var (x, y) = Beyond(b, side, i);
                if (At(x, y) is not { } next || next == b) continue;
                if (next.Def.Corridor && OpensInto(x, y, -way, b)) doors.Add(new Door(side, Offset(i, length), false));
                else if (IsWalkedInto(next))
                {
                    if (!shared.TryGetValue(next, out var cells)) shared[next] = cells = [];
                    cells.Add(i);
                }
            }
            foreach (var cells in shared.Values) doors.Add(new Door(side, Offset(cells[(cells.Count - 1) / 2], length), false));
        }
        foreach (var side in new[] { 2, 0, 1, 3 }.Select(s => Array.FindIndex(Ways, way => Unturn(way, b.Turn) == Ways[s])))
        {
            var length = side < 2 ? b.Height : b.Width;
            // In the middle, which with an even number of cells is between two of them.
            int first = (length - 1) / 2, last = length / 2;
            if (Enumerable.Range(first - 1, last - first + 3).Where(i => i >= 0 && i < length).Any(i => Beyond(b, side, i) is var (x, y) && At(x, y) is { } next && (next.Def.Corridor || i >= first && i <= last && next.Def.AreaShielding == 0))) continue;
            doors.Add(new Door(side, 0, true));
            break;
        }
        return [.. doors.Select(d => Turned(d, b.Turn))];

        static float Offset(int cell, int length) => (cell - (length - 1) / 2f) * Space.Cell;
    }

    /// <summary>Cell in front of one side of a building.</summary>
    private static (int X, int Y) Beyond(Building b, int side, int along) => side switch
    {
        0 => (b.X + b.Width, b.Y + along),
        1 => (b.X - 1, b.Y + along),
        2 => (b.X + along, b.Y + b.Height),
        _ => (b.X + along, b.Y - 1),
    };
}
