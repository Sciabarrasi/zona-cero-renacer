using Godot;

namespace ZonaCero.Game.World;

/// <summary>
/// The transport helicopter, with its rotors turning, its rope ladder and its winch. What hangs from it
/// swings: whoever moves it by hand calls <see cref="Swing"/> with every step. Its origin is on the ground under the
/// skids and its nose looks to +Z. Provisional art: a model at res://models/helicopter.glb replaces the body.
/// </summary>
public sealed partial class Helicopter : Node3D
{
    private const string Olive = "5d6648", Dark = "3c4433", Black = "23282a", Metal = "8d9491", Pale = "d9d6cb", Orange = "d9803b";
    private const float RungGap = 0.45f, LoadHeight = 2.2f;
    private const int CablePieces = 9, Slings = 4;

    private readonly Node3D _rotor = new() { Position = new Vector3(0, 4.05f, 0) };
    private readonly Node3D _tailRotor = new() { Position = new Vector3(0.28f, 3.6f, -8.0f) };
    private MultiMesh _rungs = null!;
    private MultiMeshInstance3D _ladder = null!;
    private MultiMesh _lines = null!;
    private readonly Rope _ladderRope = new(16), _cableRope = new(CablePieces);
    private readonly HangingLoad _load = new(LoadHeight);
    private bool _loaded;
    private float _cableLength, _ladderLength;
    private CpuParticles3D _dust = null!;

    /// <summary>Side door, where the ladder hangs from.</summary>
    public static readonly Vector3 Door = new(-1.75f, 0.95f, 0.3f);
    /// <summary>Where the cable comes out.</summary>
    private static readonly Vector3 Belly = new(0, 0.6f, 0);
    /// <summary>What hangs from the cable, seen from the bottom of the load.</summary>
    public Transform3D Load => _load.Transform;

