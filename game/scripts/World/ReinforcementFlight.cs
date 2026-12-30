using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>The helicopter that brings reinforcements: it lands when the simulation says that they are here, and leaves.</summary>
public sealed partial class ReinforcementFlight : Node3D
{
    private const float Approach = 11, Landed = 4.5f, Departure = 7, PadHeight = 0.42f;

    private readonly Helicopter _helicopter = new() { Visible = false };
    private GameSession _session = null!;
    private Vector3 _pad;
    private float _time = -1;

    /// <summary>0 to 1, for the sound of the rotor.</summary>
    public float Loudness { get; private set; }

    public void Setup(GameSession session)
    {
        _session = session;
        AddChild(_helicopter);
    }

    public override void _Process(double delta)
    {
        var state = _session.Sim.State;
        if (_time < 0)
        {
            Loudness = 0;
            if (state.ArrivalIn is < 0 or > Approach || ArrivalSystem.Pad(state) is not { } pad) return;
            _pad = Space.ToWorld(pad.CenterX, pad.CenterY, PadHeight);
            _time = Approach - (float)state.ArrivalIn;
        }
        if (!_session.Paused) _time += (float)delta * _session.Speed;
        // It touches down exactly when the passengers appear.
        if (state.ArrivalIn >= 0) _time = Mathf.Min(_time, Approach);

        _helicopter.Visible = _time < Approach + Landed + Departure;
        if (!_helicopter.Visible) { _time = -1; return; }
        var away = _time < Approach ? 1 - _time / Approach : Mathf.Max(0, (_time - Approach - Landed) / Departure);
        var direction = _time < Approach ? -1 : 1;
        // Far away it moves mostly forward; near the pad, straight down or up.
        var forward = Mathf.Pow(away, 2) * 120;
        var height = Mathf.Min(24, 90 * away * away + 12 * away);
        _helicopter.Position = _pad + new Vector3(direction * forward, height, 0);
        _helicopter.Rotation = new Vector3(direction * Mathf.Min(0.16f, away * 0.5f) * (direction < 0 && away > 0.5f ? -1 : 1), Mathf.Pi / 2, 0);
        Loudness = 0.6f * Mathf.Clamp(1.1f - _helicopter.Position.DistanceTo(_session.CameraRig.Position) / 90, 0, 1);
    }
}
