using Godot;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>
/// Shape of each building. If there is a final model at res://models/&lt;id&gt;.glb it is used instead:
/// replacing the provisional art needs no code.
/// </summary>
public static class BuildingMeshes
{
    private const string White = "d9d6cb", Grey = "8d9491", Dark = "4b5455", Orange = "d9803b", Blue = "5b8fa8",
        Green = "6f9a4d", Yellow = "e0b43f", Rust = "9a5a3a", Glass = "a9cfc9", Earth = "77664e";

    private static readonly Dictionary<string, Mesh> Cache = [];

    public static Mesh For(BuildingDef def)
    {
        if (Cache.TryGetValue(def.Id, out var mesh)) return mesh;
        return Cache[def.Id] = LoadModel(def.Id) ?? Generate(def);
    }

    /// <summary>Corridor piece with an arm towards each linked neighbour: 1 = +X, 2 = −X, 4 = +Z, 8 = −Z.</summary>
    public static Mesh Corridor(int arms)
    {
        var key = "corridor_" + arms;
        if (Cache.TryGetValue(key, out var mesh)) return mesh;
        var shape = new LowPoly().Box(0, 0, 0, 1.15f, 0.95f, 1.15f, White).Box(0, 0.95f, 0, 0.7f, 0.08f, 0.7f, Orange);
        (int Bit, float X, float Z)[] sides = [(1, 1, 0), (2, -1, 0), (4, 0, 1), (8, 0, -1)];
        foreach (var (bit, x, z) in sides)
        {
            if ((arms & bit) == 0) continue;
            var alongX = x != 0;
            shape.Box(x * 0.79f, 0, z * 0.79f, alongX ? 0.43f : 0.9f, 0.8f, alongX ? 0.9f : 0.43f, Grey);
            shape.Box(x * 0.79f, 0.35f, z * 0.79f, alongX ? 0.3f : 0.94f, 0.22f, alongX ? 0.94f : 0.3f, Glass, light: true);
        }
        return Cache[key] = shape.Build();
    }

    private static Mesh? LoadModel(string id)
    {
        var path = $"res://models/{id}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = GD.Load<PackedScene>(path).Instantiate();
        var mesh = scene.FindChildren("*", nameof(MeshInstance3D)).OfType<MeshInstance3D>().FirstOrDefault()?.Mesh;
        scene.Free();
        return mesh;
    }

