using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Game.Ui;

namespace ZonaCero.Game.World;

/// <summary>
/// The arrival of the expedition: the helicopter comes in, everyone climbs down the ladder and it leaves the supply crate.
/// It only shows things: the simulation waits, and skipping it changes nothing in the game.
/// </summary>
public sealed partial class ArrivalCinematic : Node3D
{
    private const float Hover = 10, Approach = 6, FirstClimb = 7.4f, ClimbGap = 1.15f, ClimbSeconds = 2.6f, WalkSpeed = 3;

    private readonly Helicopter _helicopter = new();
    private readonly MeshInstance3D _load = new();
    private readonly CinematicOverlay _overlay = new();
    private GameSession _session = null!;
    private Building? _crate;
    private Vector3 _foot, _dropPoint, _center;
    private float _time;
    // When each part begins.
    private float _allDown, _overCrate, _dropped, _leaving, _end;

    public float Time => _time;
    public float Length => _end;
    /// <summary>Moment at which the helicopter lets go of the crate.</summary>
    public float DropTime => _dropped;
    /// <summary>0 to 1, for the sound of the rotor.</summary>
    public float Loudness { get; private set; }

    public event Action? Finished;

    public void Setup(GameSession session)
    {
        _session = session;
        var state = session.Sim.State;
        _center = Space.ToWorld(state.Sector.StartX, state.Sector.StartY + 3);
        // To the left of where everyone gathers.
        _foot = Space.ToWorld(state.Sector.StartX - 4, state.Sector.StartY + 7);
        _crate = state.Buildings.Find(b => b.Def.Crate);
        _dropPoint = _crate is null ? _foot : BuildingsView.Center(_crate.Def, _crate.X, _crate.Y);

        _allDown = FirstClimb + (state.Colonists.Count - 1) * ClimbGap + ClimbSeconds;
        _overCrate = _allDown + 3.4f;
        _dropped = _overCrate + 3.6f;
        _leaving = _dropped + 1.2f;
        _end = _leaving + 6;

        AddChild(_helicopter);
        AddChild(_load);
        AddChild(_overlay);
        _overlay.Setup(Skip);
        if (_crate is not null)
        {
            var shape = BuildingMeshes.For(_crate.Def);
            _load.Mesh = shape.Body;
            _load.AddChild(new MeshInstance3D { Mesh = shape.Roof });
            session.BuildingsView.HiddenId = _crate.Id;
        }
        session.ColonistsView.Stage = PoseOf;
        session.CameraRig.SetActive(false);
        Seek(0);
    }

    public override void _Process(double delta)
    {
        // The first frame after loading is long: nothing should jump because of it.
        Seek(_time + Mathf.Min((float)delta, 0.1f));
        if (_time >= _end) Finish();
    }

    /// <summary>Shows the given second.</summary>
    public void Seek(float time)
    {
        _time = time;
        MoveHelicopter();
        MoveCamera();
        _overlay.Show(time < Approach ? "INTRO_1" : time < _allDown + 0.6f ? "INTRO_2" : time < _leaving ? "INTRO_3" : "INTRO_4", Mathf.Min(time / 0.8f, (_end - time) / 0.8f), _session.Sim.State.Colonists.Count);
        if (_crate is not null) _session.BuildingsView.HiddenId = time < _dropped ? _crate.Id : -1;
    }

    public void Skip() => Finish();

    private void Finish()
    {
        if (IsQueuedForDeletion()) return;
        _session.BuildingsView.HiddenId = -1;
        _session.ColonistsView.Stage = null;
        _session.CameraRig.SetActive(true);
        QueueFree();
        Finished?.Invoke();
    }

