using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Game.Ui;

namespace ZonaCero.Game.World;

/// <summary>Where a cinematic puts someone. Yaw in radians.</summary>
public readonly record struct Pose(Vector3 Position, float Yaw, bool Moving, bool Climbing = false);

/// <summary>Draws the colonists, smoothing their movement between ticks. Whoever is indoors is seen only with the roofs hidden.</summary>
public sealed partial class ColonistsView : Node3D
{
    private sealed class Walker
    {
        public Vector3 Position;
        public float Yaw;
        public float Step;
        /// <summary>Bed, seat or work place taken inside a building.</summary>
        public (int Building, SpotKind Kind, int Piece, int Index)? Spot;
    }

    private readonly Dictionary<int, Walker> _walkers = [];
    private GameState _state = null!;
    private MultiMesh _multimesh = null!, _blankets = null!;
    private MeshInstance3D _ring = null!;

    private const float Size = 1.05f, IndoorSpeed = 5;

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
        // Overalls, hood, visor and filter. The instance colour tints the whole suit.
        var mesh = new LowPoly()
            .Box(-0.13f, 0, 0, 0.17f, 0.55f, 0.2f, "c9c5b8").Box(0.13f, 0, 0, 0.17f, 0.55f, 0.2f, "c9c5b8")
            .Box(0, 0.5f, 0, 0.52f, 0.62f, 0.32f, "ffffff").Box(-0.34f, 0.55f, 0, 0.14f, 0.55f, 0.18f, "e8e4d8").Box(0.34f, 0.55f, 0, 0.14f, 0.55f, 0.18f, "e8e4d8")
            .Box(0, 1.14f, 0, 0.36f, 0.36f, 0.34f, "ffffff").Box(0, 1.22f, 0.17f, 0.27f, 0.17f, 0.04f, "2f3f44").Box(0, 1.12f, 0.19f, 0.12f, 0.1f, 0.08f, "5b6160")
            .Box(0, 0.62f, -0.22f, 0.34f, 0.42f, 0.14f, "6f7775").Build();
        _multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = 32,
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _multimesh, Scale = Vector3.One });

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
        if (_multimesh.InstanceCount < _state.Colonists.Count) _multimesh.InstanceCount = _state.Colonists.Count * 2;
        var shown = 0;
        var blankets = 0;
        _ring.Visible = false;
        foreach (var c in _state.Colonists)
        {
            var target = Space.ToWorld(c.X, c.Y);
            if (!_walkers.TryGetValue(c.Id, out var w)) _walkers[c.Id] = w = new Walker { Position = target };
            if (Stage is not null)
            {
                if (Stage(c) is not { } pose) continue;
                w.Yaw = pose.Climbing ? pose.Yaw : Mathf.LerpAngle(w.Yaw, pose.Yaw, 1 - Mathf.Exp(-(float)delta * 9));
                if (pose.Moving) w.Step += (float)delta * 9;
                var sway = pose.Moving ? Mathf.Sin(w.Step) * (pose.Climbing ? 0.14f : 0.07f) : 0;
                var hop = pose is { Moving: true, Climbing: false } ? Mathf.Abs(Mathf.Sin(w.Step)) * 0.09f : 0;
                _multimesh.SetInstanceTransform(shown, new Transform3D(Basis.FromEuler(new Vector3(0, w.Yaw, sway)).Scaled(Vector3.One * Size), pose.Position + Vector3.Up * hop));
                _multimesh.SetInstanceColor(shown++, SuitColor(c));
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
            if (walking)
            {
                w.Yaw = Mathf.LerpAngle(w.Yaw, Mathf.Atan2(moved.X, moved.Z), 1 - Mathf.Exp(-(float)delta * 12));
                w.Step += moved.Length() * 3.2f;
            }
            else if (settled) w.Yaw = Mathf.LerpAngle(w.Yaw, place!.Value.Yaw, 1 - Mathf.Exp(-(float)delta * 8));
            if (!walking && IsBusy(c)) w.Step += (float)delta * 5;

            if (!IsVisible(c)) continue;
            var bob = walking ? Mathf.Abs(Mathf.Sin(w.Step)) * 0.09f : 0;
            var lean = !walking && IsBusy(c) ? 0.25f + 0.18f * Mathf.Sin(w.Step) : 0;
            var basis = settled && place!.Value.Lying
                ? Basis.FromEuler(new Vector3(-Mathf.Pi / 2, w.Yaw, 0)).Scaled(Vector3.One * Size)
                : Basis.FromEuler(new Vector3(lean, w.Yaw, walking ? Mathf.Sin(w.Step) * 0.07f : 0)).Scaled(Vector3.One * Size);
            if (settled && blankets < _blankets.InstanceCount && BlanketOf(c) is { } blanket)
                _blankets.SetInstanceTransform(blankets++, new Transform3D(Basis.Identity, blanket));
            var aside = (place is not null ? Vector3.Zero : Aside(c)) with { Y = bob };
            _multimesh.SetInstanceTransform(shown, new Transform3D(basis, w.Position + aside));
            _multimesh.SetInstanceColor(shown, SuitColor(c));
            shown++;
            if (c.Id != SelectedId) continue;
            _ring.Visible = true;
            _ring.Position = w.Position + aside with { Y = 0.12f };
        }
        _multimesh.VisibleInstanceCount = shown;
        _blankets.VisibleInstanceCount = blankets;
        if (_walkers.Count <= _state.Colonists.Count) return;
        var alive = _state.Colonists.Select(c => c.Id).ToHashSet();
        foreach (var id in _walkers.Keys.Where(id => !alive.Contains(id)).ToList()) _walkers.Remove(id);
    }

    /// <summary>Visible colonist closest to a point, within a small radius.</summary>
    public Colonist? At(Vector3 point)
    {
        Colonist? best = null;
        var bestDistance = 1.3f;
        foreach (var c in _state.Colonists)
        {
            if (!IsVisible(c) || !_walkers.TryGetValue(c.Id, out var w)) continue;
            var distance = w.Position.DistanceTo(point);
            if (distance >= bestDistance) continue;
            bestDistance = distance;
            best = c;
        }
        return best;
    }

    private bool IsVisible(Colonist c)
    {
        if (ShowIndoors || c.Job == JobType.Build && c.Arrived) return true;
        var building = _state.BuildingAt(ColonistSystem.CellOf(_state, c));
        return building is not { Def.Seals: true, Completed: true } || building.Def.Corridor || building.Def.Id is "greenhouse" or "biosphere"
            || building.Id == EditedId || !BuildingMeshes.IsRoom(building.Def) && BuildingMeshes.For(building.Def).Roof is null;
    }

    /// <summary>Exact place of whoever is settled inside a building. Null = the simulated position is good enough.</summary>
    private Spot? PlaceOf(Colonist c, Walker w)
    {
        if (c.Arrived && c.Job is JobType.None or JobType.Wander
            && _state.BuildingAt(ColonistSystem.CellOf(_state, c)) is { Def.Id: "shelter" } shelter) // Only in games from before 0.4.
        {
            // Whoever has nothing to do stands around the table, not on it.
            w.Spot = null;
            var angle = Mathf.Tau * Space.Hash(c.Id, 7);
            return new Spot(BuildingsView.Center(shelter) + new Vector3(Mathf.Sin(angle) * 2.05f, 0.2f, Mathf.Cos(angle) * 2.05f), angle + Mathf.Pi);
        }
        if (!c.Arrived || c.Job is JobType.None or JobType.Wander or JobType.Build or JobType.Clean or JobType.Measure or JobType.Repair or JobType.Haul or JobType.Shelter)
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
            JobType.Rest => HealthSystem.Bedridden(_state, c) && building.Patients > 0 ? SpotKind.Patient : SpotKind.Bed,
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
            var yaw = BuildingsView.YawOf(_state, building);
            return own with { Position = BuildingsView.Center(building) + own.Position.Rotated(Vector3.Up, yaw), Yaw = own.Yaw + yaw };
        }
        var piece = building.Furniture.Find(f => f.Id == taken.Piece)!;
        var place = FurnitureView.PlaceOf(building, piece);
        var spot = FurnitureMeshes.Spots(piece.Def, kind).ElementAt(taken.Index);
        return spot with { Position = place * spot.Position, Yaw = spot.Yaw + FurnitureView.YawOf(piece.Turn) };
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
        if (c.Job != JobType.Rest || !c.Arrived || !c.Tired && !HealthSystem.Bedridden(_state, c)) return null;
        if (ColonistSystem.IsCamping(c)) return Space.ToWorld(c.X, c.Y);
        if (_state.BuildingById(c.Target) is not { Beds: 0, Patients: 0 } room) return null;
        return BuildingsView.Center(room) + new Vector3((c.Id % 3 - 1) * 1.15f, 0.2f, (c.Id / 3 % 2 - 0.5f) * 2.2f);
    }

    private static bool IsBusy(Colonist c) => c.Arrived && c.Job is JobType.Build or JobType.Clean or JobType.Repair or JobType.Mine or JobType.Operate or JobType.Treat;

    /// <summary>The suit tells the speciality; whoever is ill or hurt looks pale violet.</summary>
    private static Color SuitColor(Colonist c) => c.Illness != Illness.None || c.Convalescence > 0 ? new Color("d3a6ea") : Roles.Suit(c.Role);
}
