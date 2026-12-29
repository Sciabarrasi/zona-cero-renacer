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
        public required Sprite3D Icon { get; init; }
        public int Arms { get; set; } = -1;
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
    };

    private readonly Dictionary<int, Visual> _visuals = [];
    private readonly List<MeshInstance3D> _ghosts = [];
    private readonly StandardMaterial3D _ghostMaterial = new()
    {
        Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(0.5f, 1, 0.6f, 0.5f),
        ShadingMode = BaseMaterial3D.ShadingModeEnum.PerPixel,
    };
    private GameState _state = null!;

    public void Setup(GameState state) => _state = state;

    public override void _Process(double delta)
    {
        foreach (var building in _state.Buildings) Update(building);
        if (_visuals.Count == _state.Buildings.Count) return;
        var alive = _state.Buildings.Select(b => b.Id).ToHashSet();
        foreach (var id in _visuals.Keys.Where(id => !alive.Contains(id)).ToList())
        {
            _visuals[id].Mesh.QueueFree();
            _visuals.Remove(id);
        }
    }

    /// <summary>Preview of what would be built. An empty list hides it.</summary>
    public void ShowGhosts(BuildingDef? def, IReadOnlyList<(int X, int Y, bool Ok)> places)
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
            _ghosts[i].Mesh = def.Corridor ? BuildingMeshes.Corridor(0) : BuildingMeshes.For(def);
            _ghosts[i].Position = Center(def, places[i].X, places[i].Y);
            _ghosts[i].MaterialOverride = _ghostMaterial;
            _ghosts[i].Transparency = places[i].Ok ? 0 : 0.5f;
        }
        var ok = places.Count > 0 && places.All(p => p.Ok);
        _ghostMaterial.AlbedoColor = ok ? new Color(0.55f, 1, 0.65f, 0.6f) : new Color(1, 0.4f, 0.35f, 0.6f);
    }

    private static Vector3 Center(BuildingDef def, int x, int y) =>
        Space.ToWorld(x + (def.Width - 1) / 2.0, y + (def.Height - 1) / 2.0);

    private void Update(Building b)
    {
        if (!_visuals.TryGetValue(b.Id, out var visual)) visual = Create(b);

        if (b.Def.Corridor)
        {
            var arms = CorridorArms(b);
            if (arms != visual.Arms)
            {
                visual.Arms = arms;
                visual.Mesh.Mesh = BuildingMeshes.Corridor(arms);
                visual.Status = null;
            }
        }

        if (b.BuildProgress != visual.Progress)
        {
            visual.Progress = b.BuildProgress;
            // It rises from the ground while it is being built.
            visual.Mesh.Scale = new Vector3(1, 0.12f + 0.88f * (float)b.BuildProgress, 1);
            visual.Mesh.Transparency = b.Completed ? 0 : 0.35f;
        }

        if (b.Status == visual.Status) return;
        visual.Status = b.Status;
        var lit = b.Status is BuildingStatus.Working or BuildingStatus.LowPower or BuildingStatus.StorageFull;
        var last = visual.Mesh.Mesh.GetSurfaceCount() - 1;
        if (last > 0) visual.Mesh.SetSurfaceOverrideMaterial(last, lit ? LowPoly.LightOnMaterial : LowPoly.LightOffMaterial);

        // Corridors and pines come by the dozen: an icon over each one would be noise.
        var quiet = b.Def.DragPlace && b.Status is not BuildingStatus.Disconnected;
        visual.Icon.Visible = !quiet && StatusIcons.ContainsKey(b.Status);
        if (!visual.Icon.Visible) return;
        visual.Icon.Texture = GD.Load<Texture2D>($"res://icons/{StatusIcons[b.Status]}.svg");
        visual.Icon.Modulate = b.Status is BuildingStatus.UnderConstruction or BuildingStatus.Disabled
            ? new Color("e8e4d8") : new Color("ffb04a");
    }

    private Visual Create(Building b)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = b.Def.Corridor ? BuildingMeshes.Corridor(0) : BuildingMeshes.For(b.Def),
            Position = Center(b.Def, b.X, b.Y),
        };
        if (b.Def.Id == "pine")
            mesh.RotationDegrees = new Vector3(0, 360 * Space.Hash(b.Id, 5), 0);
        var icon = new Sprite3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = 0.0004f, FixedSize = true, NoDepthTest = true,
            Position = Center(b.Def, b.X, b.Y) + Vector3.Up * 3.8f, Visible = false, TopLevel = true, RenderPriority = 5,
        };
        mesh.AddChild(icon);
        AddChild(mesh);
        return _visuals[b.Id] = new Visual { Mesh = mesh, Icon = icon };
    }

    private int CorridorArms(Building b)
    {
        return Linked(b.X + 1, b.Y, 1) | Linked(b.X - 1, b.Y, 2) | Linked(b.X, b.Y + 1, 4) | Linked(b.X, b.Y - 1, 8);

        int Linked(int x, int y, int bit) =>
            _state.Grid.Contains(x, y) && _state.BuildingAt(_state.Grid.Index(x, y)) is { Def.NeedsConnection: true } ? bit : 0;
    }
}
