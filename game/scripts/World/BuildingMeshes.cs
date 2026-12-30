using Godot;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>
/// Body = floor, low walls and furniture. Roof = upper walls and roof, which can be hidden to look inside; null for
/// whatever has no inside.
/// </summary>
public sealed record BuildingShape(Mesh Body, Mesh? Roof);

public enum SpotKind { Bed, Seat, Work, Patient }

/// <summary>Place inside a building for one person, in metres from its centre. Yaw in radians.</summary>
public readonly record struct Spot(Vector3 Position, float Yaw, bool Lying = false);

/// <summary>
/// Shape of each building. If there is a final model at res://models/&lt;id&gt;.glb (and &lt;id&gt;_roof.glb) it is used instead:
/// replacing the provisional art needs no code.
/// </summary>
public static class BuildingMeshes
{
    private const string White = "d9d6cb", Grey = "8d9491", Dark = "4b5455", Orange = "d9803b", Blue = "5b8fa8",
        Green = "6f9a4d", Yellow = "e0b43f", Rust = "9a5a3a", Glass = "a9cfc9", Earth = "77664e", Floor = "a39d8f",
        Teal = "3f9c8c", Wood = "8a6a48", Rock = "6c675f", Black = "23282a";

    /// <summary>Height at which the walls are cut when the roofs are hidden.</summary>
    private const float Cut = 1.0f, Low = 0.2f, High = 2.9f, Thick = 0.22f;

    private static readonly Dictionary<string, BuildingShape> Cache = [];
    private static readonly Dictionary<string, Mesh> Ghosts = [];

    public static BuildingShape For(BuildingDef def)
    {
        if (Cache.TryGetValue(def.Id, out var shape)) return shape;
        if (LoadModel(def.Id) is { } model) return Cache[def.Id] = new BuildingShape(model, LoadModel(def.Id + "_roof"));
        LowPoly body = new(), roof = new();
        Generate(def, body, roof);
        var top = roof.Build();
        return Cache[def.Id] = new BuildingShape(body.Build(), top.GetSurfaceCount() > 0 ? top : null);
    }

    /// <summary>Everything in one piece, for the preview.</summary>
    public static Mesh Ghost(BuildingDef def)
    {
        if (Ghosts.TryGetValue(def.Id, out var mesh)) return mesh;
        if (LoadModel(def.Id) is { } model) return Ghosts[def.Id] = model;
        var all = new LowPoly();
        if (def.Corridor) Tunnel(0, all, all); else Generate(def, all, all);
        return Ghosts[def.Id] = all.Build();
    }

    /// <summary>Corridor piece with an arm towards each linked neighbour: 1 = +X, 2 = −X, 4 = +Z, 8 = −Z.</summary>
    public static BuildingShape Corridor(int arms)
    {
        var key = "corridor_" + arms;
        if (Cache.TryGetValue(key, out var shape)) return shape;
        LowPoly body = new(), roof = new();
        Tunnel(arms, body, roof);
        return Cache[key] = new BuildingShape(body.Build(), roof.Build());
    }

    /// <summary>Where people stand, sit or lie in a building.</summary>
    public static IReadOnlyList<Spot> Spots(string id, SpotKind kind) => SpotTable.TryGetValue((id, kind), out var spots) ? spots : [];

    private static readonly Dictionary<(string, SpotKind), Spot[]> SpotTable = new()
    {
        [("shelter", SpotKind.Bed)] = [.. ShelterBunks().Take(10).Select(b => Lying(b.X, b.Z, b.Yaw))],
        [("shelter", SpotKind.Patient)] = [.. ShelterBunks().Skip(10).Select(b => Lying(b.X, b.Z, b.Yaw))],
        [("shelter", SpotKind.Seat)] = [.. Enumerable.Range(0, 5).Select(i => Mathf.Tau * i / 5)
            .Select(a => new Spot(new Vector3(Mathf.Sin(a) * 1.45f, Low, Mathf.Cos(a) * 1.45f), a + Mathf.Pi))],
        [("housing", SpotKind.Bed)] = [.. HousingBeds().Select(b => Lying(b.X, b.Z, b.Yaw))],
        [("infirmary", SpotKind.Patient)] = [.. InfirmaryBeds().Select(x => Lying(x, -0.9f, 0))],
        [("canteen", SpotKind.Seat)] = [.. CanteenSeats().Select(s => new Spot(new Vector3(s.X, Low, s.Z), s.Yaw))],
        [("greenhouse", SpotKind.Work)] = [Standing(1.2f, 0.6f, 90)],
        [("workshop", SpotKind.Work)] = [Standing(-1.9f, 0.1f, 180), Standing(1.7f, 0.1f, 180)],
        [("factory", SpotKind.Work)] = [Standing(-1.8f, 1.1f, 180), Standing(1.6f, 1.1f, 180)],
        [("laboratory", SpotKind.Work)] = [Standing(0.6f, 0.5f, 180)],
        [("security_center", SpotKind.Work)] = [Standing(-1.3f, -0.9f, 180), Standing(1.3f, -0.9f, 180)],
        [("scrapyard", SpotKind.Work)] = [Standing(0.4f, 0.4f, 30)],
        [("mine", SpotKind.Work)] = [Standing(-1.3f, -0.7f, 200), Standing(1.3f, -0.7f, 160), Standing(-1.5f, 0.9f, 270), Standing(1.5f, 0.9f, 90)],
    };

