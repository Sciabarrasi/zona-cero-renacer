using Godot;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>
/// Body = floor, low walls and furniture. Roof = upper walls and roof, which can be hidden to look inside; null for
/// whatever has no inside.
/// </summary>
public sealed record BuildingShape(Mesh Body, Mesh? Roof);

public enum SpotKind { Bed, Seat, Work, Patient }

/// <summary>Way through a wall. Sides: 0 = +X, 1 = −X, 2 = +Z, 3 = −Z. The offset is along the wall, from its middle.</summary>
public readonly record struct Door(int Side, float Offset, bool Outside);

/// <summary>What a corridor finds on one of its sides.</summary>
public enum Link { None, Corridor, Room, Pipe }

/// <summary>Place inside a building for one person, in metres from its centre. Yaw in radians.</summary>
public readonly record struct Spot(Vector3 Position, float Yaw, bool Lying = false);

/// <summary>
/// Shape of each building. If there is a final model at res://models/&lt;id&gt;.glb (and &lt;id&gt;_roof.glb) it is used instead:
/// replacing the provisional art needs no code.
/// </summary>
public static partial class BuildingMeshes
{
    private const string White = "d9d6cb", Grey = "8d9491", Dark = "4b5455", Orange = "d9803b", Blue = "5b8fa8",
        Green = "6f9a4d", Yellow = "e0b43f", Rust = "9a5a3a", Glass = "a9cfc9", Earth = "77664e", Floor = "a39d8f",
        Teal = "3f9c8c", Wood = "8a6a48", Rock = "6c675f", Black = "23282a";

    /// <summary>Height at which the walls are cut when the roofs are hidden.</summary>
    private const float Cut = 1.0f, Low = 0.2f, High = 2.9f, Thick = 0.22f;

    /// <summary>Front door of whatever has not been placed yet.</summary>
    private static readonly Door[] FrontDoor = [new(2, 0, true)];

    private static readonly HashSet<string> Rooms =
        ["canteen", "housing", "greenhouse", "workshop", "factory", "infirmary", "airlock", "laboratory", "security_center", "depot", "purifier"];

    private static readonly Dictionary<string, BuildingShape> Cache = [];
    private static readonly Dictionary<string, Mesh> Ghosts = [];

    /// <summary>Whether it is walked into: it has walls with doors, and corridors open into it.</summary>
    public static bool IsRoom(BuildingDef def) => Rooms.Contains(def.Id) || AdvancedRooms.Contains(def.Id);

    public static BuildingShape For(BuildingDef def) => For(def, def.Width, def.Height, FrontDoor);

    public static BuildingShape For(BuildingDef def, int width, int height, IReadOnlyList<Door> doors)
    {
        var key = $"{def.Id} {width} {height} {(IsRoom(def) ? string.Join(' ', doors.Select(d => $"{d.Side}{d.Offset}{d.Outside}")) : "")}";
        if (Cache.TryGetValue(key, out var shape)) return shape;
        if (LoadModel(def.Id) is { } model) return Cache[key] = new BuildingShape(model, LoadModel(def.Id + "_roof"));
        LowPoly body = new(), roof = new();
        Generate(def, width, height, doors, body, roof);
        var top = roof.Build();
        return Cache[key] = new BuildingShape(body.Build(), top.GetSurfaceCount() > 0 ? top : null);
    }

    /// <summary>Everything in one piece, for the preview.</summary>
    public static Mesh Ghost(BuildingDef def, int width, int height)
    {
        var key = $"{def.Id} {width} {height}";
        if (Ghosts.TryGetValue(key, out var mesh)) return mesh;
        if (LoadModel(def.Id) is { } model) return Ghosts[key] = model;
        var all = new LowPoly();
        if (def.Corridor) Tunnel([Link.None, Link.None, Link.None, Link.None], all, all); else Generate(def, width, height, FrontDoor, all, all);
        if (def.Id == "wind_turbine")
        {
            TurbineHead(all.At(new Vector3(0, HubHeight, 0)));
            TurbineBlades(all.At(new Vector3(0, HubHeight, HubReach)));
        }
        return Ghosts[key] = all.Build();
    }

    /// <summary>Corridor piece. The sides go in the same order as those of the doors.</summary>
    public static BuildingShape Corridor(Link[] sides)
    {
        var key = "corridor " + string.Join(' ', sides);
        if (Cache.TryGetValue(key, out var shape)) return shape;
        LowPoly body = new(), roof = new();
        Tunnel(sides, body, roof);
        return Cache[key] = new BuildingShape(body.Build(), roof.Build());
    }

    /// <summary>With its entrance boarded up, so that it can be told from afar.</summary>
    public static BuildingShape ExhaustedMine(BuildingDef def)
    {
        if (Cache.TryGetValue("exhausted", out var shape)) return shape;
        LowPoly body = new(), roof = new();
        Generate(def, def.Width, def.Height, [], body, roof);
        foreach (var s in new[] { body, roof })
            s.Beam(new(-1.25f, 0.45f, 2.98f), new(1.25f, 0.95f, 2.98f), 0.26f, "a07c52").Beam(new(-1.25f, 1.05f, 3.0f), new(1.25f, 0.7f, 3.0f), 0.24f, Wood);
        roof.Beam(new(-1.25f, 1.9f, 2.98f), new(1.25f, 1.45f, 2.98f), 0.26f, "a07c52").Box(0, 1.2f, 3.16f, 0.8f, 0.55f, 0.06f, Yellow).Box(0, 1.42f, 3.2f, 0.55f, 0.1f, 0.03f, Black);
        return Cache["exhausted"] = new BuildingShape(body.Build(), roof.Build());
    }

    /// <summary>Height of the axis of a wind turbine.</summary>
    public const float HubHeight = 8.6f;
    /// <summary>From the tower to the blades.</summary>
    public const float HubReach = 0.75f;

