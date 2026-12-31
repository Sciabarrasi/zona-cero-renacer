using Godot;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>
/// Shape of each piece of furniture, centred on its tiles (one metre each) with its front towards +Z and resting on zero.
/// A model at res://models/furniture/&lt;id&gt;.glb replaces it.
/// </summary>
public static class FurnitureMeshes
{
    private const string White = "e4e1d6", Grey = "8d9491", Dark = "4b5455", Orange = "d9803b", Blue = "5b8fa8", Green = "6f9a4d",
        Yellow = "e0b43f", Rust = "9a5a3a", Glass = "a9cfc9", Teal = "3f9c8c", Wood = "8a6a48", Black = "23282a", Steel = "b9c2c0", Soil = "5a4632";

    /// <summary>Height of the mattress of each bed of a bunk.</summary>
    private const float LowBed = 0.46f, HighBed = 1.36f;

    private static readonly Dictionary<string, Mesh> Cache = [];

    public static Mesh For(string id) => Cache.TryGetValue(id, out var mesh) ? mesh : Cache[id] = BuildingMeshes.LoadModel("furniture/" + id) ?? Generate(id);

    /// <summary>The plants of a crop when they are ready. Null for everything else.</summary>
    public static Mesh? Plants(string id)
    {
        if (id is not ("radish" or "chard" or "potato" or "tomato" or "medicinal_herbs")) return null;
        if (Cache.TryGetValue(id + "_plants", out var mesh)) return mesh;
        var s = new LowPoly();
        for (var i = 0; i < 6; i++)
        {
            var x = -1.2f + i * 0.48f;
            foreach (var z in new[] { -0.2f, 0.2f }) Plant(s, id, x + z * 0.5f, z, i);
        }
        return Cache[id + "_plants"] = s.Build();
    }

    /// <summary>Where people use it, in metres from its centre.</summary>
    public static IEnumerable<Spot> Spots(FurnitureDef def, SpotKind kind)
    {
        switch (kind)
        {
            case SpotKind.Bed when def.Beds > 0:
                yield return Lying(def.Beds > 1 ? LowBed : 0.54f);
                if (def.Beds > 1) yield return Lying(HighBed);
                break;
            case SpotKind.Patient when def.Patients > 0:
                yield return Lying(0.7f);
                break;
            case SpotKind.Seat when def.Seats > 0:
                for (var i = 0; i < def.Seats; i++)
                {
                    var side = i % 2 == 0 ? -1 : 1;
                    yield return new Spot(new Vector3(side * 0.95f, 0, def.Seats > 2 ? i / 2 - 0.5f : 0), -side * Mathf.Pi / 2);
                }
                break;
            case SpotKind.Work when def.Workers > 0 || def.Care > 0:
                var people = Math.Max(1, def.Workers);
                for (var i = 0; i < people; i++)
                    yield return new Spot(new Vector3((i - (people - 1) / 2f) * 1.2f, 0, def.Height / 2f + 0.3f), Mathf.Pi);
                break;
        }
    }

    /// <summary>The figure starts at its feet, which go at the front.</summary>
    private static Spot Lying(float y) => new(new Vector3(0, y, 0.8f), 0, Lying: true);

    private static void Mattress(LowPoly s, float y, string blanket) => s
        .Box(0, y - 0.12f, 0, 0.84f, 0.12f, 1.86f, White).Box(0, y, 0.25f, 0.87f, 0.05f, 1.3f, blanket).Box(0, y, -0.72f, 0.66f, 0.1f, 0.32f, "f3f0e6");

    private static void Chair(LowPoly s, float x, float z)
    {
        var back = x < 0 ? -0.18f : 0.18f;
        s.Box(x, 0.3f, z, 0.42f, 0.06f, 0.42f, Orange).Box(x + back, 0.36f, z, 0.06f, 0.42f, 0.42f, Orange);
        foreach (var dx in new[] { -0.16f, 0.16f }) foreach (var dz in new[] { -0.16f, 0.16f }) s.Box(x + dx, 0, z + dz, 0.05f, 0.3f, 0.05f, Dark);
    }

