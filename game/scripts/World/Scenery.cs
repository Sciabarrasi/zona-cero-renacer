using Godot;
using ZonaCero.Sim;

namespace ZonaCero.Game.World;

/// <summary>Light, sky, fog, wind-borne dust, rain and the ruins on the horizon. The mood improves as the zone recovers.</summary>
public sealed partial class Scenery : Node3D
{
    private GameState _state = null!;
    private Godot.Environment _environment = null!;
    private ProceduralSkyMaterial _sky = null!;
    private DirectionalLight3D _sun = null!;
    private GpuParticles3D _dust = null!;
    private ParticleProcessMaterial _dustProcess = null!;
    private GpuParticles3D _rain = null!;
    private float _mood = -1, _wet;

    public Node3D? Focus { get; set; }

    public void Setup(GameState state)
    {
        _state = state;
        _sky = new ProceduralSkyMaterial { SunAngleMax = 20, SkyCurve = 0.12f, GroundCurve = 0.05f };
        _environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = _sky },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 0.9f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic,
            FogEnabled = true,
            FogMode = Godot.Environment.FogModeEnum.Depth,
            FogDepthBegin = 120,
            FogDepthEnd = 380,
            FogDensity = 0.85f,
            FogSkyAffect = 0.35f,
            SsaoEnabled = true,
            SsaoRadius = 1.2f,
            SsaoIntensity = 1.6f,
        };
        AddChild(new WorldEnvironment { Environment = _environment });
        _sun = new DirectionalLight3D
        {
            RotationDegrees = new Vector3(-48, -38, 0), ShadowEnabled = true, DirectionalShadowMaxDistance = 150,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits, ShadowBlur = 1.2f,
        };
        AddChild(_sun);
        AddHorizon();
        AddDust();
        AddRain();
        UpdateMood((float)_state.Grid.ReclaimedPercent / 100);
    }

    public override void _Process(double delta)
    {
        var target = (float)_state.Grid.ReclaimedPercent / 100;
        var wet = Mathf.MoveToward(_wet, _state.Rain.Active ? 1 : 0, (float)delta * 0.4f);
        if (Math.Abs(target - _mood) > 0.002f || wet != _wet)
        {
            _wet = wet;
            UpdateMood(Mathf.MoveToward(_mood, target, (float)delta * 0.05f));
        }
        _rain.Emitting = _state.Rain.Active;

        var wind = _state.Wind;
        _dustProcess.Direction = new Vector3((float)Math.Cos(wind.Angle), 0, (float)Math.Sin(wind.Angle));
        _dustProcess.InitialVelocityMin = 2 + 6 * (float)wind.Speed;
        _dustProcess.InitialVelocityMax = 4 + 10 * (float)wind.Speed;
        _dust.AmountRatio = Mathf.Clamp((0.25f + 0.75f * (float)wind.Speed) * (1 - 0.8f * _mood), 0.05f, 1);
        if (Focus is null) return;
        _dust.Position = Focus.Position + Vector3.Up * 3;
        _rain.Position = Focus.Position + Vector3.Up * 24;
    }

    private void UpdateMood(float mood)
    {
        _mood = mood;
        // Most of the change happens early, so that it is noticed.
        var t = Mathf.Sqrt(Mathf.Clamp(mood, 0, 1));
        _sky.SkyTopColor = new Color("7c868a").Lerp(new Color("4f8fc4"), t);
        _sky.SkyHorizonColor = new Color("b0aca0").Lerp(new Color("cfe2ea"), t);
        _sky.GroundHorizonColor = _sky.SkyHorizonColor;
        _sky.GroundBottomColor = new Color("6b675f");
        _environment.FogLightColor = new Color("a29d90").Lerp(new Color("c3d6dc"), t);
        _sun.LightColor = new Color("ffe9cf").Lerp(new Color("fff3da"), t);
        _sun.LightEnergy = Mathf.Lerp(1.0f, 1.45f, t) * (1 - 0.45f * _wet);
        // Sickly and dark while the rain falls.
        _environment.FogLightColor = _environment.FogLightColor.Lerp(new Color("6f7a63"), 0.7f * _wet);
        _environment.FogDepthBegin = Mathf.Lerp(120, 55, _wet);
    }

    /// <summary>An invented plant and town. They do not reproduce any real place.</summary>
    private void AddHorizon()
    {
        const string wall = "77756f", dark = "5a5955", rust = "7d5a47";
        // Towards the corner of the most intense hotspot.
        var plant = new LowPoly()
            .Box(0, 0, 0, 46, 13, 18, wall).Box(-8, 13, -1, 20, 9, 14, dark).Box(21, 0, 3, 14, 20, 16, wall)
            .Roof(-8, 22, -1, 20, 6, 14, rust).Box(-30, 0, 4, 16, 8, 12, dark);
        for (var i = 0; i < 6; i++) plant.Cylinder(6, 20 + i * 5, -5, 2.0f - i * 0.12f, 5, i % 2 == 0 ? "b9b3a8" : "9c5442", 10);
        plant.Cylinder(-58, 0, -14, 15, 14, wall, 14, 0.78f).Cylinder(-58, 14, -14, 11.7f, 16, wall, 14, 0.92f);
        Place(plant, new Vector3(294, 4, -62), -48);

        var town = new LowPoly();
        for (var i = 0; i < 9; i++)
        {
            float x = (i % 5) * 19 - 38 + 6 * Space.Hash(i, 71), z = i / 5 * 20, height = 9 + 13 * Space.Hash(i, 72);
            town.Box(x, 0, z, 12, height, 7, i % 2 == 0 ? wall : dark);
            for (var floor = 2f; floor < height - 1.5f; floor += 3)
                town.Box(x, floor, z + 3.55f, 10.5f, 1.1f, 0.1f, "43433f");
        }
        Place(town, new Vector3(70, 4, -80), 4);

        for (var i = 0; i < 5; i++)
        {
            var pylon = new LowPoly().Cylinder(0, 0, 0, 1.7f, 17, dark, 4, 0.18f).Box(0, 12, 0, 9, 0.35f, 0.35f, dark).Box(0, 15, 0, 6, 0.35f, 0.35f, dark);
            Place(pylon, new Vector3(-62 + i * 7, 3, -20 + i * 62), 62);
        }

        var trunks = new LowPoly();
        float size = _state.Grid.Width * Space.Cell, belt = 48;
        for (var i = 0; i < 640; i++)
        {
            // Along the four edges, just outside the map.
            float along = Space.Hash(i, 81) * (size + 2 * belt) - belt, away = 4 + (belt - 4) * Space.Hash(i, 82);
            var (x, z) = (i % 4) switch { 0 => (along, -away), 1 => (along, size + away), 2 => (-away, along), _ => (size + away, along) };
            trunks.Cylinder(x, 0, z,
                0.22f, 5.5f + 4 * Space.Hash(i, 83), i % 3 == 0 ? "6d5446" : "56504a", 4, 0.3f);
        }
        Place(trunks, Vector3.Zero, 0);

        void Place(LowPoly shape, Vector3 position, float yaw) => AddChild(new MeshInstance3D
        {
            Mesh = shape.Build(), Position = position, RotationDegrees = new Vector3(0, yaw, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    /// <summary>Follows the camera, like the dust.</summary>
    private void AddRain()
    {
        _rain = new GpuParticles3D
        {
            Amount = 4500, Lifetime = 1.1, Emitting = false, LocalCoords = false,
            VisibilityAabb = new Aabb(new Vector3(-60, -40, -60), new Vector3(120, 60, 120)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(48, 3, 48),
                Direction = Vector3.Down, Spread = 2, InitialVelocityMin = 24, InitialVelocityMax = 30, Gravity = Vector3.Zero,
                Color = new Color(0.78f, 0.86f, 0.62f, 0.42f),
            },
            DrawPass1 = new BoxMesh
            {
                Size = new Vector3(0.035f, 1.3f, 0.035f),
                Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    VertexColorUseAsAlbedo = true,
                },
            },
        };
        AddChild(_rain);
    }

    private void AddDust()
    {
        _dustProcess = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = new Vector3(45, 4, 45),
            Gravity = Vector3.Zero, Spread = 12, ScaleMin = 0.5f, ScaleMax = 1.6f,
            Color = new Color(0.78f, 0.72f, 0.6f, 0.5f),
        };
        _dust = new GpuParticles3D
        {
            Amount = 320, Lifetime = 5, Preprocess = 5, ProcessMaterial = _dustProcess, LocalCoords = false,
            VisibilityAabb = new Aabb(new Vector3(-90, -10, -90), new Vector3(180, 30, 180)),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            DrawPass1 = new QuadMesh
            {
                Size = new Vector2(0.09f, 0.09f),
                Material = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
                    BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, VertexColorUseAsAlbedo = true,
                },
            },
        };
        AddChild(_dust);
    }
}
