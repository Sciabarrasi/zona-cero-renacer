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

    /// <summary>True = the buildings are seen from above without their roofs.</summary>
    public bool RoofsHidden { get; set; }
    /// <summary>Building that is not on the ground yet, or -1.</summary>
    public int HiddenId { get; set; } = -1;

    public void Setup(GameState state) => _state = state;

    /// <summary>Mines face the camp. Everything else has a fixed orientation.</summary>
    public static float YawOf(GameState state, Building b)
    {
        if (!b.Def.Mine) return 0;
        // The mouth looks at where the expedition landed.
        var angle = Mathf.Atan2((float)(state.Sector.StartX - b.CenterX), (float)(state.Sector.StartY - b.CenterY));
        return Mathf.Round(angle / (Mathf.Pi / 2)) * Mathf.Pi / 2;
    }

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
            _ghosts[i].Mesh = BuildingMeshes.Ghost(def);
            _ghosts[i].Position = Center(def, places[i].X, places[i].Y);
            _ghosts[i].MaterialOverride = _ghostMaterial;
            _ghosts[i].Transparency = places[i].Ok ? 0 : 0.5f;
        }
        var ok = places.Count > 0 && places.All(p => p.Ok);
        _ghostMaterial.AlbedoColor = ok ? new Color(0.55f, 1, 0.65f, 0.6f) : new Color(1, 0.4f, 0.35f, 0.6f);
    }

    public static Vector3 Center(BuildingDef def, int x, int y) =>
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
                var shape = BuildingMeshes.Corridor(arms);
                (visual.Mesh.Mesh, visual.Roof.Mesh) = (shape.Body, shape.Roof);
                visual.Status = null;
            }
        }

        if (b.BuildProgress != visual.Progress)
        {
            visual.Progress = b.BuildProgress;
            // It rises from the ground while it is being built.
            visual.Mesh.Scale = new Vector3(1, 0.12f + 0.88f * (float)b.BuildProgress, 1);
            visual.Mesh.Transparency = visual.Roof.Transparency = b.Completed ? 0 : 0.35f;
        }
        // The lid of the crate is its roof, and once open it stays open.
        visual.Roof.Visible = b.Def.Crate ? !b.Opened : !RoofsHidden;
        visual.Mesh.Visible = b.Id != HiddenId;
        if (b.Def.Crate)
        {
            visual.Icon.Visible = !b.Opened && b.Id != HiddenId;
            return;
        }

        if (b.Status == visual.Status) return;
        visual.Status = b.Status;
        var lit = b.Status is BuildingStatus.Working or BuildingStatus.LowPower or BuildingStatus.StorageFull;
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
        var shape = b.Def.Corridor ? BuildingMeshes.Corridor(0) : BuildingMeshes.For(b.Def);
        var mesh = new MeshInstance3D
        {
            Mesh = shape.Body, Position = Center(b.Def, b.X, b.Y), Rotation = new Vector3(0, YawOf(_state, b), 0),
        };
        var roof = new MeshInstance3D { Mesh = shape.Roof };
        mesh.AddChild(roof);
        if (b.Def.Id == "pine")
            mesh.RotationDegrees = new Vector3(0, 360 * Space.Hash(b.Id, 5), 0);
        var icon = new Sprite3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = 0.0004f, FixedSize = true, NoDepthTest = true,
            Position = Center(b.Def, b.X, b.Y) + Vector3.Up * 5.8f, Visible = false, TopLevel = true, RenderPriority = 5,
        };
        if (b.Def.Crate) (icon.Texture, icon.Modulate, icon.PixelSize) = (Ui.Make.Icon("crate"), new Color("ffe28a"), 0.0006f);
        mesh.AddChild(icon);
        AddChild(mesh);
        return _visuals[b.Id] = new Visual { Mesh = mesh, Roof = roof, Icon = icon };
    }

    private int CorridorArms(Building b)
    {
        return Linked(b.X + 1, b.Y, 1) | Linked(b.X - 1, b.Y, 2) | Linked(b.X, b.Y + 1, 4) | Linked(b.X, b.Y - 1, 8);

        int Linked(int x, int y, int bit) =>
            _state.Grid.Contains(x, y) && _state.BuildingAt(_state.Grid.Index(x, y)) is { Def.NeedsConnection: true } ? bit : 0;
    }
}
