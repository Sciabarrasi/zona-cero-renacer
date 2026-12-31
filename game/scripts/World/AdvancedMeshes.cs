using Godot;

namespace ZonaCero.Game.World;

/// <summary>Shapes of the buildings whose blueprint comes from the State. They are larger than the rest, and their silhouettes stand out.</summary>
public static partial class BuildingMeshes
{
    private const string Panel = "2f4a6b", PanelLine = "8fb3cf", Leaf = "7da648", DarkLeaf = "557f3c", WaterTop = "4f9fc4";

    private static readonly HashSet<string> AdvancedRooms = ["vertical_farm", "biosphere", "residence", "home_tower", "recycling_plant", "materials_complex"];

    /// <summary>Beds on the ground floor, the only one that is seen from above; the rest are upstairs.</summary>
    private static IEnumerable<(float X, float Z)> Dormitory(int columns, int rows, float each, float apart) =>
        from row in Enumerable.Range(0, rows) from column in Enumerable.Range(0, columns)
        select ((column - (columns - 1) / 2f) * each, (row - (rows - 1) / 2f) * apart);

    private static IEnumerable<(float X, float Z)> ResidenceBeds => Dormitory(6, 3, 2.0f, 4.0f);
    private static IEnumerable<(float X, float Z)> TowerBeds => Dormitory(10, 5, 2.0f, 4.0f);

    private static readonly Dictionary<(string, SpotKind), Spot[]> AdvancedSpots = new()
    {
        [("residence", SpotKind.Bed)] = [.. ResidenceBeds.Select(b => Lying(b.X, b.Z, 0))],
        [("home_tower", SpotKind.Bed)] = [.. TowerBeds.Select(b => Lying(b.X, b.Z, 0))],
        [("vertical_farm", SpotKind.Work)] = [Standing(-2.1f, 0, 90), Standing(2.1f, 1.5f, -90)],
        [("biosphere", SpotKind.Work)] = [Standing(-6, 3, 40), Standing(6, 3, -40), Standing(-6, -3, 120), Standing(6, -3, 240), Standing(0, 7, 180), Standing(0, -7, 0)],
        [("recycling_plant", SpotKind.Work)] = [Standing(-1.6f, 1.4f, 180), Standing(2.2f, 1.4f, 180)],
        [("materials_complex", SpotKind.Work)] = [Standing(-6, 0.4f, 180), Standing(-2, 0.4f, 180), Standing(2, 0.4f, 180), Standing(6, 0.4f, 180), Standing(0, 5.4f, 180)],
    };

