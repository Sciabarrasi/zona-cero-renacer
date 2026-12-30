using Godot;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>
/// A helicopter that comes to a landing pad when the simulation says so, and leaves. With reinforcements it lands; with
/// supplies it leaves the crate that hangs from it.
/// </summary>
public sealed partial class PadFlight(bool supplies) : Node3D
{
    private const float Approach = 11, PadHeight = 0.42f, Cable = 2.6f, CrateSeconds = 14;
    /// <summary>Height at which the crate that hangs touches the pad.</summary>
    private const float Hover = Cable + 2.2f + HangingLoad.Slings * 0.5f - 0.3f;

    private readonly Helicopter _helicopter = new() { Visible = false };
    private readonly MeshInstance3D _crate = new() { Visible = false };
    private GameSession _session = null!;
    private Vector3 _pad;
    private float _time = -1, _swung;

    private PadFlight() : this(false) { }

    private float Stay => supplies ? 1.2f : 4.5f;
    private const float Departure = 7;

    /// <summary>0 to 1, for the sound of the rotor.</summary>
    public float Loudness { get; private set; }

    public void Setup(GameSession session)
    {
        _session = session;
        AddChild(_helicopter);
        AddChild(_crate);
        if (!supplies) return;
        var shape = BuildingMeshes.For(session.Sim.State.Config.Buildings.First(b => b.Crate));
        _crate.Mesh = shape.Body;
        _crate.AddChild(new MeshInstance3D { Mesh = shape.Roof });
    }

    public override void _Process(double delta)
    {
        var state = _session.Sim.State;
        var left = (float)(supplies ? state.SupplyIn : state.ArrivalIn);
        if (_time < 0)
        {
            Loudness = 0;
            if (left is < 0 or > Approach || (supplies ? SupplySystem.Pad(state) : ArrivalSystem.Pad(state)) is not { } pad) return;
            _pad = Space.ToWorld(pad.CenterX, pad.CenterY, PadHeight);
            _time = Approach - left;
            _swung = -1;
        }
        if (!_session.Paused) _time += (float)delta * _session.Speed;
        // It touches down exactly when the passengers or the supplies appear.
        if (left >= 0) _time = Mathf.Min(_time, Approach);

        var gone = Approach + Stay + Departure;
        _helicopter.Visible = _time < gone;
        if (_time > Mathf.Max(gone, supplies ? Approach + CrateSeconds : 0)) { _time = -1; _crate.Visible = false; return; }
        if (_helicopter.Visible) _helicopter.Transform = PoseAt(_time);
        if (supplies) MoveCrate();
        Loudness = !_helicopter.Visible ? 0 : 0.6f * Mathf.Clamp(1.1f - _helicopter.Position.DistanceTo(_session.CameraRig.Position) / 90, 0, 1);
    }

    private Transform3D PoseAt(float time)
    {
        var away = time < Approach ? 1 - time / Approach : Mathf.Clamp((time - Approach - Stay) / Departure, 0, 1);
        var direction = time < Approach ? -1 : 1;
        // Far away it moves mostly forward; near the pad, down or up. Without corners: what hangs would notice them.
        var forward = Mathf.Pow(away, 2) * 120;
        var height = 24 * Mathf.SmoothStep(0, 0.6f, away) + (supplies ? Hover : 0);
        // It leans forward to fly and, on arrival, back to brake.
        var pitch = direction > 0 ? 0.16f * Mathf.SmoothStep(0, 0.32f, away)
            : 0.16f * Mathf.SmoothStep(0.4f, 0.75f, away) - 0.12f * Mathf.SmoothStep(0, 0.2f, away) * (1 - Mathf.SmoothStep(0.3f, 0.65f, away));
        return new Transform3D(Basis.FromEuler(new Vector3(pitch, Mathf.Pi / 2, 0)), _pad + new Vector3(direction * forward, height, 0));
    }

    private float CableAt(float time) => Cable * Mathf.Clamp(1 - (time - Approach) / 1.8f, 0, 1);

    private void MoveCrate()
    {
        if (_swung < 0)
        {
            _swung = _time;
            _helicopter.Settle(PoseAt(_time), 0, Cable, _time < Approach);
        }
        for (; _swung + Rope.Step <= _time; _swung += Rope.Step)
            _helicopter.Swing(PoseAt(_swung), 0, CableAt(_swung), _swung < Approach, new Vector3(Mathf.Sin(_swung * 1.7f), 0, 0.8f * Mathf.Sin(_swung * 1.3f + 2)));
        // The last centimetres, until it stands on the pad; there it is unpacked.
        var settled = Mathf.SmoothStep(0, 1, Mathf.Clamp((_time - Approach + 0.8f) / 0.8f, 0, 1));
        var unpacked = Mathf.Clamp((_time - Approach - CrateSeconds + 1) / 1, 0, 0.99f);
        _crate.Visible = _time < Approach + CrateSeconds;
        _crate.Transform = _helicopter.Load.InterpolateWith(new Transform3D(Basis.Identity, _pad), settled).ScaledLocal(new Vector3(1, 1 - unpacked, 1));
        if (_helicopter.Visible) _helicopter.Refresh();
    }
}