    /// <summary>What turns to face the wind, and the blades, which turn on their own axis.</summary>
    public static (Mesh Head, Mesh Blades) Turbine()
    {
        if (_turbine is { } done) return done;
        LowPoly head = new(), blades = new();
        TurbineHead(head);
        TurbineBlades(blades);
        _turbine = (head.Build(), blades.Build());
        return _turbine.Value;
    }

    private static (Mesh, Mesh)? _turbine;

    private static void TurbineHead(LowPoly head) =>
        head.Box(0, -0.28f, -0.25f, 0.62f, 0.6f, 1.7f, White).Box(0, 0.32f, -0.55f, 0.4f, 0.12f, 0.7f, Orange).Box(0, 0.05f, -1.35f, 0.08f, 0.75f, 0.6f, Orange);

    private static void TurbineBlades(LowPoly blades)
    {
        blades.Cylinder(0, -0.22f, 0, 0.26f, 0.44f, Orange, 6);
        for (var i = 0; i < 3; i++)
        {
            var angle = Mathf.Tau * i / 3;
            Vector3 way = new(Mathf.Sin(angle), Mathf.Cos(angle), 0), side = new(way.Y, -way.X, 0);
            // Two crossed bars make a blade that is wide at its root and thin at its tip.
            blades.Beam(way * 0.15f, way * 3.5f, 0.13f, White).Beam(way * 0.3f + side * 0.16f, way * 2.6f, 0.13f, White).Beam(way * 3.0f, way * 3.52f, 0.15f, Orange);
        }
    }

    /// <summary>Where people stand, sit or lie in a building.</summary>
    public static IReadOnlyList<Spot> Spots(string id, SpotKind kind) => SpotTable.TryGetValue((id, kind), out var spots) || AdvancedSpots.TryGetValue((id, kind), out spots) ? spots : [];

    private static readonly Dictionary<(string, SpotKind), Spot[]> SpotTable = new()
    {
        [("shelter", SpotKind.Bed)] = [.. ShelterBunks().Take(10).Select(b => Lying(b.X, b.Z, b.Yaw))],
        [("shelter", SpotKind.Patient)] = [.. ShelterBunks().Skip(10).Select(b => Lying(b.X, b.Z, b.Yaw))],
        [("shelter", SpotKind.Seat)] = [.. Enumerable.Range(0, 5).Select(i => Mathf.Tau * i / 5)
            .Select(a => new Spot(new Vector3(Mathf.Sin(a) * 1.45f, Low, Mathf.Cos(a) * 1.45f), a + Mathf.Pi))],
        [("scrapyard", SpotKind.Work)] = [Standing(0.4f, 0.4f, 30)],
    };

    private static Spot Standing(float x, float z, float yawDegrees) => new(new Vector3(x, Low, z), Mathf.DegToRad(yawDegrees));

    /// <summary>The figure starts at its feet, which go at the end of the bed.</summary>
    private static Spot Lying(float x, float z, float yaw) =>
        new(new Vector3(x, 0.78f, z) + new Vector3(0, 0, 0.8f).Rotated(Vector3.Up, yaw), yaw, Lying: true);

    private static IEnumerable<(float X, float Z, float Yaw)> ShelterBunks() => Enumerable.Range(0, 12)
        .Select(i => Mathf.Tau * (i + 0.5f) / 12).Select(a => (Mathf.Sin(a) * 3.35f, Mathf.Cos(a) * 3.35f, a + Mathf.Pi));

    public static Mesh? LoadModel(string id)
    {
        var path = $"res://models/{id}.glb";
        if (!ResourceLoader.Exists(path)) return null;
        var scene = GD.Load<PackedScene>(path).Instantiate();
        var mesh = scene.FindChildren("*", nameof(MeshInstance3D)).OfType<MeshInstance3D>().FirstOrDefault()?.Mesh;
        scene.Free();
        return mesh;
    }