    private static void Table(LowPoly s, float depth)
    {
        s.Box(0, 0.62f, 0, 1.15f, 0.07f, depth, White).Box(0, 0, 0, 0.16f, 0.62f, depth * 0.5f, Dark).Box(0, 0, 0, 0.6f, 0.05f, depth * 0.7f, Dark);
        for (var i = 0; i < (depth > 1 ? 2 : 1); i++)
        {
            var z = depth > 1 ? i - 0.5f : 0;
            s.Cylinder(-0.33f, 0.69f, z, 0.15f, 0.03f, Teal, 8).Cylinder(0.33f, 0.69f, z, 0.15f, 0.03f, Teal, 8).Cylinder(0, 0.69f, z + 0.12f, 0.05f, 0.14f, Glass, 6);
        }
    }

    private static void Trough(LowPoly s)
    {
        s.Box(0, 0.12f, 0, 2.86f, 0.36f, 0.82f, White).Box(0, 0.48f, 0, 2.7f, 0.03f, 0.68f, Soil);
        foreach (var x in new[] { -1.25f, 0f, 1.25f }) s.Box(x, 0, 0, 0.1f, 0.12f, 0.7f, Dark);
        // Watering pipe.
        s.Box(0, 0.56f, 0, 2.8f, 0.04f, 0.04f, Blue).Box(-1.38f, 0.45f, 0, 0.06f, 0.14f, 0.06f, Blue);
    }

    private static void Plant(LowPoly s, string id, float x, float z, int i)
    {
        const float y = 0.5f;
        switch (id)
        {
            case "radish":
                s.Cylinder(x, y, z, 0.08f, 0.09f, "c43f5e", 6).Cylinder(x, y + 0.06f, z, 0.05f, 0.2f, "6fa24a", 4, 2.6f);
                break;
            case "chard":
                s.Cylinder(x, y, z, 0.05f, 0.2f, i % 2 == 0 ? "e0b43f" : "d1495b", 5).Cylinder(x, y + 0.14f, z, 0.1f, 0.34f, "3f7d3a", 5, 1.7f);
                break;
            case "potato":
                s.Cylinder(x, y, z, 0.17f, 0.28f, "5f8f3e", 6, 0.6f).Cylinder(x + 0.1f, y, z + 0.06f, 0.1f, 0.2f, "74a549", 5, 0.5f).Box(x, y + 0.27f, z, 0.07f, 0.05f, 0.07f, "e9e2f2");
                break;
            case "tomato":
                s.Box(x, y, z, 0.03f, 1.0f, 0.03f, Wood).Cylinder(x, y + 0.12f, z, 0.17f, 0.75f, "4f8a3c", 6, 0.55f);
                for (var j = 0; j < 3; j++) s.Box(x + (j - 1) * 0.12f, y + 0.22f + 0.2f * j, z + 0.13f, 0.1f, 0.1f, 0.08f, "d9402f");
                break;
            default:
                s.Cylinder(x, y, z, 0.12f, 0.24f, "7fae7a", 6, 0.8f).Cylinder(x, y + 0.2f, z, 0.03f, 0.2f, "7fae7a", 4).Cylinder(x, y + 0.36f, z, 0.08f, 0.09f, i % 2 == 0 ? "a583d6" : "f0ead2", 5, 0.4f);
                break;
        }
    }

