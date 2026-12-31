using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Game.Ui;

namespace ZonaCero.Game.World;

/// <summary>Where a cinematic puts someone. Yaw in radians.</summary>
public readonly record struct Pose(Vector3 Position, float Yaw, bool Moving, bool Climbing = false);

/// <summary>
/// Decides where each colonist is seen and what they are doing, smoothing their movement between ticks. Whoever is indoors
/// is seen only with the roofs hidden, and whoever is inside a mine, never.
/// </summary>
public sealed partial class ColonistsView : Node3D
{
    private sealed class Walker
    {
        public Vector3 Position;
        public float Yaw;
        public float Step;
        /// <summary>Seconds of their own clock, which stops with the game. Each one starts at a different time.</summary>
        public float Clock;
        public Posture Posture;
        /// <summary>Last place where they were drawn.</summary>
        public Vector3 Drawn;
        public bool Seen;
        public Prop Tool;
        /// <summary>Beside a building, on the outside.</summary>
        public bool Beside;
        /// <summary>Place taken around a building that is being built or repaired.</summary>
        public (int Building, int Index)? Side;
        /// <summary>Bed, seat or work place taken inside a building.</summary>
        public (int Building, SpotKind Kind, int Piece, int Index)? Spot;
    }

    private readonly Dictionary<int, Walker> _walkers = [];
    private GameState _state = null!;
    private Figures _figures = null!;
    private MultiMesh _blankets = null!;
    private MeshInstance3D _ring = null!;

    private const float Size = 1.05f, IndoorSpeed = 5;
    /// <summary>Farther from the camera than this, the particles of the tools would not be seen.</summary>
    private const float EffectsReach = 85;

    /// <summary>How fast they move their arms: nothing while the game is paused.</summary>
    public float Pace { get; set; } = 1;
    public int SelectedId { get; set; } = -1;
    public bool ShowIndoors { get; set; }
    /// <summary>Building whose inside is being furnished, or -1.</summary>
    public int EditedId { get; set; } = -1;
    /// <summary>While a cinematic is on, it decides where everyone is. A null pose hides that person.</summary>
    public Func<Colonist, Pose?>? Stage { get; set; }

    /// <summary>Two at the same site stand side by side.</summary>
    public static Vector3 Aside(Colonist c) => new((c.Id % 3 - 1) * 0.45f, 0, (c.Id / 3 % 3 - 1) * 0.45f);