    /// <returns>False if it is not one of them.</returns>
    private static bool GenerateAdvanced(string id, float w, float d, IReadOnlyList<Door> doors, LowPoly s, LowPoly roof)
    {
        switch (id)
        {
            case "solar_field":
                s.Box(0, 0, 0, w, 0.15f, d, Dark);
                for (var i = 0; i < 4; i++)
                    foreach (var x in new[] { -2.85f, 2.85f })
                    {
                        var z = (i - 1.5f) * 2.8f;
                        foreach (var leg in new[] { -2f, 2f }) s.Cylinder(x + leg, 0.15f, z, 0.11f, 1.5f, Grey, 5);
                        s.At(new Vector3(x, 1.6f, z), 0, 30).Box(0, 0, 0, 5.4f, 0.12f, 2.4f, Panel).Box(0, 0.121f, 0, 5.4f, 0.02f, 0.07f, PanelLine);
                        for (var j = -2; j <= 2; j++) s.Box(j * 1.08f, 0.121f, 0, 0.06f, 0.02f, 2.35f, PanelLine);
                        s.Origin();
                    }
                s.Box(0, 0.15f, 5.1f, 2.6f, 1.3f, 0.9f, White).Box(0, 1.45f, 5.1f, 2.8f, 0.14f, 1.1f, Orange).Box(0, 0.6f, 5.56f, 1.6f, 0.4f, 0.04f, Glass, light: true);
                return true;

            case "solar_tower":
                // Mirrors all around that look at the top of the tower, and the tanks that keep the heat for the night.
                s.Box(0, 0, 0, w, 0.15f, d, Earth).Cylinder(0, 0.15f, 0, 3.6f, 0.25f, Dark, 16);
                foreach (var (radius, count) in new[] { (5.6f, 14), (7.7f, 20), (9.8f, 26) })
                    for (var i = 0; i < count; i++)
                    {
                        var angle = Mathf.Tau * (i + 0.5f) / count;
                        var place = new Vector3(Mathf.Sin(angle) * radius, 0.15f, Mathf.Cos(angle) * radius);
                        s.Cylinder(place.X, 0.15f, place.Z, 0.08f, 1.0f, Grey, 5);
                        s.At(place + Vector3.Up, Mathf.RadToDeg(angle) + 180, 40).Box(0, 0, 0, 1.75f, 0.09f, 1.35f, "b9d3e0").Box(0, 0.091f, 0, 0.06f, 0.01f, 1.35f, Panel).Origin();
                    }
                s.Cylinder(0, 0.4f, 0, 1.7f, 15.5f, White, 12, 0.6f).Cylinder(0, 6, 0, 1.4f, 0.5f, Orange, 12, 0.98f).Cylinder(0, 15.6f, 0, 1.55f, 0.35f, Dark, 12);
                s.Cylinder(0, 15.95f, 0, 1.25f, 2.3f, Glass, 12, light: true).Cylinder(0, 18.25f, 0, 1.6f, 0.4f, Orange, 12, 0.7f);
                foreach (var x in new[] { -2.7f, 2.7f }) s.Cylinder(x, 0.4f, 0, 0.95f, 2.6f, Rust, 12).Dome(x, 3.0f, 0, 0.95f, White, 12, 3, squash: 0.5f).Beam(new(x, 2.2f, 0), new(0, 3.2f, 0), 0.2f, Grey);
                return true;

            case "deep_well":
                s.Box(0, 0, 0, w, 0.25f, d, Dark);
                foreach (var (x, z) in Quarters(1)) s.Beam(new(x * 2.2f - 1.4f, 0.25f, z * 2.2f - 1), new(x * 0.6f - 1.4f, 8.6f, z * 0.6f - 1), 0.26f, Grey);
                foreach (var (y, half) in new[] { (2.6f, 1.75f), (5.2f, 1.25f) }) s.At(new Vector3(-1.4f, 0, -1)).Walls(half * 2, half * 2, y, 0.16f, 0.16f, Orange).Origin();
                s.Box(-1.4f, 8.6f, -1, 1.9f, 0.6f, 1.9f, Orange).Cylinder(-1.4f, 0.25f, -1, 0.4f, 8.4f, Blue, 9).Cylinder(-1.4f, 0.25f, -1, 1.3f, 0.7f, Dark, 10);
                foreach (var z in new[] { -2.6f, 0.4f }) s.Cylinder(3.1f, 0.25f, z, 1.3f, 3.6f, Blue, 14).Dome(3.1f, 3.85f, z, 1.3f, White, 14, 3, squash: 0.45f).Cylinder(3.1f, 1.6f, z, 1.34f, 0.25f, White, 14);
                s.Box(1.6f, 0.25f, 3.4f, 5.2f, 2.0f, 2.2f, White).Box(1.6f, 2.25f, 3.4f, 5.5f, 0.18f, 2.5f, Blue).Box(1.6f, 1.0f, 4.52f, 3.6f, 0.7f, 0.05f, Glass, light: true);
                s.Box(0.6f, 0.6f, -1, 3.4f, 0.3f, 0.3f, Blue).Box(-1.4f, 0.5f, 1.4f, 0.3f, 0.3f, 2.6f, Blue);
                return true;

            case "water_plant":
                s.Box(0, 0, 0, w, 0.25f, d, Dark);
                foreach (var (x, z) in new[] { (-4.6f, -4.6f), (-4.6f, 4.0f), (4.0f, 4.0f) })
                {
                    s.Cylinder(x, 0.25f, z, 3.7f, 1.3f, White, 20).Cylinder(x, 1.55f, z, 3.4f, 0.03f, WaterTop, 20).Cylinder(x, 1.55f, z, 0.6f, 0.7f, Grey, 10);
                    s.At(new Vector3(x, 0, z), 40).Box(1.8f, 1.95f, 0, 3.8f, 0.12f, 0.6f, Orange).Origin();
                }
                s.Cylinder(4.9f, 0.25f, -5.2f, 2.9f, 6.2f, Blue, 18).Dome(4.9f, 6.45f, -5.2f, 2.9f, White, 18, 4, squash: 0.45f);
                foreach (var y in new[] { 1.8f, 4.4f }) s.Cylinder(4.9f, y, -5.2f, 2.96f, 0.35f, White, 18);
                s.Box(0.2f, 0.25f, -5.2f, 3.2f, 3.0f, 5.0f, White).Box(0.2f, 3.25f, -5.2f, 3.5f, 0.2f, 5.3f, Teal).Box(0.2f, 1.6f, -2.67f, 2.2f, 0.9f, 0.05f, Glass, light: true);
                s.Box(0, 0.4f, 0, 0.45f, 0.45f, 9, Blue).Box(0, 0.4f, 0.2f, 9, 0.45f, 0.45f, Blue);
                return true;

            case "vertical_farm":
                Room(s, roof, w, d, White, Dark, doors);
                foreach (var x in new[] { -4.2f, 0f, 4.2f }) Planter(s, x, 0, 1.5f, d - 4);
                for (var floor = 0; floor < 3; floor++)
                {
                    float y = High + 0.22f + floor * 2.5f, side = w - 1.8f - floor * 1.4f, deep = d - 1.8f - floor * 1.4f;
                    foreach (var x in new[] { -0.3f, 0f, 0.3f }) roof.Box(x * side, y + 0.1f, 0, side * 0.2f, 0.4f, deep * 0.82f, Wood).Box(x * side, y + 0.5f, 0, side * 0.18f, 0.75f, deep * 0.78f, floor % 2 == 0 ? Leaf : DarkLeaf);
                    foreach (var (x, z) in Quarters(1)) roof.Box(x * (side / 2 - 0.1f), y, z * (deep / 2 - 0.1f), 0.24f, 2.3f, 0.24f, White);
                    // A hedge around each floor, on the ledge of the one below.
                    roof.Walls(side + 1.05f, deep + 1.05f, y, 0.45f, 0.42f, floor % 2 == 0 ? DarkLeaf : Leaf);
                    roof.Glass().Walls(side - 0.1f, deep - 0.1f, y, 2.3f, 0.06f, Glass).Glass(false).Box(0, y + 2.3f, 0, side + 0.25f, 0.2f, deep + 0.25f, White);
                }
                roof.Cylinder(0, High + 7.92f, 0, 1.2f, 1.1f, Blue, 12).Cylinder(0, High + 9.02f, 0, 1.3f, 0.18f, Orange, 12);
                return true;

            case "biosphere":
                s.Box(0, 0, 0, w, Low, d, White).Box(0, Low, 0, w - 0.5f, 0.02f, d - 0.5f, "8a7a5c");
                Walls(s, w - 0.2f, d - 0.2f, Low, Cut - Low, White, doors);
                // Orchards in a circle around a pond.
                s.Cylinder(0, Low, 0, 3.0f, 0.3f, Rock, 16).Cylinder(0, Low + 0.3f, 0, 2.7f, 0.02f, WaterTop, 16);
                foreach (var (x, z) in Quarters(6.6f)) Planter(s, x, z, 4.4f, 4.4f);
                for (var i = 0; i < 12; i++)
                {
                    var angle = Mathf.Tau * i / 12;
                    var (x, z, tall) = (Mathf.Sin(angle) * 4.6f, Mathf.Cos(angle) * 4.6f, 2.6f + 1.4f * Space.Hash(i, 3));
                    roof.Cylinder(x, Low, z, 0.16f, tall, Wood, 5).Cylinder(x, tall - 0.6f, z, 1.15f, 1.7f, i % 2 == 0 ? Leaf : DarkLeaf, 7, 0.35f);
                }
                roof.Glass();
                Walls(roof, w - 0.3f, d - 0.3f, Cut, DoorHeight - Cut, Glass, doors);
                roof.Glass(false);
                Walls(roof, w - 0.16f, d - 0.16f, DoorHeight, 0.3f, White, []);
                Doors(s, roof, w, d, doors, Orange);
                Vault(roof, w, d, DoorHeight + 0.3f, 8.2f, 7, 0.16f);
                return true;

            case "residence":
                Room(s, roof, w, d, White, Green, doors);
                Partitions(s, 6, 3);
                foreach (var (i, (x, z)) in ResidenceBeds.Index()) Bed(s, x, z, 0, i % 2 == 0 ? Blue : Teal);
                Storeys(roof, 0, 0, w - 1.4f, d - 1.4f, High + 0.22f, 2);
                Storeys(roof, 0, -1.2f, w - 5, d - 5, High + 5.42f, 1);
                foreach (var (x, z) in Quarters(1)) Terrace(roof, x * (w / 2 - 2.0f), High + 5.42f, z * (d / 2 - 1.7f));
                return true;

            case "home_tower":
                Room(s, roof, w, d, White, Green, doors);
                Partitions(s, 10, 5);
                foreach (var (i, (x, z)) in TowerBeds.Index()) Bed(s, x, z, 0, i % 3 == 0 ? Orange : i % 3 == 1 ? Blue : Teal);
                Storeys(roof, 0, 0, w - 2, d - 2, High + 0.22f, 1);
                Storeys(roof, 0, -1, 9.2f, 9.2f, High + 2.82f, 6);
                foreach (var x in new[] { -6.6f, 6.6f }) Storeys(roof, x, 1.5f, 5.0f, 10.5f, High + 2.82f, 3);
                foreach (var x in new[] { -6.5f, -2.2f, 2.2f, 6.5f }) Terrace(roof, x, High + 2.82f, d / 2 - 2.2f);
                foreach (var x in new[] { -6.6f, 6.6f }) Terrace(roof, x, High + 10.62f, 1.5f);
                roof.Cylinder(0, High + 18.4f, -1, 0.12f, 3.6f, Dark, 6).Box(0, High + 22, -1, 0.35f, 0.35f, 0.35f, Orange, light: true);
                return true;

            case "recycling_plant":
                Room(s, roof, w, d, Grey, Dark, doors);
                s.Box(0, Low, -0.2f, w - 3.5f, 0.55f, 1.3f, Dark).Box(0, Low + 0.55f, -0.2f, w - 3.7f, 0.05f, 1.0f, Black);
                for (var i = 0; i < 6; i++) s.Box(-3.4f + i * 1.35f, Low + 0.6f, -0.2f + (i % 2 - 0.5f) * 0.3f, 0.5f, 0.3f, 0.45f, i % 3 == 0 ? Rust : i % 3 == 1 ? Blue : Yellow);
                foreach (var x in new[] { -3f, 0f, 3f }) s.Box(x, Low, -3.6f, 2.2f, 0.7f, 1.8f, x == 0 ? Orange : Yellow);
                foreach (var z in Spread(d - 2, 3.2f)) roof.At(new Vector3(0, High + 0.2f, z)).Roof(0, 0, 0, w - 0.8f, 1.2f, 2.9f, Rust).Origin();
                // Hopper where the scrap goes in, and its conveyor.
                roof.Cylinder(-2.8f, High + 1.2f, -2.4f, 1.0f, 2.6f, Yellow, 8, 1.9f).Beam(new(5.0f, High + 0.3f, 3.6f), new(-2.4f, High + 4.1f, -2.0f), 0.7f, Dark);
                roof.Cylinder(3.6f, High, -3.6f, 0.55f, 4.6f, White, 10, 0.8f).Cylinder(3.6f, High + 3.5f, -3.6f, 0.53f, 0.5f, Orange, 10);
                return true;

            case "materials_complex":
                Room(s, roof, w, d, Grey, Dark, doors);
                foreach (var x in new[] { -6f, -2f, 2f, 6f }) s.Box(x, Low, -1.6f, 2.8f, 0.75f, 2.2f, x < 0 ? Orange : Yellow).Box(x, Low, -6.0f, 3.0f, 0.75f, 2.4f, Grey);
                s.Box(0, Low, 3.6f, w - 4, 0.55f, 1.5f, Dark).Box(0, Low + 0.55f, 3.6f, w - 4.2f, 0.05f, 1.2f, Black);
                foreach (var x in Spread(w - 2, 4.2f)) roof.At(new Vector3(x, High + 0.2f, 2.8f), 90).Roof(0, 0, 0, d - 7.5f, 1.9f, 4.0f, Orange).Origin();
                roof.Box(-4.6f, High + 0.2f, -6.2f, 8.4f, 3.6f, 5.4f, White).Box(-4.6f, High + 3.8f, -6.2f, 8.8f, 0.25f, 5.8f, Dark).Box(-4.6f, High + 1.6f, -3.47f, 7.0f, 1.0f, 0.06f, Glass, light: true);
                foreach (var x in new[] { -7.2f, -4.6f }) roof.Cylinder(x, High + 4, -6.8f, 0.8f, 6.4f, White, 12, 0.75f).Cylinder(x, High + 8.4f, -6.8f, 0.68f, 0.7f, Orange, 12);
                foreach (var x in new[] { 2.2f, 5.0f, 7.8f }) roof.Cylinder(x, High + 0.2f, -6.6f, 1.25f, 4.6f, "aab2a8", 14).Dome(x, High + 4.8f, -6.6f, 1.25f, Teal, 14, 3, squash: 0.5f);
                roof.Beam(new(-1.2f, High + 3.2f, -5), new(7.8f, High + 4.2f, -5), 0.35f, Rust);
                return true;
        }
        return false;
    }