    /// <summary>Centred on its footprint. One cell is 2 × 2 metres.</summary>
    private static Mesh Generate(BuildingDef def)
    {
        var s = new LowPoly();
        switch (def.Id)
        {
            case "shelter":
                s.Box(0, 0, 0, 5.6f, 0.3f, 5.6f, Dark);
                s.Cylinder(0, 0.3f, 0, 2.5f, 1.3f, White, 10);
                s.Dome(0, 1.6f, 0, 2.5f, White, 10, 3);
                s.Cylinder(0, 1.1f, 0, 2.55f, 0.35f, Glass, 10, light: true);
                s.Box(0, 0.3f, 2.4f, 1.5f, 1.5f, 0.9f, Orange).Box(0, 0.35f, 2.86f, 0.8f, 1.1f, 0.05f, Glass, light: true);
                s.Cylinder(1.7f, 0.3f, -1.9f, 0.06f, 4.6f, Dark, 5).Box(1.7f, 4.4f, -1.9f, 0.9f, 0.06f, 0.06f, Dark);
                s.Box(-2.2f, 0.3f, -1.7f, 0.9f, 0.9f, 1.1f, Grey).Box(-2.2f, 0.3f, 1.8f, 0.8f, 0.7f, 0.8f, Rust);
                break;
            case "generator":
                s.Box(0, 0, 0, 1.7f, 0.15f, 1.7f, Dark).Box(0, 0.15f, 0, 1.4f, 0.85f, 1.0f, Yellow);
                s.Box(0, 0.35f, 0.52f, 0.8f, 0.35f, 0.05f, Glass, light: true);
                s.Cylinder(0.45f, 1.0f, -0.1f, 0.13f, 0.75f, Dark, 6);
                break;
            case "waste_store":
                s.Box(0, 0, 0, 3.7f, 0.2f, 3.7f, Dark);
                foreach (var (x, z) in Quarters(0.85f))
                    s.Cylinder(x, 0.2f, z, 0.72f, 1.25f, Yellow, 9).Cylinder(x, 0.65f, z, 0.74f, 0.25f, Dark, 9).Cylinder(x, 1.45f, z, 0.6f, 0.12f, Grey, 9);
                s.Box(0, 0.2f, 0, 0.2f, 1.9f, 0.2f, Dark).Box(0, 2.1f, 0, 0.35f, 0.2f, 0.35f, Orange, light: true);
                break;
            case "compactor":
                s.Box(0, 0, 0, 3.7f, 0.2f, 3.7f, Dark).Box(-0.5f, 0.2f, 0, 2.3f, 1.2f, 2.9f, Grey);
                s.Box(-0.5f, 1.4f, 0, 1.4f, 1.1f, 1.4f, Orange).Cylinder(-0.5f, 2.5f, 0, 0.3f, 0.5f, Dark, 6);
                s.Box(1.2f, 0.2f, 0.7f, 0.9f, 0.8f, 0.9f, Yellow).Box(1.2f, 0.2f, -0.7f, 0.9f, 0.5f, 0.9f, Yellow);
                s.Box(-0.5f, 0.7f, 1.47f, 1.6f, 0.35f, 0.05f, Glass, light: true);
                break;
            case "well":
                s.Box(0, 0, 0, 3.7f, 0.2f, 3.7f, Dark).Cylinder(0.7f, 0.2f, 0.6f, 0.95f, 1.8f, Blue, 10).Dome(0.7f, 2.0f, 0.6f, 0.95f, White, 10, 2);
                s.Cylinder(-0.9f, 0.2f, -0.7f, 0.8f, 2.9f, Grey, 4, 0.25f).Box(-0.9f, 3.0f, -0.7f, 0.7f, 0.25f, 0.7f, Orange);
                s.Box(-0.9f, 0.2f, 0.9f, 1.2f, 0.9f, 1.1f, White).Box(-0.9f, 0.55f, 1.47f, 0.7f, 0.3f, 0.05f, Glass, light: true);
                break;
            case "greenhouse":
                s.Box(0, 0, 0, 5.7f, 0.25f, 3.7f, White);
                s.Box(0, 0.25f, 0, 5.2f, 1.1f, 3.2f, Glass, light: true);
                s.Roof(0, 1.35f, 0, 5.3f, 0.9f, 3.3f, "b9d8b0");
                for (var i = -2; i <= 2; i++) s.Box(i * 1.28f, 0.25f, 0, 0.09f, 1.25f, 3.3f, White);
                for (var i = -1; i <= 1; i += 2) s.Box(0, 0.25f, i * 1.62f, 4.9f, 0.4f, 0.12f, Green);
                break;
            case "solar_panel":
                s.Box(0, 0, 0, 3.4f, 0.12f, 3.4f, Dark);
                for (var i = -1; i <= 1; i += 2)
                {
                    s.Cylinder(0, 0.1f, i * 0.85f, 0.09f, 0.9f, Grey, 5);
                    s.At(new Vector3(0, 0.95f, i * 0.85f), pitchDegrees: 28).Box(0, 0, 0, 3.4f, 0.08f, 1.55f, "2f4a6b");
                    for (var j = -1; j <= 1; j++) s.Box(j * 1.1f, 0.081f, 0, 0.05f, 0.02f, 1.5f, "8fb3cf");
                    s.Origin();
                }
                break;
            case "scrapyard":
                s.Box(0, 0, 0, 3.7f, 0.15f, 3.7f, Earth).Box(-0.9f, 0.15f, -0.9f, 1.5f, 1.3f, 1.5f, Rust).Box(-0.9f, 0.7f, -0.13f, 0.9f, 0.35f, 0.05f, Glass, light: true);
                s.At(new Vector3(0.9f, 0.1f, 0.7f), 25).Box(0, 0, 0, 1.1f, 0.6f, 0.9f, Grey).At(new Vector3(0.5f, 0.6f, 0.9f), 60, 12).Box(0, 0, 0, 0.9f, 0.4f, 0.5f, Rust);
                s.At(new Vector3(-0.7f, 0.1f, 1.1f), -15).Box(0, 0, 0, 0.8f, 0.45f, 0.7f, Dark).Origin();
                s.Cylinder(1.2f, 0.15f, -1.2f, 0.13f, 3.0f, Yellow, 5).At(new Vector3(0.4f, 3.05f, -0.6f), 35).Box(0, 0, 0, 2.6f, 0.16f, 0.16f, Yellow).Origin();
                s.Box(-0.55f, 1.9f, 0.1f, 0.05f, 1.15f, 0.05f, Dark).Cylinder(-0.55f, 1.75f, 0.1f, 0.28f, 0.18f, Dark, 6);
                break;
            case "workshop":
                s.Box(0, 0, 0, 3.7f, 0.2f, 3.7f, Dark).Box(0, 0.2f, 0, 3.3f, 1.5f, 3.0f, White);
                for (var i = -1; i <= 1; i++) s.At(new Vector3(i * 1.1f, 1.7f, 0), 90).Roof(0, 0, 0, 3.0f, 0.6f, 1.1f, Orange).Origin();
                s.Box(-0.7f, 0.2f, 1.52f, 1.2f, 1.1f, 0.06f, Dark).Box(0.85f, 0.75f, 1.52f, 1.0f, 0.4f, 0.06f, Glass, light: true);
                s.Cylinder(1.3f, 1.7f, -1.1f, 0.2f, 1.5f, Grey, 6);
                break;
            case "housing":
                s.Box(0, 0, 0, 3.7f, 0.2f, 3.7f, Dark).Box(0, 0.2f, 0, 3.3f, 1.4f, 2.9f, White).Box(0.35f, 1.6f, 0, 2.5f, 1.1f, 2.6f, White);
                s.Box(0.35f, 2.7f, 0, 2.7f, 0.14f, 2.8f, Green).Box(-1.25f, 1.6f, 0, 0.6f, 0.12f, 2.6f, Green);
                for (var i = -1; i <= 1; i++) s.Box(i * 0.95f, 0.75f, 1.46f, 0.5f, 0.45f, 0.05f, Glass, light: true).Box(0.35f + i * 0.75f, 1.9f, 1.31f, 0.4f, 0.42f, 0.05f, Glass, light: true);
                break;
            case "depot":
                s.Box(0, 0, 0, 3.7f, 0.2f, 3.7f, Dark);
                s.Box(-0.95f, 0.2f, 0, 1.5f, 1.3f, 3.2f, Blue).Box(0.85f, 0.2f, -0.6f, 1.5f, 1.3f, 1.9f, Orange).Box(0.0f, 1.5f, -0.6f, 1.6f, 1.2f, 1.8f, White);
                s.Box(0.9f, 0.2f, 1.1f, 0.9f, 0.7f, 0.8f, Earth).Box(-0.95f, 0.6f, 1.62f, 0.9f, 0.3f, 0.05f, Glass, light: true);
                break;
            case "pine":
                Pine(s, "4f7d45");
                break;
            case "berm":
                s.Cylinder(0, 0, 0, 1.25f, 0.85f, Earth, 7, 0.45f).Cylinder(0.45f, 0, 0.4f, 0.7f, 0.5f, "85745a", 6, 0.4f);
                break;
            default:
                s.Box(0, 0, 0, def.Width * Space.Cell - 0.3f, 1.5f, def.Height * Space.Cell - 0.3f, Grey);
                break;
        }
        return s.Build();
    }

    public static LowPoly Pine(LowPoly s, string color) => s
        .Cylinder(0, 0, 0, 0.13f, 0.7f, "6b4f38", 5)
        .Cylinder(0, 0.55f, 0, 0.85f, 1.1f, color, 7, 0.25f)
        .Cylinder(0, 1.25f, 0, 0.66f, 1.0f, color, 7, 0.2f)
        .Cylinder(0, 1.9f, 0, 0.45f, 0.95f, color, 7, 0);

    private static IEnumerable<(float X, float Z)> Quarters(float d) => [(-d, -d), (d, -d), (d, d), (-d, d)];
}