    public void Setup(GameState state)
    {
        _state = state;
        _figures = new Figures();
        AddChild(_figures);

        _blankets = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = 32, VisibleInstanceCount = 0,
            Mesh = new LowPoly().Box(0, 0, 0, 0.95f, 0.1f, 2.1f, "7b5b44").Box(0, 0.1f, -0.8f, 0.6f, 0.1f, 0.35f, "d9d3c3").Build(),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _blankets });

        _ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.6f, OuterRadius = 0.72f, Rings = 24, RingSegments = 4 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("ffe28a"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            Visible = false,
        };
        AddChild(_ring);
    }

    public override void _Process(double delta)
    {
        var blankets = 0;
        var time = (float)delta * Pace;
        var camera = GetViewport().GetCamera3D()?.GlobalPosition ?? Vector3.Zero;
        // Smooth from one posture to the next, but quick enough for a hammer.
        var blend = 1 - Mathf.Exp(-(float)delta * 16);
        _ring.Visible = false;
        foreach (var c in _state.Colonists)
        {
            var target = Space.ToWorld(c.X, c.Y);
            if (!_walkers.TryGetValue(c.Id, out var w)) _walkers[c.Id] = w = new Walker { Position = target, Drawn = target, Clock = Space.Hash(c.Id, 23) * 60 };
            if (Stage is not null)
            {
                if (Stage(c) is not { } pose) continue;
                w.Yaw = pose.Climbing ? pose.Yaw : Mathf.LerpAngle(w.Yaw, pose.Yaw, 1 - Mathf.Exp(-(float)delta * 9));
                if (pose.Moving) w.Step += (float)delta * 9;
                // The game is stopped during a cinematic, but not its people.
                w.Clock += (float)delta;
                var staged = pose.Climbing ? Motions.Climb(w.Step) : pose.Moving ? Motions.Walk(c, w.Step, false).Posture : Motions.Idle(w.Clock).Posture;
                w.Posture = Posture.Lerp(w.Posture, staged, blend);
                _figures.Add(new Transform3D(new Basis(Vector3.Up, w.Yaw).Scaled(Vector3.One * Size), pose.Position), w.Posture, SuitColor(c));
                w.Position = pose.Position - Aside(c);
                continue;
            }
            var place = PlaceOf(c, w);

            var before = w.Position;
            // Reaches the simulated position in about a tick, however long the frame takes.
            w.Position = place is { } p
                ? w.Position.MoveToward(p.Position, (float)delta * IndoorSpeed)
                : w.Position.Lerp(target, 1 - Mathf.Exp(-(float)delta * 14));
            var moved = w.Position - before;
            var settled = place is { } q && w.Position.DistanceSquaredTo(q.Position) < 0.01f;
            var walking = !settled && moved.LengthSquared() > 1e-6f;
            w.Clock += time;
            w.Step += moved.Length() * 3.2f;
            w.Seen = IsVisible(c, w);
            if (!w.Seen) continue;

            var lying = settled && place!.Value.Lying;
            var motion = walking ? Motions.Walk(c, w.Step, _state.Alarm != AlarmLevel.None) : lying ? default : Doing(c, w);
            if (walking) w.Yaw = Mathf.LerpAngle(w.Yaw, Mathf.Atan2(moved.X, moved.Z), 1 - Mathf.Exp(-(float)delta * 12));
            else if (settled || motion.Yaw is not null) w.Yaw = Mathf.LerpAngle(w.Yaw, settled ? place!.Value.Yaw : motion.Yaw!.Value, 1 - Mathf.Exp(-(float)delta * 8));
            w.Posture = Posture.Lerp(w.Posture, motion.Posture, blend);
            w.Tool = motion.Right;
            var basis = Basis.FromEuler(new Vector3(lying ? -Mathf.Pi / 2 : 0, w.Yaw, 0)).Scaled(Vector3.One * Size);
            if (settled && blankets < _blankets.InstanceCount && BlanketOf(c) is { } blanket)
                _blankets.SetInstanceTransform(blankets++, new Transform3D(Basis.Identity, blanket));
            var wanted = w.Position + (place is not null ? Vector3.Zero : Aside(c)) + motion.Offset;
            // The steps around the place of work begin where they stopped walking.
            w.Drawn = walking || settled || w.Drawn.DistanceSquaredTo(wanted) > 4 ? w.Drawn.Lerp(wanted, 1 - Mathf.Exp(-(float)delta * 30)) : w.Drawn.MoveToward(wanted, (float)delta * 1.6f);
            var hand = _figures.Add(new Transform3D(basis, w.Drawn), w.Posture, SuitColor(c), motion.Right, motion.Left, motion.Chest, motion.Back);
            if (motion.Effect != Effect.None && camera.DistanceSquaredTo(w.Drawn) < EffectsReach * EffectsReach) Motions.Emit(_figures, motion.Effect, hand, motion.Reach, w.Clock, w.Drawn.Y);
            if (c.Id != SelectedId) continue;
            _ring.Visible = true;
            _ring.Position = w.Drawn with { Y = w.Drawn.Y + 0.12f };
        }
        _figures.Flush();
        _blankets.VisibleInstanceCount = blankets;
        if (_walkers.Count <= _state.Colonists.Count) return;
        var alive = _state.Colonists.Select(c => c.Id).ToHashSet();
        foreach (var id in _walkers.Keys.Where(id => !alive.Contains(id)).ToList()) _walkers.Remove(id);
    }

    /// <summary>Where someone is seen, where they look and what they have in their hand. Null = nobody can see them.</summary>
    public (Vector3 Position, Vector3 Looking, Prop Tool)? Look(int id) =>
        _walkers.TryGetValue(id, out var w) && w.Seen ? (w.Drawn, new Vector3(Mathf.Sin(w.Yaw), 0, Mathf.Cos(w.Yaw)), w.Tool) : null;

    /// <summary>What whoever is not walking looks like.</summary>
    private Motion Doing(Colonist c, Walker w)
    {
        if (c.Arrived)
            switch (c.Job)
            {
                case JobType.Eat: return Motions.Eat(w.Clock, onGround: w.Spot is null);
                case JobType.Rest when !c.Tired && c.OutOfOxygen: return Motions.Refill(w.Clock);
                case JobType.Shelter: return Motions.Shelter(w.Clock, _state.Alarm == AlarmLevel.Red);
                case JobType.Build or JobType.Repair or JobType.Clean or JobType.Unearth or JobType.Measure or JobType.Operate or JobType.Treat:
                    return Motions.Work(_state, c, w.Clock, w.Spot is { Piece: >= 0 } spot ? _state.BuildingById(spot.Building)?.Furniture.Find(f => f.Id == spot.Piece)?.Def.Id : null);
            }
        return Motions.Idle(w.Clock) with { Back = Motions.OnDuty(c) ? Prop.SlungRifle : Prop.None };
    }

    /// <summary>Visible colonist closest to a point, within a small radius.</summary>
    public Colonist? At(Vector3 point)
    {
        Colonist? best = null;
        var bestDistance = 1.3f;
        foreach (var c in _state.Colonists)
        {
            if (!_walkers.TryGetValue(c.Id, out var w) || !IsVisible(c, w)) continue;
            var distance = w.Drawn.DistanceTo(point);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = c;
        }
        return best;
    }

    private bool IsVisible(Colonist c, Walker w)
    {
        var building = _state.BuildingAt(ColonistSystem.CellOf(_state, c));
        if (w.Beside) return true;
        if (building is { Def.Mine: true }) return false;
        if (ShowIndoors) return true;
        return building is not { Def.Seals: true, Completed: true } || building.Def.Corridor || building.Def.Id is "greenhouse" or "biosphere"
            || building.Id == EditedId || !BuildingMeshes.IsRoom(building.Def) && BuildingMeshes.For(building.Def).Roof is null;
    }

    /// <summary>Exact place of whoever is settled inside a building. Null = the simulated position is good enough.</summary>
    private Spot? PlaceOf(Colonist c, Walker w)
    {
        w.Beside = false;
        if (c.Job is JobType.Build or JobType.Repair && _state.BuildingById(c.Target) is { } site && _state.BuildingAt(ColonistSystem.CellOf(_state, c)) == site)
        {
            w.Spot = null;
            return BesideOf(site, c, w);
        }
        // Whoever eats or rests by the crate does it next to it, not in it.
        if (c.Arrived && c.Job != JobType.Shelter && BlanketOf(c) is null
            && _state.BuildingAt(ColonistSystem.CellOf(_state, c)) is { Def.Id: "supply_crate" } crate)
        {
            w.Spot = null;
            return BesideOf(crate, c, w);
        }
        w.Side = null;
        if (c.Arrived && c.Job is JobType.None or JobType.Wander
            && _state.BuildingAt(ColonistSystem.CellOf(_state, c)) is { Def.Id: "shelter" } shelter) // Only in games from before 0.4.
        {
            // Whoever has nothing to do stands around the table, not on it.
            w.Spot = null;
            var angle = Mathf.Tau * Space.Hash(c.Id, 7);
            return new Spot(BuildingsView.Center(shelter) + new Vector3(Mathf.Sin(angle) * 2.05f, 0.2f, Mathf.Cos(angle) * 2.05f), angle + Mathf.Pi);
        }
        if (!c.Arrived || c.Job is JobType.None or JobType.Wander or JobType.Build or JobType.Clean or JobType.Unearth or JobType.Measure or JobType.Repair or JobType.Haul or JobType.Shelter)
        {
            w.Spot = null;
            return null;
        }
        if (c.Job == JobType.Treat)
        {
            w.Spot = null;
            // At the bedside.
            return _walkers.TryGetValue(c.Target, out var patient)
                ? new Spot(patient.Position with { Y = 0.2f } + new Vector3(0.85f, 0, -0.6f), -Mathf.Pi / 2) : null;
        }
        // On a blanket. To refill the suit they stay on their feet.
        if (BlanketOf(c) is { } blanket)
        {
            w.Spot = null;
            return new Spot(blanket + new Vector3(0, 0.24f, 0.8f), 0, Lying: true);
        }
        if (_state.BuildingById(c.Target) is not { } building) { w.Spot = null; return null; }

        var kind = c.Job switch
        {
            JobType.Rest => HealthSystem.IsPatient(_state, c) && building.Patients > 0 ? SpotKind.Patient : SpotKind.Bed,
            JobType.Eat => SpotKind.Seat,
            _ => SpotKind.Work,
        };
        // The spots of the building itself, if it has any, and those of each of its pieces.
        if (w.Spot is not { } taken || taken.Building != building.Id || taken.Kind != kind || !IsStillGood(building, c, taken))
        {
            w.Spot = null;
            foreach (var free in Candidates(building, c, kind))
            {
                w.Spot ??= free; // Better on top of someone than nowhere.
                if (_walkers.Values.Any(o => o != w && o.Spot == free)) continue;
                w.Spot = free;
                break;
            }
            if (w.Spot is null) return null;
            taken = w.Spot.Value;
        }
        if (taken.Piece < 0)
        {
            var own = BuildingMeshes.Spots(building.Def.Id, kind)[taken.Index];
            var yaw = FurnitureView.YawOf(building.Turn);
            return own with { Position = BuildingsView.Center(building) + own.Position.Rotated(Vector3.Up, yaw), Yaw = own.Yaw + yaw };
        }
        var piece = building.Furniture.Find(f => f.Id == taken.Piece)!;
        var place = FurnitureView.PlaceOf(building, piece);
        var spot = FurnitureMeshes.Spots(piece.Def, kind).ElementAt(taken.Index);
        return spot with { Position = place * spot.Position, Yaw = spot.Yaw + FurnitureView.YawOf(piece.Turn) };
    }

    /// <summary>
    /// Whoever builds or repairs something does it from its edge, not from inside its walls, and each one from a different
    /// place: they keep theirs until they finish, and whoever joins takes the free one that is farthest from the rest.
    /// Only when it is surrounded, or there is no room left around it, do they go in.
    /// </summary>
    private Spot BesideOf(Building b, Colonist c, Walker w)
    {
        var (around, inside) = PlacesAround(b);
        if (w.Side is not { } mine || mine.Building != b.Id || !IsFree(mine.Index))
        {
            var others = _walkers.Values.Where(o => o != w && o.Side is not null).Select(o => PlaceAt(o.Side!.Value)).OfType<Vector3>().ToList();
            float Room(int index) => others.Count == 0 ? 0 : others.Min(o => o.DistanceTo(At(index).Position));
            var first = c.Id * 5;
            var free = Enumerable.Range(0, around.Count).Select(i => (i + first) % around.Count).Where(IsFree).ToList();
            var best = free.Count == 0 ? -1 : free.MaxBy(Room);
            if (best < 0 || others.Count > 0 && Room(best) < Elbow) best = Enumerable.Range(around.Count, inside.Count).MaxBy(Room);
            w.Side = (b.Id, best);
        }
        w.Beside = w.Side.Value.Index < around.Count;
        return At(w.Side.Value.Index);

        Spot At(int index) => index < around.Count ? around[index] : inside[index - around.Count];
        bool IsFree(int index)
        {
            if (index >= around.Count) return index < around.Count + inside.Count;
            var cell = Space.ToCell(around[index].Position);
            return _state.Grid.Contains(cell.X, cell.Y) && _state.Grid.Index(cell.X, cell.Y) is var at && _state.Grid.IsWalkable(at) && _state.Grid.BuildingAt[at] < 0;
        }
    }

    /// <summary>Closer than this, two people would get into each other.</summary>
    private const float Elbow = 0.95f;

    private Vector3? PlaceAt((int Building, int Index) side)
    {
        if (_state.BuildingById(side.Building) is not { } b) return null;
        var (around, inside) = PlacesAround(b);
        return side.Index < around.Count ? around[side.Index].Position : inside[Math.Min(side.Index - around.Count, inside.Count - 1)].Position;
    }

    private readonly Dictionary<int, (List<Spot> Around, List<Spot> Inside)> _places = [];

    /// <summary>Places to work at a building, facing it from outside, and others within its walls. They never change.</summary>
    private (List<Spot> Around, List<Spot> Inside) PlacesAround(Building b)
    {
        if (_places.TryGetValue(b.Id, out var done)) return done;
        List<Spot> around = [], inside = [];
        var center = BuildingsView.Center(b);
        Vector3[] ways = [Vector3.Back, Vector3.Right, Vector3.Forward, Vector3.Left];
        for (var side = 0; side < 4; side++)
        {
            var way = ways[side];
            var (deep, wide) = side % 2 == 0 ? (b.Height * Space.Cell, b.Width * Space.Cell) : (b.Width * Space.Cell, b.Height * Space.Cell);
            var count = Math.Max(1, (int)(wide / 1.4f));
            for (var i = 0; i < count; i++)
                around.Add(new Spot(center + way * (deep / 2 + 0.55f) + new Vector3(way.Z, 0, way.X) * ((i + 0.5f) / count - 0.5f) * wide, Mathf.Atan2(-way.X, -way.Z)));
        }
        int across = Math.Max(1, (int)((b.Width * Space.Cell - 0.6f) / 1.2f)), along = Math.Max(1, (int)((b.Height * Space.Cell - 0.6f) / 1.2f));
        for (var y = 0; y < along; y++)
            for (var x = 0; x < across; x++)
            {
                var from = new Vector3((x - (across - 1) / 2f) * 1.2f, 0, (y - (along - 1) / 2f) * 1.2f);
                inside.Add(new Spot(center + from, Mathf.Atan2(-from.X, -from.Z)));
            }
        return _places[b.Id] = (around, inside);
    }

    private static IEnumerable<(int Building, SpotKind Kind, int Piece, int Index)> Candidates(Building building, Colonist c, SpotKind kind)
    {
        for (var i = 0; i < BuildingMeshes.Spots(building.Def.Id, kind).Count; i++) yield return (building.Id, kind, -1, i);
        // Whoever works goes first to the machines that are running.
        foreach (var piece in kind == SpotKind.Work ? building.Furniture.Where(f => f.Def.Role == c.Role).OrderByDescending(f => f.Attended) : building.Furniture.AsEnumerable())
        {
            var index = 0;
            foreach (var _ in FurnitureMeshes.Spots(piece.Def, kind)) yield return (building.Id, kind, piece.Id, index++);
        }
    }

    private static bool IsStillGood(Building building, Colonist c, (int Building, SpotKind Kind, int Piece, int Index) spot)
    {
        if (spot.Piece < 0) return true;
        if (building.Furniture.Find(f => f.Id == spot.Piece) is not { } piece) return false;
        return spot.Kind != SpotKind.Work || piece.Attended || piece.Def.Care > 0 || !building.Furniture.Any(f => f.Attended && f.Def.Role == c.Role);
    }

    /// <summary>Where they sleep for lack of a bed: next to the crate, or on the floor of the first room there is.</summary>
    private Vector3? BlanketOf(Colonist c)
    {
        if (c.Job != JobType.Rest || !c.Arrived || !c.Tired && !HealthSystem.IsPatient(_state, c)) return null;
        if (ColonistSystem.IsCamping(c)) return Space.ToWorld(c.X, c.Y);
        if (_state.BuildingById(c.Target) is not { Beds: 0, Patients: 0 } room) return null;
        return BuildingsView.Center(room) + new Vector3((c.Id % 3 - 1) * 1.15f, 0.2f, (c.Id / 3 % 2 - 0.5f) * 2.2f);
    }

    /// <summary>The suit tells the speciality; whoever is ill or hurt looks pale violet.</summary>
    private static Color SuitColor(Colonist c) => c.Illness != Illness.None || c.Convalescence > 0 ? new Color("d3a6ea") : Roles.Suit(c.Role);
}
