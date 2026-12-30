using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>Draws what is inside the buildings, all together with one MultiMesh per kind of piece, and the preview of what is being placed.</summary>
public sealed partial class FurnitureView : Node3D
{
    private const double RefreshSeconds = 0.25;
    /// <summary>Height of the floor of the rooms.</summary>
    public const float FloorHeight = 0.22f;

    private readonly Dictionary<(string Id, bool Lit), MultiMeshInstance3D> _batches = [];
    private readonly Dictionary<(string Id, bool Lit), List<Transform3D>> _places = [];
    private readonly Dictionary<(int, int), Mesh> _grids = [];
    private readonly MeshInstance3D _ghost = new() { Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    private readonly MeshInstance3D _grid = new() { Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
    private readonly MeshInstance3D _mark = new()
    {
        Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Mesh = new BoxMesh { Size = new Vector3(1, 0.03f, 1) },
        MaterialOverride = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1, 0.89f, 0.54f, 0.55f),
        },
    };
    private readonly StandardMaterial3D _ghostMaterial = new() { Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    private GameState _state = null!;
    private double _wait;

    public bool RoofsHidden { get; set; }
    /// <summary>Building whose inside is being furnished, or -1.</summary>
    public int EditedId { get; set; } = -1;

    public void Setup(GameState state)
    {
        _state = state;
        AddChild(_ghost);
        AddChild(_grid);
        AddChild(_mark);
        _ghost.MaterialOverride = _ghostMaterial;
    }

    public static float YawOf(int turn) => -turn * Mathf.Pi / 2;

    public static Transform3D PlaceOf(Building b, Furniture f) => PlaceOf(b, f.X, f.Y, f.Width, f.Height, f.Turn);

    private static Transform3D PlaceOf(Building b, int x, int y, int width, int height, int turn) => new(
        Basis.FromEuler(new Vector3(0, YawOf(turn), 0)),
        BuildingsView.Center(b) + new Vector3(x + (width - Interior.Width(b)) / 2f, FloorHeight, y + (height - Interior.Height(b)) / 2f));

    /// <summary>Tile of the inside of a building under a point of the ground. It may be out of it.</summary>
    public static (float X, float Y) TileAt(Building b, Vector3 point)
    {
        var from = point - BuildingsView.Center(b);
        return (from.X + Interior.Width(b) / 2f, from.Z + Interior.Height(b) / 2f);
    }

    /// <summary>Point of the floor of a building, in its tiles.</summary>
    public static Vector3 PointOf(Building b, float x, float y) =>
        BuildingsView.Center(b) + new Vector3(x - Interior.Width(b) / 2f, FloorHeight, y - Interior.Height(b) / 2f);

    /// <summary>So that an order of the player is seen at once.</summary>
    public void RefreshNow() => _wait = 0;

    /// <summary>Tiles of the building that is being furnished, the piece that would be placed and the one that is selected.</summary>
    public void ShowEditor(Building? b, FurnitureDef? piece, int x, int y, int turn, bool ok, Furniture? selected)
    {
        _grid.Visible = b is not null;
        _ghost.Visible = b is not null && piece is not null;
        _mark.Visible = b is not null && selected is not null;
        if (b is null) return;
        _grid.Mesh = GridOf(Interior.Width(b), Interior.Height(b));
        _grid.Position = BuildingsView.Center(b) + new Vector3(0, FloorHeight + 0.01f, 0);
        if (selected is not null)
            _mark.Transform = PlaceOf(b, selected.X, selected.Y, selected.Width, selected.Height, 0).ScaledLocal(new Vector3(selected.Width, 1, selected.Height)).Translated(new Vector3(0, 0.02f, 0));
        if (piece is null) return;
        var (width, height) = turn % 2 == 0 ? (piece.Width, piece.Height) : (piece.Height, piece.Width);
        _ghost.Mesh = FurnitureMeshes.For(piece.Id);
        _ghost.Transform = PlaceOf(b, x, y, width, height, turn);
        _ghostMaterial.AlbedoColor = ok ? new Color(0.55f, 1, 0.65f, 0.65f) : new Color(1, 0.4f, 0.35f, 0.65f);
    }

    public override void _Process(double delta)
    {
        if ((_wait -= delta) > 0) return;
        _wait = RefreshSeconds;
        foreach (var places in _places.Values) places.Clear();
        foreach (var b in _state.Buildings)
        {
            // The glass of the dome lets it be seen from outside.
            if (b.Furniture.Count == 0 || !b.Completed || !RoofsHidden && b.Id != EditedId && b.Def.Id != "greenhouse") continue;
            foreach (var f in b.Furniture)
            {
                var place = PlaceOf(b, f);
                var lit = f.Enabled && b.Connected && b.Enabled && b.Status is not (BuildingStatus.NoPower or BuildingStatus.Broken);
                Add(f.Def.Id, lit, place);
                if (f.Def.CycleSeconds > 0) Add(f.Def.Id + "_plants", false, place.ScaledLocal(Vector3.One * (0.25f + 0.75f * (float)f.Growth)).Translated(new Vector3(0, 0.5f * (0.75f - 0.75f * (float)f.Growth), 0)));
            }
        }
        foreach (var (key, places) in _places)
        {
            var mesh = _batches[key].Multimesh;
            if (mesh.InstanceCount < places.Count) mesh.InstanceCount = places.Count * 2;
            mesh.VisibleInstanceCount = places.Count;
            for (var i = 0; i < places.Count; i++) mesh.SetInstanceTransform(i, places[i]);
        }
    }

    private void Add(string id, bool lit, Transform3D place)
    {
        var key = (id, lit);
        if (!_places.TryGetValue(key, out var places))
        {
            _places[key] = places = [];
            const string plants = "_plants";
            var mesh = id.EndsWith(plants) ? FurnitureMeshes.Plants(id[..^plants.Length])! : FurnitureMeshes.For(id);
            _batches[key] = new MultiMeshInstance3D
            {
                Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = lit ? Lit(mesh) : mesh, InstanceCount = 8, VisibleInstanceCount = 0 },
            };
            AddChild(_batches[key]);
        }
        places.Add(place);
    }

    /// <summary>The same mesh with its screens on. A MultiMesh cannot change the material of a single surface.</summary>
    private static Mesh Lit(Mesh mesh)
    {
        var copy = (Mesh)mesh.Duplicate();
        for (var i = 0; i < copy.GetSurfaceCount(); i++)
            if (copy.SurfaceGetMaterial(i) == LowPoly.LightOffMaterial) copy.SurfaceSetMaterial(i, LowPoly.LightOnMaterial);
        return copy;
    }

    private Mesh GridOf(int width, int height)
    {
        if (_grids.TryGetValue((width, height), out var mesh)) return mesh;
        var lines = new LowPoly();
        for (var x = 0; x <= width; x++) lines.Box(x - width / 2f, 0, 0, 0.035f, 0.012f, height, "eef0e6");
        for (var y = 0; y <= height; y++) lines.Box(0, 0, y - height / 2f, width, 0.012f, 0.035f, "eef0e6");
        return _grids[(width, height)] = lines.Build();
    }
}