    /// <summary>
    /// One cell of a tunnel. Each piece ends exactly where the next one begins and with the same section, so that a row of
    /// them looks like a single tube. The outer corners are cut.
    /// </summary>
    private static void Tunnel(Link[] sides, LowPoly body, LowPoly roof)
    {
        const float half = 0.86f, thick = 0.12f, cut = 0.5f, low = 0.16f, sill = 0.72f, eaves = 1.8f, top = 2.02f;
        Vector2[] ways = [new(1, 0), new(-1, 0), new(0, 1), new(0, -1)];
        bool Open(int side) => sides[side] is Link.Corridor or Link.Room;
        // The corridor goes a little into the wall of the building, which has a doorway there.
        float Reach(int side) => sides[side] == Link.Room ? 1.32f : 1;

        // Corners in order around the cell: +X+Z, −X+Z, −X−Z, +X−Z.
        (int X, int Z)[] corners = [(0, 2), (1, 2), (1, 3), (0, 3)];
        var outline = new List<Vector2>();
        for (var i = 0; i < 4; i++)
        {
            var (sx, sz) = corners[i];
            Vector2 x = ways[sx], z = ways[sz], corner = (x + z) * half;
            if (Open(sx) || Open(sz)) { outline.Add(corner); continue; }
            Vector2 onX = corner - z * cut, onZ = corner - x * cut;
            outline.AddRange(i % 2 == 0 ? [onX, onZ] : new[] { onZ, onX });
            Wall(onX, onZ, (x + z).Normalized());
        }
        Vector2[] core = [.. outline];
        body.Slab(core, 0, low, Dark).Slab(Shrink(core, 0.8f), low, 0.015f, Floor);
        roof.Slab(core, top, 0.13f, White).Slab(Shrink(core, 0.62f), top + 0.13f, 0.09f, Orange);

        for (var side = 0; side < 4; side++)
        {
            var way = ways[side];
            var across = new Vector2(way.Y, way.X).Abs();
            if (Open(side))
            {
                float reach = Reach(side), length = reach - half, middle = (reach + half) / 2;
                Vector2 at = way * middle, size = way.Abs() * length;
                body.Box(at.X, 0, at.Y, size.X + across.X * half * 2, low, size.Y + across.Y * half * 2, Dark);
                body.Box(at.X, low, at.Y, size.X + across.X * half * 1.6f, 0.015f, size.Y + across.Y * half * 1.6f, Floor);
                roof.Box(at.X, top, at.Y, size.X + across.X * half * 2, 0.13f, size.Y + across.Y * half * 2, White);
                roof.Box(at.X, top + 0.13f, at.Y, size.X + across.X * half * 1.24f, 0.09f, size.Y + across.Y * half * 1.24f, Orange);
                // Only what the strip on top of the middle leaves uncovered.
                var gap = way * (half * 0.81f);
                roof.Box(gap.X, top + 0.13f, gap.Y, way.Abs().X * half * 0.38f + across.X * half * 1.24f, 0.09f, way.Abs().Y * half * 0.38f + across.Y * half * 1.24f, Orange);
                foreach (var hand in new[] { -1, 1 })
                    Wall(way * (half - (Open(Beside(side, hand)) ? thick : 0)) + across * hand * half, way * reach + across * hand * half, across * hand);
                continue;
            }
            Vector2 from = -across * half, to = across * half;
            if (!Open(Beside(side, -1))) from += across * cut;
            if (!Open(Beside(side, 1))) to -= across * cut;
            Wall(way * half + from, way * half + to, way);
            if (sides[side] != Link.Pipe) continue;
            // Something that is not walked into: only the pipes go through.
            var pipe = way * 1.15f;
            body.Box(pipe.X, 0.3f, pipe.Y, way.Abs().X * 0.7f + across.X * 0.16f, 0.16f, way.Abs().Y * 0.7f + across.Y * 0.16f, Blue);
        }

        // The side on the positive or negative end of a wall.
        static int Beside(int side, int hand) => side < 2 ? hand > 0 ? 2 : 3 : hand > 0 ? 0 : 1;
        static Vector2[] Shrink(Vector2[] points, float by) => [.. points.Select(p => p * by)];

        // Sill, window and eaves between two points of the outline, inwards from it.
        void Wall(Vector2 a, Vector2 b, Vector2 outwards)
        {
            var length = a.DistanceTo(b);
            if (length < 0.02f) return;
            var at = (a + b) / 2 - outwards * thick / 2;
            var yaw = Mathf.RadToDeg(Mathf.Atan2(outwards.X, outwards.Y));
            body.At(new Vector3(at.X, 0, at.Y), yaw).Box(0, low, 0, length, sill - low, thick, White).Origin();
            roof.At(new Vector3(at.X, 0, at.Y), yaw).Box(0, eaves, 0, length, top - eaves, thick, White).Glass().Box(0, sill, 0, length, eaves - sill, 0.04f, Glass).Glass(false).Origin();
        }
    }

    private const float DoorWidth = 1.3f, DoorHeight = 2.15f;

    /// <summary>Walls of a room, leaving out the doorways.</summary>
    private static void Walls(LowPoly s, float width, float depth, float y, float height, string color, IReadOnlyList<Door> doors, bool light = false)
    {
        for (var side = 0; side < 4; side++)
        {
            var alongX = side >= 2;
            var length = alongX ? width : depth - 2 * Thick;
            var at = ((alongX ? depth : width) - Thick) / 2 * (side % 2 == 0 ? 1 : -1);
            var from = -length / 2;
            foreach (var door in doors.Where(d => d.Side == side).OrderBy(d => d.Offset))
            {
                Piece(from, door.Offset - DoorWidth / 2);
                from = Math.Max(from, door.Offset + DoorWidth / 2);
            }
            Piece(from, length / 2);

            void Piece(float a, float b)
            {
                if (b - a < 0.01f) return;
                if (alongX) s.Box((a + b) / 2, y, at, b - a, height, Thick, color, light);
                else s.Box(at, y, (a + b) / 2, Thick, height, b - a, color, light);
            }
        }
    }

    /// <summary>Runs a drawing with the door at its origin and the outside towards +Z.</summary>
    private static void At(LowPoly s, float width, float depth, Door door, Action draw)
    {
        var (position, yaw) = door.Side switch
        {
            0 => (new Vector3(width / 2, 0, door.Offset), 90f),
            1 => (new Vector3(-width / 2, 0, door.Offset), -90f),
            2 => (new Vector3(door.Offset, 0, depth / 2), 0f),
            _ => (new Vector3(door.Offset, 0, -depth / 2), 180f),
        };
        s.At(position, yaw);
        draw();
        s.Origin();
    }

    /// <summary>Frame of each doorway and, if it leads outside, its two leaves, half open. The part above the cut goes with the roof.</summary>
    private static void Doors(LowPoly body, LowPoly roof, float width, float depth, IReadOnlyList<Door> doors, string frame)
    {
        const float jamb = 0.16f, inside = Thick / 2 + 0.1f;
        foreach (var door in doors)
        {
            var color = door.Outside ? frame : Grey;
            At(body, width, depth, door, () =>
            {
                body.Box(0, Low, -inside, DoorWidth + 0.1f, 0.035f, Thick + 0.3f, door.Outside ? Yellow : Grey);
                foreach (var x in new[] { -1, 1 })
                {
                    body.Box(x * (DoorWidth + jamb) / 2, Low, -inside, jamb, Cut - Low, Thick + 0.14f, color);
                    if (door.Outside) body.Box(x * 0.44f, Low, -inside, 0.4f, Cut - Low, 0.08f, Dark);
                }
                if (door.Outside) body.Box(0, 0, 0.18f, DoorWidth + 0.3f, 0.1f, 0.5f, Grey);
            });
            At(roof, width, depth, door, () =>
            {
                foreach (var x in new[] { -1, 1 })
                {
                    roof.Box(x * (DoorWidth + jamb) / 2, Cut, -inside, jamb, DoorHeight - Cut, Thick + 0.14f, color);
                    if (!door.Outside) continue;
                    roof.Box(x * 0.44f, Cut, -inside, 0.4f, DoorHeight - Cut, 0.08f, Dark).Box(x * 0.44f, 1.35f, -inside + 0.05f, 0.2f, 0.45f, 0.02f, Glass, light: true);
                }
                if (!door.Outside) return;
                roof.Box(0, DoorHeight, 0, DoorWidth + 2 * jamb + 0.2f, 0.16f, 0.75f, color).Box(0, DoorHeight - 0.09f, 0.1f, 0.5f, 0.09f, 0.16f, Glass, light: true);
            });
        }
    }