    private void MoveHelicopter()
    {
        // Seen from the south, it comes from the left with the side door facing the camera.
        var overFoot = _foot + new Vector3(-Helicopter.Door.Z, Hover, Helicopter.Door.X);
        var overCrate = _dropPoint + Vector3.Up * Hover;
        var pitch = 0f;
        Vector3 position;
        if (_time < Approach)
        {
            var left = 1 - _time / Approach;
            position = overFoot + new Vector3(-105, 26, -30) * Mathf.Pow(left, 2.2f);
            pitch = left > 0.35f ? 0.16f : Mathf.Lerp(0, -0.17f, Mathf.Sin(left / 0.35f * Mathf.Pi));
        }
        else if (_time < _leaving)
        {
            var part = Ease((_time - _allDown - 1) / (_overCrate - _allDown - 1));
            position = overFoot.Lerp(overCrate, part);
            pitch = 0.1f * Mathf.Sin(part * Mathf.Tau);
        }
        else
        {
            var gone = (_time - _leaving) / (_end - _leaving);
            position = overCrate + new Vector3(110, 30, -45) * Mathf.Pow(gone, 2.1f);
            pitch = 0.2f * Mathf.Min(1, gone * 4);
        }
        position.Y += Mathf.Sin(_time * 1.3f) * 0.12f;
        _helicopter.Position = position;
        _helicopter.Rotation = new Vector3(pitch, Mathf.Pi / 2, Mathf.Sin(_time * 0.9f) * 0.02f);

        var full = position.Y + Helicopter.Door.Y;
        _helicopter.LadderLength = full * Mathf.Clamp(Mathf.Min((_time - Approach) / 1.2f, (_allDown + 1.1f - _time) / 0.9f), 0, 1);

        // The crate hangs under the belly until it touches the ground.
        var lowered = Ease((_time - _overCrate) / (_dropped - _overCrate));
        const float height = 2.3f;
        _load.Visible = _crate is not null && _time >= _overCrate && _time < _dropped;
        var belly = position.Y + 0.75f;
        var bottom = Mathf.Lerp(belly - height - 0.4f, 0, lowered);
        _load.Position = _dropPoint with { Y = bottom };
        _helicopter.CableLength = _crate is null || _time < _overCrate ? 0
            : (belly - height - bottom) * Mathf.Clamp(1 - (_time - _dropped) / 1.1f, 0, 1);
        _helicopter.Refresh();
        Loudness = Mathf.Clamp(1.15f - position.DistanceTo(_center) / 95, 0, 1);
    }

    private void MoveCamera()
    {
        var camera = _session.CameraRig.Camera;
        var helicopter = _helicopter.Position + Vector3.Up * 1.5f;
        Vector3 from, at;
        if (_time < Approach)
        {
            // From the ground, following it as it comes in.
            from = _foot + new Vector3(12, 2.2f, 17);
            at = helicopter.Lerp(_foot + Vector3.Up * 6, Ease(_time / Approach) * 0.6f);
        }
        else if (_time < _allDown + 0.8f)
        {
            var turn = (_time - Approach) / (_allDown - Approach);
            from = _foot + new Vector3(Mathf.Lerp(-9, 12, turn), 7, 31);
            at = _foot + new Vector3(2.2f, 6.6f, -2);
        }
        else
        {
            from = _dropPoint + new Vector3(-15, 6.5f, 28);
            at = _dropPoint + new Vector3(0, Mathf.Lerp(7, 5, Ease((_time - _overCrate) / (_dropped - _overCrate))), 0);
            if (_time > _leaving) at = at.Lerp(helicopter, 0.4f * Ease((_time - _leaving) / 1.5f));
            // While it leaves, the camera goes back to where the player will use it.
            var back = Ease((_time - _leaving - 0.8f) / (_end - _leaving - 0.8f));
            var (restFrom, restAt) = _session.CameraRig.RestPose;
            from = from.Lerp(restFrom, back);
            at = at.Lerp(restAt, back);
        }
        camera.LookAtFromPosition(from, at, Vector3.Up);
    }

    /// <summary>Null = still inside the helicopter.</summary>
    private Pose? PoseOf(Colonist c)
    {
        var order = _session.Sim.State.Colonists.IndexOf(c);
        var since = _time - FirstClimb - order * ClimbGap;
        if (since < 0) return null;
        if (since < ClimbSeconds)
        {
            var top = Hover + Helicopter.Door.Y - 0.6f;
            return new Pose(_foot + new Vector3(0, top * (1 - since / ClimbSeconds), 0.34f), Mathf.Pi, Moving: true, Climbing: true);
        }
        var goal = Space.ToWorld(c.X, c.Y) + ColonistsView.Aside(c);
        var start = _foot + new Vector3(0, 0, 0.34f);
        var walked = (since - ClimbSeconds) * WalkSpeed;
        var distance = start.DistanceTo(goal);
        var way = goal - start;
        return walked < distance
            ? new Pose(start.MoveToward(goal, walked), Mathf.Atan2(way.X, way.Z), Moving: true)
            // Once there, they turn to look at the helicopter.
            : new Pose(goal, Mathf.Atan2(_helicopter.Position.X - goal.X, _helicopter.Position.Z - goal.Z), Moving: false);
    }

    private static float Ease(float x) => Mathf.SmoothStep(0, 1, Mathf.Clamp(x, 0, 1));
}
