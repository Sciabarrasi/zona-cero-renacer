using Godot;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.Ui;

/// <summary>Speed of the game, day and hour, and what the sun and the wind are worth right now.</summary>
public sealed partial class SpeedBar : PanelContainer
{
    private readonly Dictionary<int, Button> _speeds = [];
    private GameSession _session = null!;
    private Label _clock = null!, _solar = null!, _windSpeed = null!;
    private TextureRect _arrow = null!, _sky = null!, _sun = null!;
    private Control _wind = null!, _light = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 10, ThemeFactory.Line, 1, 8, 5));
        var rows = new VBoxContainer().Into(this);
        rows.AddThemeConstantOverride("separation", 4);

        var weather = new HBoxContainer().Into(rows);
        weather.AddThemeConstantOverride("separation", 12);
        _light = Group(weather);
        _sun = Make.Image("sun", 17, ThemeFactory.Warm).Into(_light);
        _solar = Make.Label(size: 12).Into(_light);
        _wind = Group(weather);
        Make.Image("turbine", 17, new Color("9fd0e8")).Into(_wind);
        _windSpeed = Make.Label(size: 12).Into(_wind);
        _arrow = Make.Image("arrow", 17, ThemeFactory.Warm).Into(_wind);
        _arrow.PivotOffset = new Vector2(8.5f, 8.5f);

        var bar = new HBoxContainer().Into(rows);
        bar.AddThemeConstantOverride("separation", 4);
        _sky = Make.Image("day", 17, ThemeFactory.Warm).Into(bar);
        _clock = Make.Label(size: 13).Into(bar);
        _clock.CustomMinimumSize = new Vector2(84, 0);
        _clock.MouseFilter = MouseFilterEnum.Stop;
        Add(bar, 0, "pause", "SPEED_PAUSE");
        Add(bar, 1, "play", "SPEED_1");
        Add(bar, 2, "fast", "SPEED_2");
        Add(bar, 4, "fastest", "SPEED_4");

        static HBoxContainer Group(Container parent)
        {
            var group = new HBoxContainer { MouseFilter = MouseFilterEnum.Stop }.Into(parent);
            group.AddThemeConstantOverride("separation", 4);
            return group;
        }
    }

    public void Refresh()
    {
        foreach (var (speed, button) in _speeds) button.SetPressedNoSignal(speed == _session.Speed);
        var state = _session.Sim.State;
        var balance = state.Config.Balance;
        var day = Daylight.IsDay(state);
        _sky.Texture = Make.Icon(day ? "day" : "moon");
        _sky.Modulate = day ? ThemeFactory.Warm : new Color("a9bdf0");
        _clock.Text = Text.T("DAY_CLOCK", state.Day, Text.HourOfDay(state.Hour));
        _clock.TooltipText = Text.T(day ? "DAY_HINT" : "NIGHT_HINT", Text.Clock(Daylight.HoursLeft(state) * balance.HourSeconds),
            Text.Number((balance.Sun.Sunset - balance.Sun.Sunrise) * balance.HourSeconds / 60), Text.Number((24 - balance.Sun.Sunset + balance.Sun.Sunrise) * balance.HourSeconds / 60), Text.Clock(state.Seconds));

        double solar = Daylight.SolarOutput(state), wind = Daylight.WindOutput(state), kmh = Daylight.WindKmh(state);
        double panel = Nominal("solar_panel"), turbine = Nominal("wind_turbine");
        _solar.Text = Text.T("PERCENT", Text.Whole(solar * 100));
        _solar.Tint(solar > 0 ? ThemeFactory.Ink : ThemeFactory.Muted);
        _sun.Modulate = solar > 0 ? ThemeFactory.Warm : ThemeFactory.Muted;
        _windSpeed.Text = Text.T("WIND_VALUE", Text.Whole(kmh), Text.Whole(wind * 100));
        _windSpeed.Tint(wind > 0 ? ThemeFactory.Ink : ThemeFactory.Muted);
        // Both say which of the two gives more at this moment.
        var better = Text.T(solar * panel >= wind * turbine ? "BETTER_SUN" : "BETTER_WIND");
        _light.TooltipText = Text.T("SOLAR_HINT", Text.Number(solar * panel), Text.Number(panel), better);
        _wind.TooltipText = Text.T("WIND_HINT", Text.Whole(kmh), Text.Number(wind * turbine), Text.Number(turbine), Text.Whole(balance.Turbine.StartsAt), Text.Whole(balance.Turbine.FullAt), better);

        double Nominal(string id) => state.Config.Building(id).Produces[Sim.ResourceType.Energy];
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
        button.AddThemeConstantOverride("icon_max_width", 17);
        _speeds[speed] = button;
    }
}
