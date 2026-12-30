using Godot;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.Ui;

/// <summary>The alarm buttons, with their keys. They appear with the first security centre.</summary>
public sealed partial class AlarmBar : PanelContainer
{
    private static readonly Dictionary<AlarmLevel, (string Icon, Color Color)> Looks = new()
    {
        [AlarmLevel.None] = ("check", ThemeFactory.Accent), [AlarmLevel.Yellow] = ("rain", new Color("ffd84d")),
        [AlarmLevel.Orange] = ("raid", new Color("ff9a3d")), [AlarmLevel.Red] = ("radiation", new Color("ff5a4a")),
    };

    private readonly Dictionary<AlarmLevel, Button> _buttons = [];
    private GameSession _session = null!;
    private double _time;
    private AlarmLevel _suggested;

    public static Color ColorOf(AlarmLevel level) => Looks[level].Color;
    public static string IconOf(AlarmLevel level) => Looks[level].Icon;
    /// <summary>Key that gives each alarm.</summary>
    public static int KeyOf(AlarmLevel level) => (int)level + 1;

    public void Setup(GameSession session)
    {
        _session = session;
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 10, ThemeFactory.Line, 1, 8, 5));
        var rows = new VBoxContainer().Into(this);
        rows.AddThemeConstantOverride("separation", 3);
        Make.Label(Text.T("ALARM_TITLE"), 11, ThemeFactory.Accent).Into(rows);
        var line = new HBoxContainer().Into(rows);
        line.AddThemeConstantOverride("separation", 4);
        foreach (var level in Enum.GetValues<AlarmLevel>())
        {
            var button = Make.Button(KeyOf(level).ToString(), () => { session.GiveAlarm(level); Refresh(); }, IconOf(level),
                $"{Text.T("ALARM_" + level)} ({KeyOf(level)})\n{Text.T("ALARM_" + level + "_DESC")}").Into(line);
            button.ToggleMode = true;
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            button.AddThemeConstantOverride("icon_max_width", 19);
            button.AddThemeFontSizeOverride("font_size", 13);
            foreach (var state in new[] { "icon_normal_color", "icon_hover_color", "icon_pressed_color", "icon_hover_pressed_color" }) button.AddThemeColorOverride(state, ColorOf(level));
            button.AddThemeStyleboxOverride("pressed", ThemeFactory.Box(ColorOf(level).Darkened(0.62f), 7, ColorOf(level), 2, 9, 6));
            button.AddThemeStyleboxOverride("hover_pressed", ThemeFactory.Box(ColorOf(level).Darkened(0.55f), 7, ColorOf(level), 2, 9, 6));
            _buttons[level] = button;
        }
    }

    public void Refresh()
    {
        var state = _session.Sim.State;
        Visible = AlarmSystem.Available(state);
        if (!Visible) return;
        _suggested = AlarmSystem.Suggested(state) is var wanted && wanted != state.Alarm ? wanted : AlarmLevel.None;
        foreach (var (level, button) in _buttons) button.SetPressedNoSignal(level == state.Alarm);
    }

    /// <summary>The one that the current danger asks for calls for attention.</summary>
    public override void _Process(double delta)
    {
        _time += delta;
        foreach (var (level, button) in _buttons)
            button.Modulate = level != AlarmLevel.None && level == _suggested ? Colors.White.Lerp(new Color(1.7f, 1.7f, 1.7f), 0.5f + 0.5f * Mathf.Sin((float)_time * 5)) : Colors.White;
    }
}

/// <summary>While an alarm is on: what it is, how many are already safe, and a soft glow around the screen.</summary>
public sealed partial class AlarmBanner : PanelContainer
{
    private GameSession _session = null!;
    private TextureRect _icon = null!, _glow = null!;
    private Label _title = null!, _count = null!;
    private double _time;

    /// <param name="behind">Where the glow goes, under everything else.</param>
    public void Setup(GameSession session, Control behind)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(this);
        line.AddThemeConstantOverride("separation", 9);
        _icon = Make.Image("alert", 24).Into(line);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(line);
        texts.AddThemeConstantOverride("separation", 0);
        _title = Make.Label(size: 16).Into(texts);
        _count = Make.Label(size: 12).Into(texts);

        _glow = new TextureRect
        {
            MouseFilter = MouseFilterEnum.Ignore, StretchMode = TextureRect.StretchModeEnum.Scale, ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D
            {
                Width = 128, Height = 128, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1.08f, 0.5f),
                Gradient = new Gradient { Colors = [new Color(1, 1, 1, 0), new Color(1, 1, 1, 0), new Color(1, 1, 1, 0.55f)], Offsets = [0, 0.72f, 1] },
            },
        }.Into(behind);
        behind.MoveChild(_glow, 0);
        _glow.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        Refresh();
    }

    public void Refresh()
    {
        var state = _session.Sim.State;
        Visible = _glow.Visible = state.Alarm != AlarmLevel.None;
        if (!Visible) return;
        var color = AlarmBar.ColorOf(state.Alarm);
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 9, color, 2, 14, 6));
        _icon.Texture = Make.Icon(AlarmBar.IconOf(state.Alarm));
        _icon.Modulate = color;
        _title.Text = Text.T("ALARM_" + state.Alarm);
        _title.Tint(color);
        var safe = AlarmSystem.Sheltered(state);
        _count.Text = Text.T(safe == state.Colonists.Count ? "ALARM_ALL_SAFE" : "ALARM_COUNT", safe, state.Colonists.Count);
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        _time += delta;
        _glow.Modulate = AlarmBar.ColorOf(_session.Sim.State.Alarm) with { A = 0.6f + 0.3f * Mathf.Sin((float)_time * 3.2f) };
    }
}
