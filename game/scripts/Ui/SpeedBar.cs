using Godot;

namespace ZonaCero.Game.Ui;

/// <summary>Speed of the game, day and hour, and wind.</summary>
public sealed partial class SpeedBar : PanelContainer
{
    private readonly Dictionary<int, Button> _speeds = [];
    private GameSession _session = null!;
    private Label _clock = null!;
    private TextureRect _arrow = null!;
    private Control _wind = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 10, ThemeFactory.Line, 1, 8, 7));
        var bar = new HBoxContainer().Into(this);
        _wind = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop }.Into(bar);
        Make.Image("wind", 20, ThemeFactory.Muted).Into(_wind);
        _arrow = Make.Image("arrow", 22, ThemeFactory.Warm).Into(_wind);
        _arrow.PivotOffset = new Vector2(11, 11);
        _clock = Make.Label(size: 15).Into(bar);
        _clock.CustomMinimumSize = new Vector2(96, 0);
        _clock.MouseFilter = MouseFilterEnum.Stop;
        _clock.HorizontalAlignment = HorizontalAlignment.Center;
        Add(bar, 0, "pause", "SPEED_PAUSE");
        Add(bar, 1, "play", "SPEED_1");
        Add(bar, 2, "fast", "SPEED_2");
        Add(bar, 4, "fastest", "SPEED_4");
    }

    public void Refresh()
    {
        foreach (var (speed, button) in _speeds) button.SetPressedNoSignal(speed == _session.Speed);
        var state = _session.Sim.State;
        _clock.Text = Text.T("DAY_CLOCK", state.Day, Text.HourOfDay(state.Hour));
        _clock.TooltipText = Text.T("DAY_HINT", Text.Whole(state.Config.Balance.DaySeconds / 60), Text.Clock(state.Seconds));
        _wind.TooltipText = Text.T("WIND_HINT", Text.Whole(state.Wind.Speed * 100));
        _arrow.Scale = Vector2.One * (0.65f + 0.45f * (float)state.Wind.Speed);
    }

    /// <summary>The arrow points to where the wind blows as seen from the current camera.</summary>
    public override void _Process(double delta) =>
        _arrow.Rotation = (float)_session.Sim.State.Wind.Angle + _session.CameraRig.Camera.GlobalRotation.Y;

    private void Add(Container bar, int speed, string icon, string key)
    {
        var button = Make.Button("", () =>
        {
            if (speed == 0) _session.TogglePause(); else _session.SetSpeed(speed);
            Refresh();
        }, icon, Text.T(key)).Into(bar);
        button.ToggleMode = true;
        _speeds[speed] = button;
    }
}