    private static Mesh Generate(string id)
    {
        var s = new LowPoly();
        switch (id)
        {
            case "bunk":
                foreach (var x in new[] { -0.44f, 0.44f }) foreach (var z in new[] { -0.95f, 0.95f }) s.Box(x, 0, z, 0.07f, 1.75f, 0.07f, Dark);
                s.Box(0, 0.26f, 0, 0.9f, 0.08f, 1.92f, Grey).Box(0, 1.16f, 0, 0.9f, 0.08f, 1.92f, Grey);
                Mattress(s, LowBed, Blue);
                Mattress(s, HighBed, Orange);
                s.Box(0, 1.55f, -0.95f, 0.88f, 0.05f, 0.05f, Dark).Box(-0.44f, 1.55f, -0.3f, 0.05f, 0.05f, 1.3f, Dark);
                for (var i = 0; i < 4; i++) s.Box(0.24f, 0.3f + i * 0.28f, 0.99f, 0.36f, 0.05f, 0.05f, Yellow);
                break;
            case "single_bed":
                s.Box(0, 0, 0, 0.92f, 0.42f, 1.94f, Wood).Box(0, 0, -0.95f, 0.92f, 0.95f, 0.07f, Wood);
                Mattress(s, 0.54f, Green);
                break;
            case "table_2":
                Table(s, 0.75f);
                Chair(s, -0.95f, 0);
                Chair(s, 0.95f, 0);
                break;
            case "table_4":
                Table(s, 1.7f);
                foreach (var z in new[] { -0.5f, 0.5f }) { Chair(s, -0.95f, z); Chair(s, 0.95f, z); }
                break;
            case "ration_maker":
                // A fermenter that feeds a small griddle: rations come out on trays at the front.
                s.Box(0, 0, 0, 1.86f, 0.62f, 1.7f, Steel).Box(0, 0.62f, 0, 1.92f, 0.05f, 1.76f, Dark);
                s.Cylinder(-0.42f, 0.67f, -0.3f, 0.4f, 0.12f, Orange, 12).Cylinder(-0.42f, 0.8f, -0.3f, 0.3f, 0.45f, "d6a85a", 10).Glass().Cylinder(-0.42f, 0.79f, -0.3f, 0.38f, 0.72f, Glass, 12).Glass(false).Cylinder(-0.42f, 1.5f, -0.3f, 0.4f, 0.14f, Orange, 12, 0.6f);
                s.Box(0.45f, 0.67f, -0.4f, 0.75f, 0.75f, 0.7f, White).Box(0.45f, 0.95f, -0.04f, 0.5f, 0.3f, 0.03f, Glass, light: true).Beam(new(-0.42f, 1.62f, -0.3f), new(0.45f, 1.42f, -0.4f), 0.09f, Dark);
                for (var i = -1; i <= 1; i++) s.Box(i * 0.5f, 0.67f, 0.5f, 0.38f, 0.04f, 0.46f, Teal).Box(i * 0.5f - 0.07f, 0.71f, 0.45f, 0.14f, 0.09f, 0.16f, "c98d4e").Box(i * 0.5f + 0.09f, 0.71f, 0.58f, 0.11f, 0.06f, 0.12f, Green);
                break;
            case "water_fountain":
                s.Box(0, 0, -0.08f, 0.56f, 0.8f, 0.5f, Blue).Box(0, 0.8f, 0, 0.66f, 0.08f, 0.68f, White).Cylinder(0, 0.88f, 0.05f, 0.22f, 0.02f, "9fd6ef", 8);
                s.Box(0, 0.88f, -0.24f, 0.4f, 0.5f, 0.12f, White).Box(0, 1.1f, -0.1f, 0.05f, 0.05f, 0.2f, Dark).Box(0, 1.2f, -0.17f, 0.2f, 0.09f, 0.02f, "9fe0ff", light: true);
                break;
            case "television":
                s.Box(0, 0, -0.1f, 1.8f, 0.42f, 0.6f, Wood).Box(0, 0.42f, -0.15f, 0.3f, 0.12f, 0.2f, Dark).Box(0, 0.54f, -0.15f, 1.55f, 0.9f, 0.12f, Black).Box(0, 0.6f, -0.085f, 1.42f, 0.78f, 0.02f, Glass, light: true);
                s.Box(-0.65f, 0.42f, 0.02f, 0.25f, 0.1f, 0.2f, Dark).Box(0.6f, 0.42f, 0, 0.12f, 0.24f, 0.12f, Green);
                break;
            case "radish" or "chard" or "potato" or "tomato" or "medicinal_herbs":
                Trough(s);
                break;
            case "smelter":
                s.Box(0, 0, -0.1f, 1.8f, 0.3f, 1.7f, Dark).Cylinder(-0.15f, 0.3f, -0.2f, 0.72f, 1.1f, Rust, 10, 0.85f).Cylinder(-0.15f, 1.4f, -0.2f, 0.62f, 0.2f, Dark, 10, 0.6f).Cylinder(-0.15f, 1.6f, -0.2f, 0.18f, 0.7f, Grey, 8);
                s.Box(-0.15f, 0.55f, 0.46f, 0.5f, 0.45f, 0.08f, Orange, light: true).Box(-0.15f, 0.3f, 0.65f, 0.6f, 0.2f, 0.4f, Grey);
                for (var i = 0; i < 3; i++) s.Box(0.68f, 0.3f + i * 0.13f, 0.45f - i * 0.05f, 0.34f, 0.11f, 0.6f - i * 0.1f, "cfd8e6");
                break;
            case "bio_vat":
                s.Box(0, 0, 0, 1.8f, 0.25f, 1.8f, Dark).Cylinder(-0.3f, 0.25f, -0.2f, 0.62f, 0.25f, Yellow, 12).Cylinder(-0.3f, 0.5f, -0.2f, 0.5f, 0.75f, "efd9b4", 10);
                s.Glass().Cylinder(-0.3f, 0.5f, -0.2f, 0.58f, 1.1f, Glass, 12).Glass(false).Cylinder(-0.3f, 1.6f, -0.2f, 0.62f, 0.2f, Yellow, 12, 0.8f);
                s.Box(0.6f, 0.25f, -0.35f, 0.42f, 1.15f, 0.6f, White).Box(0.6f, 0.95f, -0.03f, 0.3f, 0.26f, 0.03f, Glass, light: true).Beam(new(-0.3f, 1.7f, -0.2f), new(0.6f, 1.35f, -0.35f), 0.1f, Grey);
                s.Box(0.4f, 0.25f, 0.6f, 0.8f, 0.22f, 0.36f, "efd9b4").Box(-0.5f, 0.25f, 0.68f, 0.6f, 0.16f, 0.3f, Wood);
                break;
            case "spares_machine":
                s.Box(0, 0, -0.1f, 2.8f, 0.6f, 1.2f, Dark).Box(0, 0.6f, 0.05f, 2.8f, 0.06f, 0.6f, Grey);
                for (var i = -2; i <= 2; i++) s.Box(i * 0.55f, 0.66f, 0.05f, 0.24f, 0.16f, 0.24f, i % 2 == 0 ? "9fc4c9" : Orange);
                // The press.
                s.Box(-0.55f, 0.6f, -0.45f, 1.1f, 1.25f, 0.35f, Yellow).Box(-0.55f, 1.35f, 0, 1.1f, 0.45f, 0.75f, Yellow).Cylinder(-0.55f, 0.9f, 0.05f, 0.17f, 0.45f, Steel, 8);
                s.Box(0.85f, 0.6f, -0.45f, 0.8f, 0.8f, 0.4f, White).Box(0.85f, 0.95f, -0.23f, 0.55f, 0.32f, 0.03f, Glass, light: true);
                s.At(new Vector3(0.2f, 1.1f, -0.42f), 0, 90).Cylinder(0, 0, 0, 0.26f, 0.1f, Rust, 10).Origin();
                break;
            case "weapons_machine":
                s.Box(0, 0, -0.1f, 2.8f, 0.75f, 1.1f, "55605c").Box(0, 0.75f, -0.1f, 2.86f, 0.05f, 1.16f, Wood);
                // Lathe, with a barrel in it.
                s.Box(-1.05f, 0.8f, -0.15f, 0.5f, 0.5f, 0.5f, Blue).Box(0.15f, 0.8f, -0.15f, 0.25f, 0.36f, 0.4f, Blue).Beam(new(-0.8f, 1.06f, -0.15f), new(0.05f, 1.06f, -0.15f), 0.08f, Black);
                // Rack with what is finished.
                s.Box(0.85f, 0.8f, -0.5f, 0.95f, 0.95f, 0.08f, Wood);
                for (var i = 0; i < 3; i++) s.Beam(new(0.45f, 1.0f + i * 0.26f, -0.42f), new(1.15f, 1.0f + i * 0.26f, -0.42f), 0.06f, Black).Box(1.17f, 0.93f + i * 0.26f, -0.42f, 0.2f, 0.12f, 0.06f, Wood);
                s.Box(0.85f, 0.8f, 0.15f, 0.5f, 0.18f, 0.35f, "a9b4e8").Box(-1.05f, 1.3f, -0.15f, 0.3f, 0.12f, 0.3f, Orange, light: true);
                break;
            case "container_press":
                // Sheets of zirconium on one side, the press in the middle and what is finished on the other.
                s.Box(0, 0, -0.1f, 2.8f, 0.5f, 1.4f, Dark).Box(0, 0.5f, -0.1f, 2.86f, 0.05f, 1.46f, Grey);
                for (var i = 0; i < 4; i++) s.Box(-1.05f, 0.55f + i * 0.09f, -0.1f, 0.6f, 0.07f, 0.9f - i * 0.06f, "cfd8e6");
                foreach (var x in new[] { -0.52f, 0.52f }) s.Box(x, 0.55f, -0.2f, 0.16f, 1.35f, 0.5f, Yellow);
                s.Box(0, 1.75f, -0.2f, 1.3f, 0.3f, 0.66f, Yellow).Cylinder(0, 1.2f, -0.2f, 0.16f, 0.6f, Steel, 8).Cylinder(0, 1.12f, -0.2f, 0.36f, 0.12f, Dark, 10).Cylinder(0, 0.55f, -0.2f, 0.32f, 0.5f, Steel, 10);
                s.Cylinder(1.05f, 0.55f, -0.2f, 0.27f, 0.62f, Steel, 9).Cylinder(1.05f, 0.65f, -0.2f, 0.3f, 0.08f, Yellow, 9).Cylinder(1.05f, 1.0f, -0.2f, 0.3f, 0.08f, Yellow, 9).Cylinder(1.05f, 1.17f, -0.2f, 0.18f, 0.06f, Dark, 9);
                s.Box(0, 0.62f, 0.42f, 0.5f, 0.26f, 0.12f, White).Box(0, 0.68f, 0.49f, 0.32f, 0.13f, 0.02f, Glass, light: true);
                break;
            case "distiller":
                // The boiler, the column, the coil where the steam cools down and the tank of clean water.
                s.Box(0, 0, 0, 2.8f, 0.2f, 1.8f, Dark).Cylinder(-0.95f, 0.2f, -0.2f, 0.42f, 0.3f, Rust, 10).Cylinder(-0.95f, 0.5f, -0.2f, 0.48f, 0.65f, "c98d4e", 12).Dome(-0.95f, 1.15f, -0.2f, 0.48f, "c98d4e", 12, 3, squash: 0.7f);
                s.Box(-0.95f, 0.28f, 0.24f, 0.36f, 0.2f, 0.06f, Orange, light: true).Cylinder(-0.95f, 1.45f, -0.2f, 0.12f, 0.55f, "c98d4e", 8).Beam(new(-0.95f, 1.95f, -0.2f), new(0.05f, 1.75f, -0.2f), 0.13f, "c98d4e");
                s.Glass().Cylinder(0.05f, 0.4f, -0.2f, 0.34f, 1.4f, Glass, 10).Glass(false).Cylinder(0.05f, 0.2f, -0.2f, 0.38f, 0.2f, Steel, 10).Cylinder(0.05f, 1.8f, -0.2f, 0.38f, 0.1f, Steel, 10);
                for (var i = 0; i < 6; i++) s.Cylinder(0.05f, 0.5f + i * 0.2f, -0.2f, 0.22f, 0.07f, "c98d4e", 9);
                s.Beam(new(0.05f, 0.35f, -0.2f), new(0.95f, 0.45f, -0.2f), 0.09f, Blue).Cylinder(0.95f, 0.2f, -0.2f, 0.42f, 1.15f, Blue, 12).Cylinder(0.95f, 1.35f, -0.2f, 0.45f, 0.1f, White, 12).Box(0.95f, 0.45f, 0.22f, 0.14f, 0.7f, 0.04f, "9fe0ff", light: true);
                s.Box(0.05f, 0.2f, 0.6f, 0.9f, 0.62f, 0.35f, White).Box(0.05f, 0.52f, 0.785f, 0.55f, 0.2f, 0.02f, Glass, light: true);
                break;
            case "stretcher":
                foreach (var z in new[] { -0.75f, 0.75f }) s.Box(0, 0.08f, z, 0.6f, 0.06f, 0.06f, Dark).Box(0, 0.1f, z, 0.07f, 0.45f, 0.07f, Grey);
                foreach (var x in new[] { -0.28f, 0.28f }) foreach (var z in new[] { -0.75f, 0.75f }) s.Cylinder(x, 0, z, 0.07f, 0.1f, Black, 6);
                s.Box(0, 0.5f, 0, 0.84f, 0.06f, 1.9f, Steel);
                Mattress(s, 0.68f, Teal);
                s.Box(0.42f, 0, -0.88f, 0.04f, 1.6f, 0.04f, Steel).Box(0.36f, 1.35f, -0.88f, 0.14f, 0.22f, 0.06f, "e9f4f0").Box(-0.44f, 0.6f, 0, 0.03f, 0.2f, 1.1f, Steel);
                break;
            case "medicine_cabinet":
                s.Box(0, 0, -0.1f, 1.8f, 1.7f, 0.6f, White).Box(0, 1.7f, -0.1f, 1.86f, 0.06f, 0.66f, Teal);
                foreach (var x in new[] { -0.44f, 0.44f })
                {
                    s.Box(x, 0.12f, 0.205f, 0.8f, 1.45f, 0.02f, "cfe6df");
                    for (var i = 0; i < 4; i++) for (var j = -1; j <= 1; j++) s.Box(x + j * 0.22f, 0.24f + i * 0.34f, 0.23f, 0.14f, 0.18f, 0.03f, (i + j) % 2 == 0 ? Teal : Orange);
                }
                s.Box(0, 1.2f, 0.24f, 0.3f, 0.1f, 0.03f, "d1495b").Box(0, 1.1f, 0.24f, 0.1f, 0.3f, 0.03f, "d1495b");
                break;
            case "meat_vat":
                s.Box(0, 0, 0, 1.8f, 0.3f, 1.8f, Grey);
                foreach (var x in new[] { -0.43f, 0.43f })
                {
                    s.Cylinder(x, 0.3f, -0.25f, 0.41f, 0.16f, Steel, 12).Cylinder(x, 0.62f, -0.25f, 0.23f, 0.6f, "c9635a", 7, 0.7f).Cylinder(x, 1.55f, -0.25f, 0.41f, 0.2f, Steel, 12);
                    s.Glass().Cylinder(x, 0.46f, -0.25f, 0.38f, 1.09f, Glass, 12).Glass(false);
                }
                s.Box(0, 0.3f, 0.55f, 1.3f, 0.45f, 0.4f, White).Box(-0.3f, 0.45f, 0.76f, 0.4f, 0.2f, 0.02f, Glass, light: true).Box(0.35f, 0.75f, 0.55f, 0.4f, 0.08f, 0.26f, "c9635a").Beam(new(-0.43f, 1.75f, -0.25f), new(0.43f, 1.75f, -0.25f), 0.09f, Orange);
                break;
            case "medicine_bench":
                s.Box(0, 0, -0.35f, 2.8f, 0.78f, 0.75f, White).Box(0, 0.78f, -0.35f, 2.86f, 0.05f, 0.82f, Teal).Box(-1.15f, 0, 0.45f, 0.5f, 0.78f, 0.9f, White).Box(-1.15f, 0.78f, 0.45f, 0.56f, 0.05f, 0.95f, Teal);
                // Still, flasks, press for the herbs and jars.
                s.Cylinder(-0.45f, 0.83f, -0.4f, 0.2f, 0.32f, "a9db7a", 8, 0.4f).Cylinder(-0.45f, 1.15f, -0.4f, 0.05f, 0.22f, Glass, 6).Beam(new(-0.45f, 1.35f, -0.4f), new(0.1f, 1.02f, -0.4f), 0.05f, Glass).Cylinder(0.1f, 0.83f, -0.4f, 0.13f, 0.22f, "8fe0c0", 7, 0.5f);
                s.Box(0.75f, 0.83f, -0.45f, 0.62f, 0.5f, 0.45f, Steel).Box(0.75f, 1.0f, -0.21f, 0.42f, 0.22f, 0.02f, Glass, light: true);
                for (var i = 0; i < 3; i++) s.Cylinder(-1.25f + i * 0.18f, 0.83f, 0.6f - i * 0.16f, 0.07f, 0.18f, i == 1 ? Orange : Teal, 6);
                s.Cylinder(1.22f, 0.83f, -0.35f, 0.11f, 0.12f, Wood, 7).Cylinder(1.22f, 0.93f, -0.35f, 0.1f, 0.16f, Green, 5, 0.3f);
                break;
            case "camera_terminal":
                s.Box(0, 0, 0.05f, 2.8f, 0.68f, 0.62f, Dark).Box(0, 0.68f, 0.05f, 2.86f, 0.05f, 0.68f, Steel);
                for (var i = -1; i <= 1; i++) s.Box(i * 0.92f, 0.8f, -0.2f, 0.86f, 0.62f, 0.08f, Black).Box(i * 0.92f, 0.86f, -0.155f, 0.76f, 0.5f, 0.02f, Glass, light: true).Box(i * 0.92f, 0.73f, 0.15f, 0.5f, 0.03f, 0.2f, Black);
                s.Box(1.25f, 1.45f, -0.2f, 0.12f, 0.14f, 0.3f, White).Box(1.25f, 1.42f, -0.2f, 0.04f, 0.08f, 0.04f, Dark);
                break;
            case "radio_terminal":
                s.Box(0, 0, 0.05f, 1.8f, 0.68f, 0.62f, Wood).Box(-0.25f, 0.68f, -0.05f, 1.1f, 0.5f, 0.4f, "55605c").Box(-0.5f, 0.88f, 0.16f, 0.42f, 0.18f, 0.02f, Orange, light: true);
                s.At(new Vector3(0.02f, 0.92f, 0.15f), 0, 90).Cylinder(0, 0, 0, 0.09f, 0.05f, Black, 8).Origin().Box(-0.35f, 0.72f, 0.16f, 0.6f, 0.07f, 0.02f, Black);
                s.Box(0.62f, 0.68f, 0.1f, 0.12f, 0.03f, 0.12f, Black).Beam(new(0.62f, 0.7f, 0.1f), new(0.56f, 0.95f, 0.18f), 0.03f, Steel).Box(0.56f, 0.93f, 0.18f, 0.08f, 0.08f, 0.08f, Black);
                s.Cylinder(0.78f, 0.68f, -0.15f, 0.025f, 1.5f, Steel, 5).Box(0.78f, 2.1f, -0.15f, 0.3f, 0.03f, 0.03f, Steel).Box(0.78f, 1.9f, -0.15f, 0.2f, 0.03f, 0.03f, Steel);
                break;
            default:
                s.Box(0, 0, 0, 0.8f, 0.8f, 0.8f, Grey);
                break;
        }
        return s.Build();
    }
}