    /// <summary>Raised bed full of plants, below the cut of the walls.</summary>
    private static void Planter(LowPoly s, float x, float z, float width, float depth)
    {
        s.Box(x, Low, z, width, 0.35f, depth, Wood).Box(x, Low + 0.35f, z, width - 0.2f, 0.03f, depth - 0.2f, "5b4a35");
        foreach (var dx in Spread(width - 0.3f, 0.7f))
            foreach (var dz in Spread(depth - 0.3f, 0.75f))
                s.Cylinder(x + dx, Low + 0.37f, z + dz, 0.27f, 0.36f, Space.Hash((int)(dx * 31 + x * 7), (int)(dz * 17 + z * 5)) > 0.5f ? Leaf : DarkLeaf, 5, 0.4f);
    }

    /// <summary>Low walls that turn a dormitory into rooms for two.</summary>
    private static void Partitions(LowPoly s, int columns, int rows)
    {
        for (var row = 0; row < rows; row++)
            for (var i = 0; i <= columns; i += 2) s.Box((i - columns / 2f) * 2, Low, (row - (rows - 1) / 2f) * 4 - 0.2f, 0.14f, 0.75f, 2.7f, Green);
    }

    /// <summary>Floors of flats, each with its band of lit windows.</summary>
    private static void Storeys(LowPoly roof, float x, float z, float width, float depth, float y, int count)
    {
        for (var i = 0; i < count; i++, y += 2.6f)
        {
            roof.Box(x, y, z, width, 2.42f, depth, White).Box(x, y + 2.42f, z, width + 0.35f, 0.18f, depth + 0.35f, i == count - 1 ? Green : Orange);
            roof.At(new Vector3(x, 0, z)).Walls(width + 0.08f, depth + 0.08f, y + 0.85f, 0.85f, 0.2f, Glass, light: true).Origin();
            // Pillars that break the band into windows.
            foreach (var dx in Spread(width, 2.2f)) roof.Box(x + dx, y + 0.8f, z, 0.3f, 0.95f, depth + 0.14f, White);
            foreach (var dz in Spread(depth, 2.2f)) roof.Box(x, y + 0.8f, z + dz, width + 0.14f, 0.95f, 0.3f, White);
        }
    }