    /// <summary>Floor, cut walls with their doors and, in the roof, the rest of the walls with a lit window band and the ceiling.</summary>
    private static void Room(LowPoly body, LowPoly roof, float width, float depth, string wall, string top, IReadOnlyList<Door> doors, string frame = Orange)
    {
        body.Box(0, 0, 0, width, Low, depth, Dark).Box(0, Low, 0, width - 0.5f, 0.02f, depth - 0.5f, Floor);
        float w = width - 0.2f, d = depth - 0.2f;
        Walls(body, w, d, Low, Cut - Low, wall, doors);
        Walls(roof, w, d, Cut, DoorHeight - Cut, wall, doors);
        Walls(roof, w + 0.06f, d + 0.06f, 1.45f, 0.6f, Glass, doors, light: true);
        Walls(roof, w, d, DoorHeight, High - DoorHeight, wall, []);
        roof.Box(0, High, 0, width, 0.22f, depth, top);
        foreach (var x in new[] { -1, 1 })
            foreach (var z in new[] { -1, 1 })
            {
                body.Box(x * (width / 2 - 0.2f), Low, z * (depth / 2 - 0.2f), 0.4f, Cut - Low, 0.4f, Grey);
                roof.Box(x * (width / 2 - 0.2f), Cut, z * (depth / 2 - 0.2f), 0.4f, High - Cut, 0.4f, Grey);
            }
        Doors(body, roof, width, depth, doors, frame);
    }

    private static Vector2[] CutCorners(float halfWidth, float halfDepth, float cut) =>
    [
        new(halfWidth, halfDepth - cut), new(halfWidth - cut, halfDepth), new(-halfWidth + cut, halfDepth), new(-halfWidth, halfDepth - cut),
        new(-halfWidth, -halfDepth + cut), new(-halfWidth + cut, -halfDepth), new(halfWidth - cut, -halfDepth), new(halfWidth, -halfDepth + cut),
    ];

    /// <summary>How many repeated elements about that size fit, and where they go.</summary>
    private static IEnumerable<float> Spread(float length, float each)
    {
        var count = Math.Max(1, Mathf.RoundToInt(length / each));
        for (var i = 0; i < count; i++) yield return (i - (count - 1) / 2f) * length / count;
    }

    private static void Bed(LowPoly s, float x, float z, float yaw, string blanket)
    {
        s.At(new Vector3(x, 0, z), Mathf.RadToDeg(yaw)).Box(0, Low, 0, 1.0f, 0.4f, 2.0f, Wood).Box(0, 0.6f, 0.2f, 0.92f, 0.14f, 1.55f, blanket)
            .Box(0, 0.6f, -0.75f, 0.8f, 0.2f, 0.4f, White).Origin();
    }

