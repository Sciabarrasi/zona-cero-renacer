using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>Draws the colonists, smoothing their movement between ticks. Whoever is indoors is not seen.</summary>
public sealed partial class ColonistsView : Node3D
{
    private sealed class Walker
    {
        public Vector3 Position;
        public float Yaw;
        public float Step;
    }

    private readonly Dictionary<int, Walker> _walkers = [];
    private GameState _state = null!;
    private MultiMesh _multimesh = null!;
    private MeshInstance3D _ring = null!;

    public int SelectedId { get; set; } = -1;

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
        _ring.Visible = false;
        foreach (var c in _state.Colonists)
        {
            var target = Space.ToWorld(c.X, c.Y);
            if (!_walkers.TryGetValue(c.Id, out var w)) _walkers[c.Id] = w = new Walker { Position = target };

            var before = w.Position;
            // Reaches the simulated position in about a tick, however long the frame takes.
            w.Position = w.Position.Lerp(target, 1 - Mathf.Exp(-(float)delta * 14));
            var moved = w.Position - before;
            var walking = !c.Arrived && moved.LengthSquared() > 1e-6f;
            if (walking)
            {
                w.Yaw = Mathf.LerpAngle(w.Yaw, Mathf.Atan2(moved.X, moved.Z), 1 - Mathf.Exp(-(float)delta * 12));
                w.Step += moved.Length() * 3.2f;
            }
            else if (IsWorkingOutside(c)) w.Step += (float)delta * 5;

            if (!IsVisible(c)) continue;
            var bob = walking ? Mathf.Abs(Mathf.Sin(w.Step)) * 0.09f : 0;
            var lean = !walking && IsWorkingOutside(c) ? 0.25f + 0.18f * Mathf.Sin(w.Step) : 0;
            var basis = Basis.FromEuler(new Vector3(lean, w.Yaw, walking ? Mathf.Sin(w.Step) * 0.07f : 0)).Scaled(Vector3.One * 1.25f);
            // Two at the same site stand side by side.
            var aside = new Vector3((c.Id % 3 - 1) * 0.45f, bob, (c.Id / 3 % 3 - 1) * 0.45f);
            _multimesh.SetInstanceTransform(shown, new Transform3D(basis, w.Position + aside));
            _multimesh.SetInstanceColor(shown, SuitColor(c));
            shown++;
            if (c.Id != SelectedId) continue;
            _ring.Visible = true;
            _ring.Position = w.Position + aside with { Y = 0.12f };
        }
        _multimesh.VisibleInstanceCount = shown;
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

    private bool IsVisible(Colonist c) =>
        c.Job == JobType.Build && c.Arrived || _state.BuildingAt(ColonistSystem.CellOf(_state, c)) is not { Def: { Seals: true, Corridor: false }, Completed: true };

    private static bool IsWorkingOutside(Colonist c) => c.Arrived && c.Job is JobType.Build or JobType.Clean;

    private static Color SuitColor(Colonist c) =>
        c.Sick ? new Color("c7a0d8")
        : c.Job switch
        {
            JobType.Build => new Color("f0b04a"),
            JobType.Clean => new Color("f3ee9a"),
            JobType.Operate => new Color("9ecbe0"),
            _ => new Color("f1eee4"),
        };
}