    private static void Terrace(LowPoly roof, float x, float y, float z) =>
        roof.Box(x, y, z, 1.9f, 0.45f, 1.2f, Wood).Cylinder(x - 0.45f, y + 0.45f, z, 0.5f, 0.9f, Leaf, 6, 0.4f).Cylinder(x + 0.45f, y + 0.45f, z, 0.42f, 0.7f, DarkLeaf, 6, 0.4f);

    /// <summary>A glass vault with cut corners: each ring is smaller than the previous one, and the ridge follows the long side.</summary>
    private static void Vault(LowPoly roof, float w, float d, float foot, float rise, int rings, float bar)
    {
        float halfW = w / 2 - 0.15f, halfD = d / 2 - 0.15f, small = Math.Min(halfW, halfD);
        Vector2[] RingAt(float a) => CutCorners(halfW - small * (1 - Mathf.Cos(a)), halfD - small * (1 - Mathf.Cos(a)), small * 0.42f * Mathf.Cos(a));
        for (var i = 0; i < rings; i++)
        {
            float a = Mathf.Pi / 2 * 0.86f * i / rings, b = Mathf.Pi / 2 * 0.86f * (i + 1) / rings;
            Vector2[] low = RingAt(a), high = RingAt(b);
            float y = foot + rise * Mathf.Sin(a), top = foot + rise * Mathf.Sin(b);
            roof.Glass().Loft(low, y, high, top, Glass).Glass(false);
            for (var j = 0; j < low.Length; j++) roof.Beam(new(low[j].X, y, low[j].Y), new(high[j].X, top, high[j].Y), bar, White);
            if (i < rings - 1) continue;
            roof.Slab(high, top, 0.14f, White).Box(0, top + 0.14f, 0, 1.2f, 0.25f, 0.9f, Orange);
        }
    }
}