    /// <summary>Centred on its footprint. One cell is 2 × 2 metres.</summary>
    private static void Generate(BuildingDef def, int width, int height, IReadOnlyList<Door> doors, LowPoly s, LowPoly roof)
    {
        float w = width * Space.Cell - 0.3f, d = height * Space.Cell - 0.3f;
        if (GenerateAdvanced(def.Id, w, d, doors, s, roof)) return;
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
            case "miner_post":
                // A shed for the tools, with its lamp, open towards a yard where the ore cart waits.
                s.Box(0, 0, 0, w, 0.12f, d, Earth).Box(-1.35f, 0.12f, 0, 2.9f, 0.1f, 3.4f, Wood);
                s.Box(-2.7f, 0.2f, 0, 0.16f, 2.2f, 3.3f, Wood).Box(-1.35f, 0.2f, -1.6f, 2.8f, 2.3f, 0.16f, Wood).Box(-1.35f, 0.2f, 1.6f, 2.8f, 1.0f, 0.16f, Wood);
                foreach (var z in new[] { -1.55f, 1.55f }) s.Box(0.02f, 0.2f, z, 0.2f, 2.35f, 0.2f, Dark);
                // Lockers, helmets on their pegs and picks against the wall.
                foreach (var z in new[] { -1.0f, -0.35f, 0.3f }) s.Box(-2.4f, 0.22f, z, 0.42f, 1.3f, 0.56f, Teal).Dome(-2.4f, 1.52f, z, 0.17f, Yellow, 7, 2);
                s.Box(-1.2f, 0.22f, 0.95f, 1.5f, 0.42f, 0.42f, Orange);
                foreach (var x in new[] { -1.6f, -1.1f, -0.6f }) s.Beam(new Vector3(x, 0.22f, -1.3f), new Vector3(x + 0.12f, 1.45f, -1.48f), 0.06f, "b08a5c").Beam(new Vector3(x - 0.18f, 1.36f, -1.44f), new Vector3(x + 0.4f, 1.44f, -1.44f), 0.07f, Grey);
                // Rails and cart.
                foreach (var z in new[] { -0.35f, 0.35f }) s.Box(1.6f, 0.16f, z, 2.6f, 0.08f, 0.08f, Grey);
                for (var i = 0; i < 5; i++) s.Box(0.55f + i * 0.53f, 0.12f, 0, 0.18f, 0.06f, 1.0f, Wood);
                foreach (var (x, z) in new[] { (1.25f, -0.38f), (2.05f, -0.38f), (1.25f, 0.38f), (2.05f, 0.38f) }) s.Box(x, 0.2f, z, 0.26f, 0.24f, 0.08f, Dark);
                s.Box(1.65f, 0.38f, 0, 1.3f, 0.55f, 0.8f, Rust).Cylinder(1.5f, 0.88f, 0.05f, 0.34f, 0.3f, "c9a06a", 6, 0.5f).Cylinder(1.95f, 0.88f, -0.08f, 0.27f, 0.22f, "e0bd84", 5, 0.5f);
                // The sign: a lamp on a pole that can be seen from the base.
                s.Cylinder(2.55f, 0.12f, -1.55f, 0.07f, 3.0f, Dark, 6).Box(2.55f, 3.05f, -1.55f, 0.34f, 0.34f, 0.34f, Glass, light: true).Box(2.55f, 3.39f, -1.55f, 0.46f, 0.07f, 0.46f, Yellow);
                roof.At(new Vector3(-1.35f, 2.5f, 0), 0, 0, -7).Box(0, 0, 0, 3.3f, 0.12f, 3.8f, Rust).Box(0, 0.12f, -1.0f, 3.3f, 0.06f, 0.3f, Orange).Box(0, 0.12f, 1.0f, 3.3f, 0.06f, 0.3f, Orange).Origin();
                roof.Box(0.05f, 2.05f, 0, 0.1f, 0.42f, 1.7f, Yellow).Box(0.11f, 2.13f, 0, 0.04f, 0.1f, 0.9f, Dark);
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
            case "distribution_station":
                // Half of it is a transformer and the other half a pressure pump, on the same slab.
                s.Box(0, 0, 0, w, 0.22f, d, Dark).Walls(w, d, 0.22f, 0.3f, 0.12f, Yellow);
                s.Box(-1.25f, 0.22f, -0.3f, 1.9f, 1.75f, 2.5f, Grey).Box(-1.25f, 1.97f, -0.3f, 2.0f, 0.12f, 2.6f, Dark);
                for (var i = -3; i <= 3; i++) s.Box(-2.32f, 0.5f, -0.3f + i * 0.34f, 0.26f, 1.2f, 0.12f, White);
                foreach (var z in new[] { -1.1f, -0.3f, 0.5f })
                {
                    for (var i = 0; i < 3; i++) s.Cylinder(-1.25f, 2.09f + i * 0.24f, z, 0.24f - i * 0.03f, 0.15f, Rust, 8);
                    s.Cylinder(-1.25f, 2.09f, z, 0.08f, 1.0f, White, 6).Beam(new(-1.25f, 3.05f, z), new(0.2f, 3.9f, -2.0f), 0.05f, Black);
                }
                s.Box(-1.25f, 0.8f, 0.98f, 0.9f, 0.6f, 0.05f, Yellow).Box(-1.25f, 0.95f, 1.02f, 0.14f, 0.34f, 0.02f, Black);
                // The mast that takes the cables away.
                s.Cylinder(0.2f, 0.22f, -2.0f, 0.13f, 4.3f, Grey, 6).Box(0.2f, 3.85f, -2.0f, 1.9f, 0.14f, 0.16f, Grey).Box(0.2f, 4.52f, -2.0f, 0.26f, 0.26f, 0.26f, Orange, light: true);
                s.Cylinder(1.35f, 0.22f, -0.75f, 0.82f, 1.7f, Blue, 12).Dome(1.35f, 1.92f, -0.75f, 0.82f, White, 12, 3, squash: 0.5f).Cylinder(1.35f, 0.95f, -0.75f, 0.86f, 0.16f, White, 12);
                s.Box(1.35f, 0.22f, 1.35f, 1.5f, 0.75f, 0.9f, Teal).Beam(new(1.35f, 0.62f, 0.95f), new(1.35f, 0.62f, -0.1f), 0.24f, Blue).Beam(new(0.65f, 0.55f, 1.35f), new(-2.3f, 0.55f, 1.9f), 0.2f, Blue);
                s.Cylinder(1.35f, 0.97f, 1.35f, 0.07f, 0.4f, Grey, 6).At(new Vector3(1.35f, 1.5f, 1.4f), 0, 90).Cylinder(0, 0, 0, 0.26f, 0.08f, White, 10).Cylinder(0, 0.08f, 0, 0.06f, 0.03f, Orange, 6).Origin();
                break;
            case "river_intake":
                // The pump house, with two pipes that go down into the river, which is always in front.
                s.Box(0, 0, 0, w, 0.22f, d, Dark).Box(-0.75f, 0.22f, -0.9f, 3.6f, 2.0f, 2.9f, White).Box(-0.75f, 2.22f, -0.9f, 3.9f, 0.16f, 3.2f, Blue);
                s.Box(-0.75f, 1.0f, 0.57f, 2.2f, 0.6f, 0.06f, Glass, light: true).Box(-1.9f, 2.38f, -1.5f, 0.9f, 0.5f, 0.9f, Grey);
                s.Cylinder(1.85f, 0.22f, -1.2f, 0.68f, 1.5f, Teal, 10).Cylinder(1.85f, 1.72f, -1.2f, 0.72f, 0.14f, White, 10);
                foreach (var x in new[] { -0.9f, 0.9f })
                {
                    s.Cylinder(x, 0.22f, 1.35f, 0.42f, 0.95f, Orange, 8).Beam(new(x, 0.75f, 1.35f), new(x, 0.75f, 0.4f), 0.26f, Blue);
                    s.Beam(new(x, 0.75f, 1.5f), new(x, 0.45f, 3.4f), 0.34f, Blue).Beam(new(x, 0.5f, 3.3f), new(x, -0.7f, 5.4f), 0.34f, Blue).Box(x, -0.75f, 5.4f, 0.75f, 0.7f, 0.75f, Grey);
                }
                s.Box(0, 0.05f, 3.6f, 2.7f, 0.12f, 1.6f, Wood);
                foreach (var x in new[] { -1.25f, 1.25f }) s.Cylinder(x, -0.9f, 4.2f, 0.1f, 1.9f, Wood, 5).Box(x, 0.8f, 3.5f, 0.07f, 0.07f, 1.7f, Yellow);
                break;
            case "purifier":
                Room(s, roof, w, d, White, Blue, doors, Teal);
                // Settling basins on the roof and the drop that says what it is for.
                foreach (var x in Spread(w - 1.4f, 3.6f)) roof.Cylinder(x, High + 0.2f, -d / 4, 1.35f, 0.85f, Teal, 12).Cylinder(x, High + 0.98f, -d / 4, 1.15f, 0.09f, "9fd6ef", 12).Beam(new(x, High + 0.5f, -d / 4 + 1.2f), new(x, High + 0.5f, d / 4), 0.22f, Grey);
                roof.Box(0, High + 0.38f, d / 4, w - 1.6f, 0.24f, 0.24f, Grey).Cylinder(w / 2 - 1.2f, High + 0.2f, d / 4 + 0.5f, 0.3f, 1.8f, White, 8).Cylinder(w / 2 - 1.2f, High + 1.6f, d / 4 + 0.5f, 0.34f, 0.2f, Orange, 8);
                break;
            case "bridge":
                // From bank to bank along Z. It rests on both of them.
                {
                    var length = height * Space.Cell + 1.2f;
                    s.Box(0, -0.16f, 0, 3.0f, 0.18f, length, "6e5438");
                    for (var i = 0; i < (int)(length / 0.5f); i++) s.Box(0, 0.02f, (i + 0.5f) * 0.5f - length / 2, 3.1f, 0.035f, 0.44f, i % 3 == 0 ? "9a7650" : i % 3 == 1 ? Wood : "7d603f");
                    foreach (var x in new[] { -1.45f, 1.45f })
                    {
                        s.Box(x, -0.3f, 0, 0.2f, 0.28f, length, Grey).Box(x, 0.95f, 0, 0.1f, 0.1f, length, Orange).Box(x, 0.5f, 0, 0.06f, 0.06f, length, Grey);
                        foreach (var z in Spread(length, 2)) s.Box(x, 0, z, 0.12f, 1.0f, 0.12f, Dark);
                        foreach (var z in Spread(Math.Max(1, length - 3), 4)) s.Cylinder(x, -1.2f, z, 0.17f, 1.1f, Dark, 6);
                    }
                }
                break;
            case "water_tank":
                s.Box(0, 0, 0, w, 0.25f, d, Dark).Cylinder(0, 0.25f, 0, 1.65f, 3.0f, Blue, 14).Cylinder(0, 1.2f, 0, 1.7f, 0.22f, White, 14).Cylinder(0, 2.4f, 0, 1.7f, 0.22f, White, 14);
                s.Dome(0, 3.25f, 0, 1.65f, White, 14, 3, squash: 0.45f).Box(1.45f, 0.25f, 1.0f, 0.5f, 0.9f, 0.5f, Grey).Box(0, 0.6f, 1.66f, 0.5f, 2.2f, 0.1f, Glass, light: true);
                break;
            case "greenhouse":
                s.Box(0, 0, 0, w, Low, d, White).Box(0, Low, 0, w - 0.5f, 0.02f, d - 0.5f, Floor);
                Walls(s, w - 0.2f, d - 0.2f, Low, Cut - Low, White, doors);
                roof.Glass();
                Walls(roof, w - 0.3f, d - 0.3f, Cut, DoorHeight - Cut, Glass, doors);
                roof.Glass(false);
                Walls(roof, w - 0.16f, d - 0.16f, DoorHeight, 0.2f, White, []);
                Doors(s, roof, w, d, doors, Orange);
                Vault(roof, w, d, DoorHeight + 0.2f, 2.6f, 5, 0.1f);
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
            case "wind_turbine":
                s.Box(0, 0, 0, w, 0.2f, d, Dark).Cylinder(0, 0.2f, 0, 0.95f, 0.35f, Grey, 10, 0.8f).Cylinder(0, 0.5f, 0, 0.42f, HubHeight - 0.75f, White, 10, 0.5f).Cylinder(0, 3.4f, 0, 0.35f, 0.4f, Orange, 10, 0.95f);
                s.Box(1.25f, 0.2f, 1.2f, 0.7f, 1.0f, 0.6f, Grey).Box(1.25f, 0.7f, 1.51f, 0.4f, 0.3f, 0.03f, Glass, light: true).Box(0.8f, 0.25f, 0.7f, 0.9f, 0.12f, 0.12f, Black).Box(0, 0.5f, 0.42f, 0.4f, 0.9f, 0.1f, Dark);
                break;
            case "energy_collector":
                // Four accumulators around a mast; the gauge of the front is drawn apart, because it moves.
                s.Box(0, 0, 0, w, 0.22f, d, Dark).Box(0, 0.22f, 0, 3.3f, 0.14f, 3.3f, Grey);
                foreach (var (x, z) in Quarters(0.88f))
                    s.Cylinder(x, 0.36f, z, 0.66f, 1.9f, White, 10).Cylinder(x, 0.6f, z, 0.69f, 0.22f, Yellow, 10).Cylinder(x, 1.75f, z, 0.69f, 0.22f, Yellow, 10).Cylinder(x, 2.26f, z, 0.4f, 0.22f, Dark, 8).Beam(new(x, 2.4f, z), new(0, 2.95f, 0), 0.09f, Orange);
                s.Cylinder(0, 0.36f, 0, 0.24f, 2.5f, Dark, 8).Cylinder(0, 2.8f, 0, 0.42f, 0.3f, Orange, 8);
                s.Box(0, 0.36f, 1.62f, 0.62f, 1.75f, 0.2f, Black);
                break;
            case "scrapyard":
                s.Box(0, 0, 0, w, 0.2f, d, Earth).Box(-2.1f, 0.2f, -2.1f, 2.9f, 2.4f, 2.9f, Rust).Box(-2.1f, 2.6f, -2.1f, 3.2f, 0.2f, 3.2f, Dark).Box(-2.1f, 1.2f, -0.62f, 1.6f, 0.6f, 0.06f, Glass, light: true);
                s.At(new Vector3(2.0f, 0.2f, 1.6f), 25).Box(0, 0, 0, 2.0f, 1.0f, 1.5f, Grey).At(new Vector3(1.5f, 1.1f, 1.9f), 60, 12).Box(0, 0, 0, 1.6f, 0.6f, 0.9f, Rust);
                s.At(new Vector3(-1.6f, 0.2f, 2.2f), -15).Box(0, 0, 0, 1.5f, 0.8f, 1.2f, Dark).At(new Vector3(-2.8f, 0.2f, 1.2f), 40, 0, 10).Box(0, 0, 0, 1.0f, 0.6f, 0.9f, Blue).Origin();
                s.Cylinder(2.6f, 0.2f, -2.6f, 0.2f, 5.2f, Yellow, 6).At(new Vector3(1.1f, 5.3f, -1.4f), 38).Box(0, 0, 0, 4.6f, 0.24f, 0.24f, Yellow).Origin();
                s.Box(-0.5f, 3.4f, -0.1f, 0.07f, 1.9f, 0.07f, Dark).Cylinder(-0.5f, 3.1f, -0.1f, 0.45f, 0.3f, Dark, 8);
                break;
            case "workshop":
                Room(s, roof, w, d, White, Dark, doors);
                foreach (var x in Spread(w - 0.6f, 2.5f)) roof.At(new Vector3(x, High + 0.2f, 0), 90).Roof(0, 0, 0, d - 0.9f, 1.1f, 2.4f, Orange).Origin();
                roof.Cylinder(w / 2 - 1.3f, High, -d / 2 + 1.3f, 0.35f, 3.0f, Grey, 8);
                break;
            case "factory":
                Room(s, roof, w, d, Grey, Dark, doors);
                foreach (var x in Spread(w - 1.6f, 3)) roof.Box(x, High + 0.2f, 0.7f, 1.9f, 0.5f, d - 3.2f, Glass, light: true).Box(x, High + 0.7f, 0.7f, 2.1f, 0.12f, d - 3.0f, Orange);
                roof.Cylinder(-w / 2 + 1.4f, High, -d / 2 + 1.2f, 0.55f, 3.6f, White, 10, 0.8f).Cylinder(-w / 2 + 1.4f, High + 2.6f, -d / 2 + 1.2f, 0.52f, 0.5f, Orange, 10).Cylinder(-w / 2 + 3.0f, High, -d / 2 + 1.2f, 0.45f, 2.6f, White, 10, 0.8f);
                break;
            case "canteen":
                Room(s, roof, w, d, "e2d3b4", Rust, doors);
                roof.Roof(0, High + 0.2f, 0, w - 0.4f, 1.7f, d - 0.4f, Orange).Cylinder(w / 2 - 2.2f, High, -d / 2 + 2.4f, 0.32f, 2.3f, Grey, 7);
                break;
            case "housing":
                Room(s, roof, w, d, White, Green, doors);
                {
                    float upW = w - 3, upD = d - 3.6f;
                    roof.Box(0, High + 0.2f, -0.6f, upW, 1.9f, upD, White).Box(0, High + 2.1f, -0.6f, upW + 0.3f, 0.2f, upD + 0.3f, Green);
                    roof.At(new Vector3(0, 0, -0.6f)).Walls(upW + 0.06f, upD + 0.06f, High + 0.9f, 0.6f, 0.2f, Glass, light: true).Origin();
                }
                foreach (var x in new[] { -w / 2 + 1.4f, w / 2 - 1.4f }) roof.Box(x, High + 0.2f, d / 2 - 1.2f, 1.6f, 0.4f, 1.0f, Wood).Cylinder(x, High + 0.6f, d / 2 - 1.2f, 0.45f, 0.7f, "7da648", 6, 0.4f);
                break;
            case "infirmary":
                Room(s, roof, w, d, White, White, doors);
                roof.Box(0, High + 0.22f, 0, 2.6f, 0.12f, 0.85f, Teal).Box(0, High + 0.22f, 0, 0.85f, 0.13f, 2.6f, Teal);
                foreach (var door in doors.Where(x => x.Outside))
                    At(roof, w, d, door, () => roof.Box(0, 2.62f, 0.02f, 0.7f, 0.22f, 0.1f, Teal).Box(0, 2.38f, 0.02f, 0.22f, 0.7f, 0.11f, Teal));
                break;
            case "supply_crate":
                // It arrives hanging from a helicopter.
                s.Closed().Box(0, 0, 0, 3.0f, 0.18f, 2.6f, Wood).Box(0, 0.18f, 0, 2.8f, 0.06f, 2.4f, Dark).Walls(2.9f, 2.5f, 0.18f, 1.75f, 0.16f, "66704e");
                foreach (var x in new[] { -1.0f, 1.0f }) s.Box(x, 0.18f, 1.27f, 0.22f, 1.75f, 0.06f, Dark).Box(x, 0.18f, -1.27f, 0.22f, 1.75f, 0.06f, Dark);
                s.Box(0, 0.65f, 1.27f, 1.1f, 0.75f, 0.05f, White).Box(0, 0.92f, 1.3f, 0.75f, 0.2f, 0.04f, Orange).Box(-1.47f, 0.9f, 0, 0.08f, 0.2f, 0.9f, Orange).Box(1.47f, 0.9f, 0, 0.08f, 0.2f, 0.9f, Orange);
                roof.Box(0, 1.93f, 0, 3.06f, 0.24f, 2.66f, "59633f").Box(-1.0f, 2.17f, 0, 0.24f, 0.05f, 2.7f, Dark).Box(1.0f, 2.17f, 0, 0.24f, 0.05f, 2.7f, Dark).Box(0, 2.17f, 0, 0.5f, 0.16f, 0.5f, Grey);
                break;
            case "airlock":
                // Just the chamber: a decontamination arch over the grille, and suits on the walls without doors.
                Room(s, roof, w, d, White, Orange, doors, Yellow);
                s.Cylinder(0, Low, 0, 0.72f, 0.045f, Yellow, 16).Cylinder(0, Low, 0, 0.6f, 0.06f, Dark, 16);
                for (var i = -2; i <= 2; i++) s.Box(i * 0.2f, Low + 0.06f, 0, 0.05f, 0.015f, 0.9f, Grey);
                for (var side = 0; side < 4; side++)
                    if (!doors.Any(x => x.Side == side))
                        At(s, w, d, new Door(side, 0, false), () =>
                        {
                            s.Box(0, 0.45f, -0.6f, 1.9f, 0.07f, 0.36f, Wood).Box(-0.8f, Low, -0.6f, 0.08f, 0.26f, 0.3f, Dark).Box(0.8f, Low, -0.6f, 0.08f, 0.26f, 0.3f, Dark);
                            foreach (var x in new[] { -0.6f, 0f, 0.6f }) s.Box(x, 0.6f, -0.45f, 0.34f, 0.62f, 0.14f, Orange).Box(x, 1.22f, -0.45f, 0.24f, 0.2f, 0.16f, White);
                        });
                foreach (var door in doors.Where(x => x.Outside))
                    At(roof, w, d, door, () => roof.Box(0, DoorHeight + 0.16f, 0.05f, 1.9f, 0.4f, 0.55f, Yellow).Box(0, DoorHeight + 0.24f, 0.34f, 0.7f, 0.2f, 0.03f, Glass, light: true));
                roof.Cylinder(0, High + 0.22f, 0, 0.75f, 0.3f, Grey, 10).Cylinder(0, High + 0.52f, 0, 0.5f, 0.18f, Orange, 10);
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
                Room(s, roof, w, d, "aab2a8", Dark, doors);
                {
                    // Watchtower and searchlight.
                    float x = -w / 2 + 2.3f, z = -d / 2 + 2.0f;
                    roof.Box(x, High + 0.2f, z, 2.4f, 2.2f, 2.4f, "aab2a8").Box(x, High + 2.4f, z, 3.0f, 0.2f, 3.0f, Orange);
                    roof.Box(x, High + 1.1f, z + 1.24f, 1.7f, 0.7f, 0.06f, Glass, light: true).Box(x + 1.24f, High + 1.1f, z, 0.06f, 0.7f, 1.7f, Glass, light: true);
                }
                roof.Cylinder(w / 2 - 1.7f, High + 0.2f, d / 2 - 1.8f, 0.07f, 3.4f, Dark, 5).Box(w / 2 - 1.7f, High + 3.5f, d / 2 - 1.8f, 0.6f, 0.35f, 0.35f, Glass, light: true);
                break;
            case "laboratory":
                Room(s, roof, w, d, White, Teal, doors);
                roof.Dome(w / 2 - 2.7f, High + 0.2f, -0.8f, 1.7f, White, 12, 3, squash: 0.7f);
                roof.Cylinder(-w / 2 + 1.7f, High + 0.2f, d / 2 - 1.8f, 0.4f, 1.6f, Grey, 8).Cylinder(-w / 2 + 2.8f, High + 0.2f, d / 2 - 1.8f, 0.4f, 1.2f, Grey, 8).Box(-w / 2 + 2.2f, High + 0.2f, -d / 2 + 1.8f, 1.6f, 0.7f, 1.3f, Blue);
                break;
            case "landing_pad":
                s.Box(0, 0, 0, w, 0.3f, d, "5a6062").Cylinder(0, 0.3f, 0, 4.3f, 0.05f, White, 28).Cylinder(0, 0.31f, 0, 3.95f, 0.05f, "4b5455", 28);
                s.Box(-1.15f, 0.36f, 0, 0.55f, 0.03f, 3.2f, White).Box(1.15f, 0.36f, 0, 0.55f, 0.03f, 3.2f, White).Box(0, 0.36f, 0, 1.8f, 0.03f, 0.55f, White);
                foreach (var (x, z) in Quarters(4.45f)) s.Cylinder(x, 0.3f, z, 0.2f, 0.4f, Yellow, 7).Cylinder(x, 0.7f, z, 0.17f, 0.16f, Orange, 7, 0.6f, light: true);
                s.Cylinder(-4.4f, 0.3f, 0, 0.06f, 2.6f, Grey, 5).At(new Vector3(-4.0f, 2.7f, 0), 0, 0, -90).Cylinder(0, -0.4f, 0, 0.3f, 1.3f, Orange, 7, 0.45f).Origin();
                break;
            case "depot":
                Room(s, roof, w, d, Blue, Orange, doors);
                // The doors may be in the middle of any side, so the shelves are in the corners.
                foreach (var (x, z) in Quarters(1.6f)) s.Box(x, Low, z, 1.2f, x < 0 ? 1.0f : 0.75f, 1.1f, x * z > 0 ? Yellow : "c9a06a").Box(x, x < 0 ? 1.2f : 0.95f, z, 0.7f, 0.3f, 0.7f, x * z > 0 ? Grey : "efd9b4");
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