    public override void _Ready()
    {
        const string path = "res://models/helicopter.glb";
        if (ResourceLoader.Exists(path)) AddChild(GD.Load<PackedScene>(path).Instantiate());
        else AddMesh(this, Body());

        AddChild(_rotor);
        var blades = new LowPoly().Closed().Cylinder(0, -0.15f, 0, 0.3f, 0.35f, Dark, 8);
        for (var i = 0; i < 4; i++) blades.At(Vector3.Zero, 90 * i).Box(0, 0, 3.3f, 0.36f, 0.05f, 6.0f, Black).Box(0, 0.005f, 6.05f, 0.37f, 0.05f, 0.5f, Orange);
        AddMesh(_rotor, blades.Build());
        AddMesh(_rotor, new CylinderMesh { TopRadius = 6.2f, BottomRadius = 6.2f, Height = 0.02f, RadialSegments = 32, Rings = 1 }).MaterialOverride = Blur();
        AddChild(_tailRotor);
        AddMesh(_tailRotor, new LowPoly().Closed().Box(0, -1.0f, 0, 0.05f, 2.0f, 0.2f, Black).Box(0, -0.1f, 0, 0.05f, 0.2f, 2.0f, Black).Build());

        // Ropes are placed in the world: they do not inherit the rotation of the helicopter.
        _rungs = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = 40, VisibleInstanceCount = 0,
            Mesh = new LowPoly().Closed().Box(-0.28f, 0, 0, 0.05f, RungGap, 0.05f, Pale).Box(0.28f, 0, 0, 0.05f, RungGap, 0.05f, Pale).Box(0, 0.02f, 0, 0.6f, 0.07f, 0.09f, Orange).Build(),
        };
        _ladder = new MultiMeshInstance3D { Multimesh = _rungs, TopLevel = true };
        AddChild(_ladder);
        _lines = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = CablePieces + Slings + 1, VisibleInstanceCount = 0,
            Mesh = new LowPoly().Box(0, 0, 0, 1, 1, 1, Black).Build(),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _lines, TopLevel = true });

        _dust = new CpuParticles3D
        {
            TopLevel = true, Emitting = false, Amount = 70, Lifetime = 1.6, LocalCoords = false,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Ring, EmissionRingAxis = Vector3.Up, EmissionRingRadius = 4, EmissionRingInnerRadius = 1.5f, EmissionRingHeight = 0.3f,
            Direction = Vector3.Up, Spread = 85, Gravity = new Vector3(0, 0.6f, 0), InitialVelocityMin = 3, InitialVelocityMax = 7, DampingMin = 3, DampingMax = 5,
            ScaleAmountMin = 0.7f, ScaleAmountMax = 1.8f, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ColorRamp = new Gradient { Offsets = [0, 0.25f, 1], Colors = [new Color(0.72f, 0.66f, 0.53f, 0), new Color(0.72f, 0.66f, 0.53f, 0.3f), new Color(0.72f, 0.66f, 0.53f, 0)] },
            Mesh = new QuadMesh
            {
                Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true, AlbedoTexture = Puff(),
                },
            },
        };
        AddChild(_dust);
        Refresh();
    }

    public override void _Process(double delta)
    {
        _rotor.RotateY((float)delta * 23);
        _tailRotor.RotateX((float)delta * 31);
        Refresh();
    }

    /// <summary>Everything still, hanging straight down.</summary>
    public void Settle(Transform3D pose, float ladder, float cable, bool loaded)
    {
        (_ladderLength, _cableLength, _loaded) = (ladder, cable, loaded);
        _ladderRope.Reset(pose * Door, ladder);
        _cableRope.Reset(pose * Belly, cable);
        _load.Reset(pose * Belly, cable);
    }

    /// <summary>One step of <see cref="Rope.Step"/> of what hangs, with the helicopter in the given place.</summary>
    /// <param name="ladder">Metres of ladder hanging from the door.</param>
    /// <param name="cable">Metres of cable hanging from the belly.</param>
    /// <param name="push">Wind and air of the rotor, in m/s².</param>
    public void Swing(Transform3D pose, float ladder, float cable, bool loaded, Vector3 push)
    {
        Vector3 door = pose * Door, belly = pose * Belly;
        if (_ladderLength < 0.3f) _ladderRope.Reset(door, ladder);
        _ladderRope.Advance(door, ladder, push);
        if (loaded) _load.Advance(belly, cable, push * 0.45f);
        else
        {
            // The hook is let go wherever it was.
            if (_loaded) _cableRope.Reset(belly, _load.Hook);
            _cableRope.Advance(belly, cable, push);
        }
        (_ladderLength, _cableLength, _loaded) = (ladder, cable, loaded);
    }

    /// <summary>Place of the ladder at a height over the ground.</summary>
    public Vector3 LadderAt(float height) =>
        _ladderRope.At((_ladderRope[0].Y - height) / Math.Max(0.1f, _ladderRope[0].Y - _ladderRope[_ladderRope.Pieces].Y)).Point;

    /// <summary>Draws what hangs from the helicopter and the dust it raises. Also useful right after moving it by hand.</summary>
    public void Refresh()
    {
        var count = _ladderLength < 0.3f ? 0 : Math.Min(_rungs.InstanceCount, Mathf.CeilToInt(_ladderLength / RungGap));
        _rungs.VisibleInstanceCount = count;
        _ladder.GlobalTransform = Transform3D.Identity;
        var across = GlobalBasis.Z with { Y = 0 };
        for (var i = 0; i < count; i++)
        {
            var (point, way) = _ladderRope.At((i + 1f) / count);
            var front = across.Cross(way).Normalized();
            _rungs.SetInstanceTransform(i, new Transform3D(new Basis(way.Cross(front).Normalized(), -way, -front), point));
        }

        var lines = 0;
        if (_loaded)
        {
            var hook = _load.Hook;
            _lines.SetInstanceTransform(lines++, LowPoly.Along(GlobalTransform * Belly, hook, 0.07f));
            foreach (var x in new[] { -1.4f, 1.4f })
                foreach (var z in new[] { -1.2f, 1.2f })
                    _lines.SetInstanceTransform(lines++, LowPoly.Along(hook, _load.Transform * new Vector3(x, LoadHeight - 0.05f, z), 0.05f));
        }
        else if (_cableLength > 0.05f)
            for (var i = 0; i < CablePieces; i++) _lines.SetInstanceTransform(lines++, LowPoly.Along(_cableRope[i], _cableRope[i + 1], 0.07f));
        _lines.VisibleInstanceCount = lines;

        _dust.Emitting = IsVisibleInTree() && GlobalPosition.Y < 14;
        _dust.GlobalPosition = GlobalPosition with { Y = 0.3f };
    }

    private static LowPoly Shell(LowPoly s) => s
        // Cabin, nose, engines and tail.
        .Box(0, 0.7f, 0, 2.5f, 2.1f, 5.2f, Olive)
        .At(new Vector3(0, 1.72f, 2.6f), 0, 90).Cylinder(0, 0, 0, 1.66f, 1.5f, Olive, 4, 0.55f).Origin()
        .At(new Vector3(0, 2.02f, 2.62f), 0, 90).Cylinder(0, 0, 0, 1.3f, 1.35f, Black, 4, 0.62f).Origin()
        .Box(0, 2.8f, -0.4f, 1.7f, 0.75f, 3.4f, Dark).Box(0, 2.95f, 1.35f, 1.3f, 0.45f, 0.3f, Black)
        .At(new Vector3(-0.75f, 3.1f, -2.0f), 0, -75).Cylinder(0, 0, 0, 0.24f, 0.7f, Metal, 7).At(new Vector3(0.75f, 3.1f, -2.0f), 0, -75).Cylinder(0, 0, 0, 0.24f, 0.7f, Metal, 7).Origin()
        .Cylinder(0, 3.5f, 0, 0.17f, 0.5f, Metal, 7)
        .At(new Vector3(0, 2.1f, -2.6f), 0, -90).Cylinder(0, 0, 0, 1.05f, 5.4f, Olive, 4, 0.36f).Origin()
        .Box(0, 2.1f, -8.0f, 0.2f, 2.0f, 1.1f, Olive).Box(0, 3.75f, -8.0f, 0.22f, 0.36f, 1.12f, Orange).Box(0, 2.2f, -7.2f, 3.0f, 0.1f, 0.8f, Dark);

    private static Mesh Body()
    {
        var s = Shell(new LowPoly().Closed());
        foreach (var side in new[] { -1, 1 })
        {
            // Skids, open side door with its step, and windows.
            s.Box(side * 1.25f, 0, 0.2f, 0.16f, 0.14f, 4.6f, Dark).Box(side * 1.15f, 0.1f, 1.6f, 0.12f, 0.7f, 0.12f, Dark).Box(side * 1.15f, 0.1f, -1.2f, 0.12f, 0.7f, 0.12f, Dark);
            s.Box(side * 1.235f, 0.95f, 0.3f, 0.06f, 1.55f, 1.8f, "15191a").Box(side * 1.29f, 0.95f, -1.55f, 0.08f, 1.55f, 1.7f, Dark).Box(side * 1.35f, 0.85f, 0.3f, 0.35f, 0.08f, 1.7f, Metal);
            s.Box(side * 1.24f, 1.7f, 1.85f, 0.05f, 0.6f, 0.8f, Black).Box(side * 1.26f, 0.72f, 0, 0.03f, 0.2f, 5.22f, Pale);
        }
        s.Box(0, 0.55f, 0, 0.5f, 0.2f, 0.5f, Metal);
        return s.Build();
    }

    private static StandardMaterial3D Blur() => new()
    {
        AlbedoColor = new Color(0.12f, 0.14f, 0.14f, 0.13f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private static GradientTexture2D Puff() => new()
    {
        Width = 32, Height = 32, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0),
        Gradient = new Gradient { Offsets = [0, 1], Colors = [Colors.White, new Color(1, 1, 1, 0)] },
    };

    private static MeshInstance3D AddMesh(Node3D parent, Mesh mesh)
    {
        var node = new MeshInstance3D { Mesh = mesh };
        if (mesh is CylinderMesh) node.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        parent.AddChild(node);
        return node;
    }
}