    private static Spot Standing(float x, float z, float yawDegrees) => new(new Vector3(x, Low, z), Mathf.DegToRad(yawDegrees));

    /// <summary>The figure starts at its feet, which go at the end of the bed.</summary>
    private static Spot Lying(float x, float z, float yaw) =>
        new(new Vector3(x, 0.78f, z) + new Vector3(0, 0, 0.8f).Rotated(Vector3.Up, yaw), yaw, Lying: true);

    private static IEnumerable<(float X, float Z, float Yaw)> ShelterBunks() => Enumerable.Range(0, 12)
        .Select(i => Mathf.Tau * (i + 0.5f) / 12).Select(a => (Mathf.Sin(a) * 3.35f, Mathf.Cos(a) * 3.35f, a + Mathf.Pi));

    private static IEnumerable<(float X, float Z, float Yaw)> HousingBeds()
    {
        for (var i = -1; i <= 1; i++) { yield return (i * 2.4f, -2.4f, 0); yield return (i * 2.4f, 2.4f, Mathf.Pi); }
    }

    private static IEnumerable<float> InfirmaryBeds() => [-2.7f, -0.9f, 0.9f, 2.7f];

    private static IEnumerable<(float X, float Z, float Yaw)> CanteenSeats()
    {
        for (var table = -1; table <= 1; table++)
            foreach (var z in new[] { 0.1f, 1.9f })
            {
                yield return (table * 2.4f - 0.78f, z, Mathf.Pi / 2);
                yield return (table * 2.4f + 0.78f, z, -Mathf.Pi / 2);
            }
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

    private static void Tunnel(int arms, LowPoly body, LowPoly roof)
    {
        body.Box(0, 0, 0, 1.7f, 0.16f, 1.7f, Dark);
        (int Bit, float X, float Z)[] sides = [(1, 1, 0), (2, -1, 0), (4, 0, 1), (8, 0, -1)];
        foreach (var (bit, x, z) in sides)
        {
            var alongX = x != 0;
            if ((arms & bit) == 0)
            {
                // Closed side: a wall with a window band on top.
                body.Box(x * 0.78f, 0.16f, z * 0.78f, alongX ? 0.12f : 1.68f, 0.75f, alongX ? 1.68f : 0.12f, White);
                roof.Glass().Box(x * 0.78f, 0.91f, z * 0.78f, alongX ? 0.06f : 1.6f, 1.05f, alongX ? 1.6f : 0.06f, Glass).Glass(false);
                continue;
            }
            body.Box(x * 0.92f, 0, z * 0.92f, alongX ? 0.16f : 1.7f, 0.17f, alongX ? 1.7f : 0.16f, Orange);
        }
        foreach (var x in new[] { -0.78f, 0.78f })
            foreach (var z in new[] { -0.78f, 0.78f })
                roof.Box(x, 0.16f, z, 0.16f, 1.85f, 0.16f, Grey);
        roof.Box(0, 1.98f, 0, 1.72f, 0.14f, 1.72f, White).Box(0, 2.12f, 0, 0.6f, 0.07f, 0.6f, Orange);
    }

    /// <summary>Floor, cut walls and, in the roof, the rest of the walls with a lit window band and the ceiling.</summary>
    private static void Room(LowPoly body, LowPoly roof, float width, float depth, string wall, string top)
    {
        body.Box(0, 0, 0, width, Low, depth, Dark).Box(0, Low, 0, width - 0.5f, 0.02f, depth - 0.5f, Floor);
        body.Walls(width - 0.2f, depth - 0.2f, Low, Cut - Low, Thick, wall);
        roof.Walls(width - 0.2f, depth - 0.2f, Cut, High - Cut, Thick, wall);
        roof.Walls(width - 0.14f, depth - 0.14f, 1.45f, 0.65f, Thick, Glass, light: true);
        roof.Box(0, High, 0, width, 0.22f, depth, top);
        foreach (var x in new[] { -1, 1 })
            foreach (var z in new[] { -1, 1 })
                roof.Box(x * (width / 2 - 0.2f), Cut, z * (depth / 2 - 0.2f), 0.45f, High - Cut, 0.45f, Grey);
        // The doorway.
        roof.Box(0, Low, depth / 2 - 0.05f, 1.5f, 2.1f, 0.35f, Orange).Box(0, 0.3f, depth / 2 + 0.13f, 0.95f, 1.8f, 0.05f, Dark);
    }

    private static void Bed(LowPoly s, float x, float z, float yaw, string blanket)
    {
        s.At(new Vector3(x, 0, z), Mathf.RadToDeg(yaw)).Box(0, Low, 0, 1.0f, 0.4f, 2.0f, Wood).Box(0, 0.6f, 0.2f, 0.92f, 0.14f, 1.55f, blanket)
            .Box(0, 0.6f, -0.75f, 0.8f, 0.2f, 0.4f, White).Origin();
    }

    /// <summary>Centred on its footprint. One cell is 2 × 2 metres.</summary>
    private static void Generate(BuildingDef def, LowPoly s, LowPoly roof)
    {
        float w = def.Width * Space.Cell - 0.3f, d = def.Height * Space.Cell - 0.3f;
        switch (def.Id)
        {
            case "shelter":
                s.Cylinder(0, 0, 0, 4.85f, Low, Dark, 16).Cylinder(0, Low, 0, 4.4f, 0.02f, Floor, 16).Ring(4.55f, Low, Cut - Low, 0.28f, 16, White);
                foreach (var (i, b) in ShelterBunks().Index()) Bed(s, b.X, b.Z, b.Yaw, i < 10 ? Blue : Teal);
                s.Cylinder(0, Low, 0, 0.85f, 0.75f, Orange, 8);
                for (var i = 0; i < 5; i++) s.Cylinder(Mathf.Sin(Mathf.Tau * i / 5) * 1.45f, Low, Mathf.Cos(Mathf.Tau * i / 5) * 1.45f, 0.24f, 0.35f, Wood, 6);
                s.Box(-4.1f, 0, -4.1f, 1.2f, 1.1f, 1.2f, Grey).Box(4.0f, 0, -4.2f, 1.0f, 0.8f, 0.9f, Rust).Box(-4.1f, 0, 4.2f, 0.9f, 0.7f, 0.9f, Blue);
                roof.Ring(4.55f, Cut, 1.4f, 0.28f, 16, White).Ring(4.6f, 1.3f, 0.6f, 0.3f, 16, Glass, light: true);
                roof.Dome(0, 2.4f, 0, 4.85f, White, 16, 4, squash: 0.5f).Cylinder(0, 4.7f, 0, 0.9f, 0.35f, Orange, 8);
                roof.Box(0, 0.1f, 4.6f, 2.0f, 2.4f, 1.0f, Orange).Box(0, 0.3f, 5.12f, 1.2f, 1.9f, 0.06f, Dark);
                roof.Cylinder(3.6f, 2.4f, -2.4f, 0.08f, 5.2f, Dark, 5).Box(3.6f, 7.0f, -2.4f, 1.4f, 0.08f, 0.08f, Dark).Box(3.6f, 6.4f, -2.4f, 0.9f, 0.08f, 0.08f, Dark);
                break;
            case "generator":
                s.Box(0, 0, 0, w, 0.2f, d, Dark).Box(0, 0.2f, 0, 2.7f, 1.5f, 1.9f, Yellow).Box(0, 1.7f, 0, 2.2f, 0.2f, 1.4f, Dark);
                s.Box(0, 0.6f, 0.97f, 1.6f, 0.55f, 0.06f, Glass, light: true).Cylinder(0.9f, 1.9f, -0.3f, 0.2f, 1.2f, Dark, 7).Cylinder(-0.9f, 1.8f, 0.1f, 0.35f, 0.4f, Grey, 8);
                s.Box(-1.2f, 0.2f, 1.4f, 0.7f, 0.8f, 0.5f, Rust);
                break;
            case "mine":
                s.Box(0, 0, 0, w, 0.12f, d, Earth).Cylinder(0, 0.12f, 0, 2.75f, 0.08f, "57524b", 9);
                s.Ring(2.6f, 0, 1.1f, 0.7f, 9, Rock);
                foreach (var (x, z) in new[] { (-1.7f, -1.5f), (1.8f, -1.4f), (-2.1f, 0.9f), (2.1f, 1.0f), (0f, -2.1f) })
                    s.Cylinder(x, 0.2f, z, 0.42f, 0.9f, "c9a06a", 5, 0.3f).Cylinder(x + 0.35f, 0.2f, z + 0.15f, 0.25f, 0.5f, "e0bd84", 5, 0.2f);
                s.Box(-0.4f, 0.16f, 1.5f, 0.09f, 0.1f, 3.6f, Grey).Box(0.4f, 0.16f, 1.5f, 0.09f, 0.1f, 3.6f, Grey);
                for (var i = 0; i < 6; i++) s.Box(0, 0.13f, 0.1f + i * 0.58f, 1.2f, 0.06f, 0.2f, Wood);
                s.Box(0, 0.3f, 1.0f, 0.95f, 0.55f, 1.2f, Rust).Cylinder(0, 0.8f, 1.0f, 0.42f, 0.25f, "c9a06a", 6, 0.6f);
                roof.Cylinder(0, 0, -0.5f, 3.3f, 3.4f, Rock, 8, 0.55f).Cylinder(0.6f, 2.4f, -1.2f, 2.0f, 2.2f, "7a746a", 7, 0.4f).Cylinder(-1.7f, 0, 0.9f, 1.4f, 2.0f, "7a746a", 6, 0.5f);
                roof.Box(0, 0.1f, 2.05f, 2.1f, 2.4f, 1.4f, "23211f");
                roof.Box(-1.15f, 0, 2.75f, 0.32f, 2.6f, 0.32f, Wood).Box(1.15f, 0, 2.75f, 0.32f, 2.6f, 0.32f, Wood).Box(0, 2.5f, 2.75f, 3.0f, 0.36f, 0.4f, Wood);
                roof.Box(0, 2.15f, 2.9f, 0.35f, 0.3f, 0.25f, Glass, light: true);
                break;
            case "waste_store":
                s.Box(0, 0, 0, w, 0.25f, d, Dark).Walls(w, d, 0.25f, 0.55f, 0.25f, Grey);
                for (var i = -1; i <= 1; i++)
                    for (var j = -1; j <= 1; j++)
                        s.Cylinder(i * 1.6f, 0.25f, j * 1.6f, 0.68f, 1.7f, Yellow, 9).Cylinder(i * 1.6f, 0.9f, j * 1.6f, 0.71f, 0.35f, Dark, 9).Cylinder(i * 1.6f, 1.95f, j * 1.6f, 0.56f, 0.12f, Grey, 9);
                s.Cylinder(0.8f, 0.25f, 0.8f, 0.08f, 3.2f, Dark, 5).Box(0.8f, 3.4f, 0.8f, 0.5f, 0.35f, 0.5f, Orange, light: true);
                break;
            case "compactor":
                s.Box(0, 0, 0, w, 0.25f, d, Dark).Box(-0.7f, 0.25f, 0, 3.7f, 1.9f, 4.6f, Grey).Box(-0.7f, 2.15f, 0, 2.3f, 1.7f, 2.3f, Orange).Cylinder(-0.7f, 3.85f, 0, 0.45f, 0.8f, Dark, 7);
                s.Box(-0.7f, 0.9f, 2.33f, 2.4f, 0.6f, 0.06f, Glass, light: true).Box(1.95f, 0.25f, 1.4f, 1.3f, 1.2f, 1.3f, Yellow).Box(1.95f, 0.25f, -0.2f, 1.3f, 0.7f, 1.3f, Yellow).Box(1.95f, 0.25f, -1.8f, 1.3f, 1.2f, 1.3f, Yellow);
                break;
            case "well":
                s.Box(0, 0, 0, w, 0.25f, d, Dark);
                // The derrick, with its pump and pipes.
                foreach (var (x, z) in Quarters(1.0f)) s.At(new Vector3(x - 0.8f, 0.25f, z - 0.6f), 0, z > 0 ? -9 : 9, x > 0 ? 9 : -9).Box(0, 0, 0, 0.18f, 4.8f, 0.18f, Grey).Origin();
                s.Box(-0.8f, 2.2f, -0.6f, 1.6f, 0.12f, 1.6f, Grey).Box(-0.8f, 4.8f, -0.6f, 1.0f, 0.4f, 1.0f, Orange).Cylinder(-0.8f, 0.25f, -0.6f, 0.22f, 4.6f, Blue, 7).Cylinder(-0.8f, 0.25f, -0.6f, 0.8f, 0.5f, Dark, 8);
                s.Box(1.6f, 0.25f, 1.2f, 1.9f, 1.6f, 2.2f, White).Box(1.6f, 1.85f, 1.2f, 2.1f, 0.15f, 2.4f, Blue).Box(1.6f, 0.8f, 2.33f, 1.1f, 0.6f, 0.06f, Glass, light: true);
                s.Box(0.5f, 0.45f, 0.1f, 2.4f, 0.22f, 0.22f, Blue);
                break;
            case "water_tank":
                s.Box(0, 0, 0, w, 0.25f, d, Dark).Cylinder(0, 0.25f, 0, 1.65f, 3.0f, Blue, 14).Cylinder(0, 1.2f, 0, 1.7f, 0.22f, White, 14).Cylinder(0, 2.4f, 0, 1.7f, 0.22f, White, 14);
                s.Dome(0, 3.25f, 0, 1.65f, White, 14, 3, squash: 0.45f).Box(1.45f, 0.25f, 1.0f, 0.5f, 0.9f, 0.5f, Grey).Box(0, 0.6f, 1.66f, 0.5f, 2.2f, 0.1f, Glass, light: true);
                break;
            case "greenhouse":
                s.Cylinder(0, 0, 0, 4.85f, Low, White, 18).Cylinder(0, Low, 0, 4.4f, 0.02f, Floor, 18).Ring(4.6f, Low, 0.6f, 0.25f, 18, White);
                foreach (var x in new[] { -2.5f, 0f, 2.5f })
                {
                    var length = x == 0 ? 7.2f : 5.4f;
                    s.Box(x, Low, 0, 1.35f, 0.4f, length, Wood).Box(x, 0.55f, 0, 1.15f, 0.08f, length - 0.2f, "5a4632");
                    for (var i = 0; i < (x == 0 ? 8 : 6); i++)
                    {
                        var z = (i + 0.5f) * 0.88f - (x == 0 ? 3.5f : 2.64f);
                        s.Cylinder(x - 0.3f, 0.6f, z, 0.26f, 0.7f, i % 2 == 0 ? Green : "8ab857", 5, 0.2f).Cylinder(x + 0.3f, 0.6f, z + 0.2f, 0.24f, 0.55f, "7da648", 5, 0.3f);
                        if (i % 3 == 0) s.Box(x + 0.3f, 1.05f, z + 0.2f, 0.16f, 0.16f, 0.16f, "d9553b");
                    }
                }
                roof.Glass().Dome(0, 0.8f, 0, 4.6f, Glass, 18, 5, squash: 0.85f).Glass(false).Cylinder(0, 4.6f, 0, 0.75f, 0.3f, White, 9);
                // Ribs, from the wall to the top.
                for (var i = 0; i < 6; i++)
                    for (var step = 0; step < 5; step++)
                    {
                        float a = Mathf.Pi / 2 * step / 5, b = Mathf.Pi / 2 * (step + 1) / 5;
                        Vector2 from = new(Mathf.Cos(a) * 4.62f, Mathf.Sin(a) * 3.93f), to = new(Mathf.Cos(b) * 4.62f, Mathf.Sin(b) * 3.93f);
                        var lean = Mathf.RadToDeg(Mathf.Atan2(to.X - from.X, to.Y - from.Y));
                        var yaw = 60 * i + 10;
                        var foot = new Vector3(0, 0.8f + from.Y, from.X).Rotated(Vector3.Up, Mathf.DegToRad(yaw));
                        roof.At(foot, yaw, lean).Box(0, 0, 0, 0.12f, from.DistanceTo(to) + 0.03f, 0.12f, White).Origin();
                    }
                roof.Box(0, 0.1f, 4.6f, 1.7f, 2.2f, 0.9f, White).Box(0, 0.3f, 5.07f, 1.0f, 1.7f, 0.06f, Glass, light: true);
                break;
            case "solar_panel":
                s.Box(0, 0, 0, w, 0.15f, d, Dark);
                for (var i = -1; i <= 1; i++)
                {
                    s.Cylinder(-1.6f, 0.15f, i * 1.75f, 0.1f, 1.2f, Grey, 5).Cylinder(1.6f, 0.15f, i * 1.75f, 0.1f, 1.2f, Grey, 5);
                    s.At(new Vector3(0, 1.3f, i * 1.75f), 0, 30).Box(0, 0, 0, 5.3f, 0.1f, 1.7f, "2f4a6b");
                    for (var j = -2; j <= 2; j++) s.Box(j * 1.05f, 0.101f, 0, 0.06f, 0.02f, 1.65f, "8fb3cf");
                    s.Origin();
                }
                s.Box(2.4f, 0.15f, 2.4f, 0.6f, 0.9f, 0.5f, White).Box(2.4f, 0.6f, 2.66f, 0.3f, 0.2f, 0.04f, Glass, light: true);
                break;
            case "scrapyard":
                s.Box(0, 0, 0, w, 0.2f, d, Earth).Box(-2.1f, 0.2f, -2.1f, 2.9f, 2.4f, 2.9f, Rust).Box(-2.1f, 2.6f, -2.1f, 3.2f, 0.2f, 3.2f, Dark).Box(-2.1f, 1.2f, -0.62f, 1.6f, 0.6f, 0.06f, Glass, light: true);
                s.At(new Vector3(2.0f, 0.2f, 1.6f), 25).Box(0, 0, 0, 2.0f, 1.0f, 1.5f, Grey).At(new Vector3(1.5f, 1.1f, 1.9f), 60, 12).Box(0, 0, 0, 1.6f, 0.6f, 0.9f, Rust);
                s.At(new Vector3(-1.6f, 0.2f, 2.2f), -15).Box(0, 0, 0, 1.5f, 0.8f, 1.2f, Dark).At(new Vector3(-2.8f, 0.2f, 1.2f), 40, 0, 10).Box(0, 0, 0, 1.0f, 0.6f, 0.9f, Blue).Origin();
                s.Cylinder(2.6f, 0.2f, -2.6f, 0.2f, 5.2f, Yellow, 6).At(new Vector3(1.1f, 5.3f, -1.4f), 38).Box(0, 0, 0, 4.6f, 0.24f, 0.24f, Yellow).Origin();
                s.Box(-0.5f, 3.4f, -0.1f, 0.07f, 1.9f, 0.07f, Dark).Cylinder(-0.5f, 3.1f, -0.1f, 0.45f, 0.3f, Dark, 8);
                break;
            case "workshop":
                Room(s, roof, w, d, White, Dark);
                s.Box(-1.9f, Low, -1.1f, 2.4f, 0.85f, 1.0f, Wood).Box(-2.3f, 1.05f, -1.1f, 0.6f, 0.45f, 0.6f, Blue).Box(1.7f, Low, -1.1f, 2.4f, 0.85f, 1.0f, Grey).Box(1.9f, 1.05f, -1.1f, 0.8f, 0.3f, 0.6f, "cfd8e6");
                s.Cylinder(2.6f, Low, -2.8f, 0.75f, 1.9f, Rust, 9).Box(2.6f, 0.5f, -2.08f, 0.6f, 0.5f, 0.08f, Orange, light: true);
                s.Box(-2.9f, Low, 2.4f, 1.0f, 0.9f, 1.0f, "c9a06a").Box(-1.7f, Low, 2.7f, 0.9f, 0.6f, 0.9f, "efd9b4").Box(2.9f, Low, 2.4f, 1.0f, 1.2f, 1.6f, Dark);
                for (var i = -1; i <= 1; i++) roof.At(new Vector3(i * 2.4f, High + 0.2f, 0), 90).Roof(0, 0, 0, 7.0f, 1.1f, 2.4f, Orange).Origin();
                roof.Cylinder(2.7f, High, -2.8f, 0.35f, 3.0f, Grey, 8);
                break;
            case "factory":
                Room(s, roof, w, d, Grey, Dark);
                s.Box(0, Low, 0, 7.6f, 0.75f, 1.1f, Dark).Box(0, 0.95f, 0, 7.6f, 0.05f, 0.9f, Blue);
                for (var i = -3; i <= 3; i++) s.Box(i * 1.05f, 1.0f, 0, 0.42f, 0.32f, 0.42f, i % 2 == 0 ? "9fc4c9" : Orange);
                s.Box(-3.6f, Low, -2.3f, 1.6f, 1.7f, 1.5f, Yellow).Box(-1.2f, Low, -2.5f, 1.8f, 1.2f, 1.1f, White).Box(1.4f, Low, -2.4f, 1.7f, 1.6f, 1.3f, Rust).Box(3.7f, Low, -2.4f, 1.2f, 1.0f, 1.2f, Blue);
                s.Box(3.7f, Low, 2.5f, 1.3f, 0.8f, 1.1f, Wood).Box(-3.6f, Low, 2.5f, 1.3f, 1.1f, 1.1f, Wood);
                for (var i = -1; i <= 1; i++) roof.Box(i * 3.0f, High + 0.2f, 0.6f, 1.9f, 0.5f, 4.2f, Glass, light: true).Box(i * 3.0f, High + 0.7f, 0.6f, 2.1f, 0.12f, 4.4f, Orange);
                roof.Cylinder(-3.4f, High, -2.6f, 0.55f, 3.6f, White, 10, 0.8f).Cylinder(-3.4f, High + 2.6f, -2.6f, 0.52f, 0.5f, Orange, 10).Cylinder(-1.7f, High, -2.6f, 0.45f, 2.6f, White, 10, 0.8f);
                break;
            case "canteen":
                Room(s, roof, w, d, "e2d3b4", Rust);
                for (var table = -1; table <= 1; table++) s.Box(table * 2.4f, Low, 1.0f, 0.75f, 0.72f, 3.3f, Wood).Box(table * 2.4f, 0.92f, 1.0f, 0.9f, 0.08f, 3.4f, White);
                foreach (var seat in CanteenSeats()) s.Cylinder(seat.X, Low, seat.Z, 0.24f, 0.35f, Orange, 6);
                s.Box(0, Low, -2.9f, 6.2f, 0.95f, 0.9f, Grey).Box(-1.8f, 1.15f, -2.9f, 0.8f, 0.4f, 0.6f, Dark).Cylinder(0.2f, 1.15f, -2.9f, 0.3f, 0.4f, White, 8).Cylinder(1.4f, 1.15f, -2.9f, 0.26f, 0.3f, Orange, 8);
                roof.Roof(0, High + 0.2f, 0, w - 0.4f, 1.7f, d - 0.4f, Orange).Cylinder(2.4f, High, -2.2f, 0.32f, 2.3f, Grey, 7);
                break;
            case "housing":
                Room(s, roof, w, d, White, Green);
                foreach (var (i, b) in HousingBeds().Index()) Bed(s, b.X, b.Z, b.Yaw, i % 2 == 0 ? Blue : Orange);
                foreach (var x in new[] { -1.2f, 1.2f }) s.Box(x, Low, -3.0f, 0.5f, 0.6f, 0.5f, Wood).Box(x, Low, 3.0f, 0.5f, 0.6f, 0.5f, Wood);
                s.Box(0, Low, 0, 2.6f, 0.03f, 1.3f, Rust);
                roof.Box(0, High + 0.2f, -0.6f, 4.8f, 1.9f, 4.4f, White).Box(0, High + 2.1f, -0.6f, 5.1f, 0.2f, 4.7f, Green).Walls(4.86f, 4.46f, High + 0.9f, 0.6f, 0.2f, Glass, light: true);
                foreach (var x in new[] { -3f, 3f }) roof.Box(x, High + 0.2f, 2.6f, 1.0f, 0.4f, 1.6f, Wood).Cylinder(x, High + 0.6f, 2.6f, 0.45f, 0.7f, "7da648", 6, 0.4f);
                break;
            case "infirmary":
                Room(s, roof, w, d, White, White);
                foreach (var x in InfirmaryBeds()) Bed(s, x, -0.9f, 0, Teal);
                s.Box(-2.6f, Low, 2.0f, 1.8f, 1.0f, 0.7f, Glass).Box(0.2f, Low, 2.0f, 1.4f, 0.85f, 0.7f, Wood).Box(2.8f, Low, 2.0f, 1.0f, 1.4f, 0.7f, Teal);
                roof.Box(0, High + 0.22f, 0, 2.6f, 0.12f, 0.85f, Teal).Box(0, High + 0.22f, 0, 0.85f, 0.13f, 2.6f, Teal);
                roof.Box(0, 2.35f, d / 2 + 0.05f, 0.7f, 0.22f, 0.1f, Teal).Box(0, 2.11f, d / 2 + 0.05f, 0.22f, 0.7f, 0.11f, Teal);
                break;
            case "supply_crate":
                s.Box(0, 0, 0, 3.0f, 0.18f, 2.6f, Wood).Box(0, 0.18f, 0, 2.8f, 0.06f, 2.4f, Dark).Walls(2.9f, 2.5f, 0.18f, 1.75f, 0.16f, "66704e");
                foreach (var x in new[] { -1.0f, 1.0f }) s.Box(x, 0.18f, 1.27f, 0.22f, 1.75f, 0.06f, Dark).Box(x, 0.18f, -1.27f, 0.22f, 1.75f, 0.06f, Dark);
                s.Box(0, 0.65f, 1.27f, 1.1f, 0.75f, 0.05f, White).Box(0, 0.92f, 1.3f, 0.75f, 0.2f, 0.04f, Orange).Box(-1.47f, 0.9f, 0, 0.08f, 0.2f, 0.9f, Orange).Box(1.47f, 0.9f, 0, 0.08f, 0.2f, 0.9f, Orange);
                roof.Box(0, 1.93f, 0, 3.06f, 0.24f, 2.66f, "59633f").Box(-1.0f, 2.17f, 0, 0.24f, 0.05f, 2.7f, Dark).Box(1.0f, 2.17f, 0, 0.24f, 0.05f, 2.7f, Dark).Box(0, 2.17f, 0, 0.5f, 0.16f, 0.5f, Grey);
                break;
            case "airlock":
                Room(s, roof, w, d, White, Orange);
                // Lockers, two benches and hanging suits.
                s.Box(-2.0f, Low, -1.9f, 1.1f, 1.9f, 0.7f, Teal).Box(-0.7f, Low, -1.9f, 1.1f, 1.9f, 0.7f, Teal).Box(0.6f, Low, -1.9f, 1.1f, 1.9f, 0.7f, Teal);
                s.Box(-2.1f, Low, 0.4f, 0.5f, 0.45f, 2.0f, Wood).Box(2.1f, Low, 0.9f, 0.5f, 0.45f, 1.6f, Wood);
                foreach (var z in new[] { -1.9f, -1.3f, -0.7f }) s.Cylinder(2.1f, Low, z, 0.24f, 1.4f, Glass, 7).Cylinder(2.1f, 1.6f, z, 0.1f, 0.2f, Orange, 6);
                roof.Box(0, 0.1f, d / 2 + 0.25f, 2.3f, 2.5f, 0.8f, Yellow).Box(0, 0.3f, d / 2 + 0.68f, 1.4f, 1.9f, 0.05f, Dark).Box(0, 2.35f, d / 2 + 0.68f, 0.5f, 0.18f, 0.06f, Glass, light: true);
                roof.Cylinder(-1.5f, High + 0.2f, -1.2f, 0.5f, 0.7f, Grey, 8).Cylinder(1.5f, High + 0.2f, -1.2f, 0.5f, 0.7f, Grey, 8);
                break;
            case "oxygen_pump":
                s.Box(0, 0, 0, w, 0.25f, d, Dark);
                foreach (var x in new[] { -1.65f, 0f }) s.Cylinder(x, 0.25f, -1.1f, 0.72f, 3.0f, White, 12).Dome(x, 3.25f, -1.1f, 0.72f, Teal, 12, 3).Cylinder(x, 1.4f, -1.1f, 0.75f, 0.25f, Teal, 12);
                s.Box(1.75f, 0.25f, -0.9f, 1.4f, 2.0f, 2.2f, Grey).Box(1.75f, 1.2f, 0.23f, 0.9f, 0.6f, 0.06f, Glass, light: true).Cylinder(1.75f, 2.25f, -0.9f, 0.5f, 0.5f, Dark, 9);
                // Fan that draws the air in, and the pipes to the base.
                s.At(new Vector3(-0.8f, 1.35f, 1.0f), 0, 90).Cylinder(0, 0, 0, 1.05f, 0.7f, Dark, 12).Cylinder(0, 0.7f, 0, 0.9f, 0.05f, Grey, 12).Cylinder(0, 0.72f, 0, 0.25f, 0.12f, Orange, 8).Origin();
                s.Box(-0.8f, 0.25f, 1.3f, 2.3f, 0.2f, 1.0f, Yellow).Box(0.2f, 0.5f, 0.1f, 3.0f, 0.22f, 0.22f, Teal).Box(1.75f, 0.4f, 1.6f, 0.22f, 0.22f, 2.0f, Teal);
                break;
            case "security_center":
                Room(s, roof, w, d, "aab2a8", Dark);
                s.Box(0, Low, -2.0f, 5.2f, 0.8f, 0.9f, Dark);
                for (var i = -2; i <= 2; i++) s.Box(i * 1.0f, 1.05f, -2.2f, 0.85f, 0.6f, 0.1f, Black).Box(i * 1.0f, 1.12f, -2.14f, 0.72f, 0.45f, 0.03f, Glass, light: true);
                // Rack with the weapons, lockers and a table with the map.
                s.Box(-3.1f, Low, 1.2f, 0.4f, 1.6f, 2.6f, Wood);
                for (var i = 0; i < 5; i++) s.Box(-2.86f, 0.5f, 0.3f + i * 0.45f, 0.1f, 1.15f, 0.12f, Black);
                s.Box(3.0f, Low, 1.4f, 0.7f, 1.8f, 2.4f, Blue).Box(0.3f, Low, 1.4f, 1.8f, 0.75f, 1.2f, Wood).Box(0.3f, 0.96f, 1.4f, 1.5f, 0.03f, 0.9f, "cfd8e6");
                // Watchtower.
                roof.Box(-1.6f, High + 0.2f, -1.4f, 2.4f, 2.2f, 2.4f, "aab2a8").Box(-1.6f, High + 2.4f, -1.4f, 3.0f, 0.2f, 3.0f, Orange);
                roof.Box(-1.6f, High + 1.1f, -0.16f, 1.7f, 0.7f, 0.06f, Glass, light: true).Box(-0.36f, High + 1.1f, -1.4f, 0.06f, 0.7f, 1.7f, Glass, light: true);
                roof.Cylinder(2.2f, High + 0.2f, 1.6f, 0.07f, 3.4f, Dark, 5).Box(2.2f, High + 3.5f, 1.6f, 0.6f, 0.35f, 0.35f, Glass, light: true);
                break;
            case "laboratory":
                Room(s, roof, w, d, White, Teal);
                // Culture tanks with the meat growing inside, benches and a fridge.
                for (var i = -1; i <= 1; i++)
                {
                    s.Cylinder(i * 1.7f, Low, -2.4f, 0.62f, 0.4f, Grey, 10).Cylinder(i * 1.7f, 0.75f, -2.4f, 0.34f, 0.75f, "c9635a", 7, 0.7f).Cylinder(i * 1.7f, 1.9f, -2.4f, 0.62f, 0.25f, Grey, 10);
                    s.Glass().Cylinder(i * 1.7f, 0.6f, -2.4f, 0.56f, 1.3f, Glass, 10).Glass(false);
                }
                s.Box(0.6f, Low, -0.4f, 3.0f, 0.85f, 0.9f, White).Cylinder(0, 1.05f, -0.4f, 0.13f, 0.3f, Blue, 6, 0.5f).Cylinder(0.5f, 1.05f, -0.4f, 0.13f, 0.3f, Orange, 6, 0.5f).Box(1.4f, 1.05f, -0.4f, 0.4f, 0.45f, 0.4f, Dark);
                s.Box(-2.9f, Low, 1.4f, 0.9f, 1.8f, 1.8f, "cfd8e6").Box(-2.42f, 1.0f, 1.4f, 0.05f, 0.5f, 0.08f, Dark).Box(2.7f, Low, 2.0f, 1.2f, 0.85f, 1.6f, Wood).Box(2.7f, 1.05f, 2.0f, 0.7f, 0.1f, 1.0f, "c9635a");
                roof.Dome(1.3f, High + 0.2f, -0.8f, 1.7f, White, 12, 3, squash: 0.7f).Ring(1.75f, High + 0.2f, 0.45f, 0.1f, 12, Teal);
                roof.Cylinder(-2.2f, High + 0.2f, 1.6f, 0.4f, 1.6f, Grey, 8).Cylinder(-1.1f, High + 0.2f, 1.6f, 0.4f, 1.2f, Grey, 8).Box(-1.6f, High + 0.2f, -1.6f, 1.6f, 0.7f, 1.3f, Blue);
                break;
            case "landing_pad":
                s.Box(0, 0, 0, w, 0.3f, d, "5a6062").Cylinder(0, 0.3f, 0, 4.3f, 0.05f, White, 28).Cylinder(0, 0.31f, 0, 3.95f, 0.05f, "4b5455", 28);
                s.Box(-1.15f, 0.36f, 0, 0.55f, 0.03f, 3.2f, White).Box(1.15f, 0.36f, 0, 0.55f, 0.03f, 3.2f, White).Box(0, 0.36f, 0, 1.8f, 0.03f, 0.55f, White);
                foreach (var (x, z) in Quarters(4.45f)) s.Cylinder(x, 0.3f, z, 0.2f, 0.4f, Yellow, 7).Cylinder(x, 0.7f, z, 0.17f, 0.16f, Orange, 7, 0.6f, light: true);
                s.Cylinder(-4.4f, 0.3f, 0, 0.06f, 2.6f, Grey, 5).At(new Vector3(-4.0f, 2.7f, 0), 0, 0, -90).Cylinder(0, -0.4f, 0, 0.3f, 1.3f, Orange, 7, 0.45f).Origin();
                break;
            case "depot":
                Room(s, roof, w, d, Blue, Orange);
                foreach (var z in new[] { -1.7f, 1.7f })
                    for (var i = -1; i <= 1; i++)
                        s.Box(i * 1.6f, Low, z, 1.2f, 0.8f + 0.25f * ((i + 4) % 3), 1.1f, i == 0 ? Yellow : i < 0 ? "c9a06a" : Grey);
                s.Box(0.3f, Low, 0, 1.0f, 0.5f, 0.9f, "efd9b4");
                roof.Cylinder(-1.4f, High + 0.2f, 0, 0.5f, 0.5f, Grey, 8).Cylinder(1.4f, High + 0.2f, 0, 0.5f, 0.5f, Grey, 8);
                break;
            case "pine":
                Pine(s, "4f7d45");
                break;
            case "berm":
                s.Cylinder(0, 0, 0, 1.25f, 0.85f, Earth, 7, 0.45f).Cylinder(0.45f, 0, 0.4f, 0.7f, 0.5f, "85745a", 6, 0.4f);
                break;
            default:
                s.Box(0, 0, 0, w, 2.5f, d, Grey);
                break;
        }
    }

    public static LowPoly Pine(LowPoly s, string color) => s
        .Cylinder(0, 0, 0, 0.15f, 0.9f, "6b4f38", 5)
        .Cylinder(0, 0.7f, 0, 0.95f, 1.5f, color, 7, 0.25f)
        .Cylinder(0, 1.7f, 0, 0.74f, 1.4f, color, 7, 0.2f)
        .Cylinder(0, 2.6f, 0, 0.5f, 1.3f, color, 7, 0);

    private static IEnumerable<(float X, float Z)> Quarters(float d) => [(-d, -d), (d, -d), (d, d), (-d, d)];
}
