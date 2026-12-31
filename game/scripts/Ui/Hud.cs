using Godot;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>Puts together the interface of a game in progress and refreshes it a few times per second.</summary>
public sealed partial class Hud : CanvasLayer
{
    private const double RefreshSeconds = 0.2;
    private const double ToastSeconds = 5;
    private const int MaxToasts = 3;

    private readonly List<(Control Node, double Until)> _toasts = [];
    private GameSession _session = null!;
    public MineMarks MineMarks { get; private set; } = null!;
    private Control _root = null!;
    private TopBar _topBar = null!;
    private ObjectivesPanel _objectives = null!;
    private ToolBar _toolBar = null!;
    private SelectionPanel _selection = null!;
    private ColonyPanel _colony = null!;
    private StatePanel _state = null!;
    private SpeedBar _speed = null!;
    private AlarmBar _alarm = null!;
    private AlarmBanner _banner = null!;
    private VBoxContainer _toastList = null!;
    private PanelContainer _tips = null!;
    private RowList _tipRows = null!;
    private Label _paused = null!;
    private Control? _modal;
    private double _refresh, _time;

    public bool ColonyOpen => _colony.Visible;
    public bool StateOpen => _state.Visible;

    public void Setup(GameSession session)
    {
        _session = session;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = GetTree().Root.Theme }.Into(this);
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        // Behind everything else.
        new NetworkMarks().Into(_root).Setup(session);
        MineMarks = new MineMarks().Into(_root);
        MineMarks.Setup(session);
        _objectives = new ObjectivesPanel().Into(_root);
        _objectives.Setup(session);
        _objectives.Position = new Vector2(8, 50);

        _toolBar = new ToolBar().Into(_root);
        _colony = new ColonyPanel { Visible = false }.Into(_root);
        _state = new StatePanel { Visible = false }.Into(_root);
        _toolBar.Setup(session);
        Anchor(_toolBar, Control.LayoutPreset.CenterBottom, Control.GrowDirection.Both, Control.GrowDirection.Begin, new Vector2(0, -10));

        _selection = new SelectionPanel { Visible = false }.Into(_root);
        _selection.Setup(session);
        Anchor(_selection, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End, new Vector2(-8, 50));

        _colony.Setup(session);
        Anchor(_colony, Control.LayoutPreset.Center, Control.GrowDirection.Both, Control.GrowDirection.Both, Vector2.Zero);
        _state.Setup(session);
        Anchor(_state, Control.LayoutPreset.Center, Control.GrowDirection.Both, Control.GrowDirection.Both, Vector2.Zero);

        var corner = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }.Into(_root);
        _alarm = new AlarmBar { Visible = false }.Into(corner);
        _alarm.Setup(session);
        _speed = new SpeedBar().Into(corner);
        _speed.Setup(session);
        Anchor(corner, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin, new Vector2(-10, -10));

        _toastList = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }.Into(_root);
        Anchor(_toastList, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End, new Vector2(0, 74));
        _banner = new AlarmBanner().Into(_toastList);
        _banner.Setup(session, _root);
        // In front of the notices.
        _root.MoveChild(_colony, -1);
        _root.MoveChild(_state, -1);

        _paused = Make.Label(Text.T("PAUSED"), 16, ThemeFactory.Warm).Into(_root);
        Anchor(_paused, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End, new Vector2(0, 48));
        _paused.AddThemeConstantOverride("outline_size", 6);
        _paused.AddThemeColorOverride("font_outline_color", Colors.Black);

        _topBar = new TopBar().Into(_root);
        _topBar.Setup(session, _root);
        _topBar.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopWide);

        _tips = Make.Panel().Into(_root);
        _tips.MouseFilter = Control.MouseFilterEnum.Ignore;
        _tips.AddThemeStyleboxOverride("panel", ThemeFactory.Box(new Color(0.06f, 0.075f, 0.07f, 0.94f), 6, ThemeFactory.Line, 1, 7, 4));
        _tipRows = new RowList { FontSize = 12 }.Into(_tips);
        RefreshNow();
        if (session.Sim.State.GameOver) ShowGameOver();
    }

    public override void _Process(double delta)
    {
        _time += delta;
        _refresh -= delta;
        if (_refresh <= 0)
        {
            _refresh = RefreshSeconds;
            _topBar.Refresh();
            _objectives.Refresh();
            _toolBar.Refresh();
            _selection.Refresh();
            _colony.Refresh();
            _state.Refresh();
            _speed.Refresh();
            _alarm.Refresh();
            _banner.Refresh();
        }
        _paused.Visible = _session.Speed == 0 && _modal is null;
        ShowTips();
        while (_toasts.Count > 0 && (_toasts[0].Until < _time || _toasts.Count > MaxToasts))
        {
            _toasts[0].Node.QueueFree();
            _toasts.RemoveAt(0);
        }
    }

    public void RefreshNow() => _refresh = 0;

    public void Toast(string text, string icon)
    {
        var panel = Make.Panel().Into(_toastList);
        const int size = 13;
        panel.MouseFilter = Control.MouseFilterEnum.Ignore;
        panel.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 8, icon == "alert" ? ThemeFactory.Danger : ThemeFactory.Accent, 1, 9, 4));
        var line = new HBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }.Into(panel);
        Make.Image(icon, 17, icon == "alert" ? ThemeFactory.Danger : ThemeFactory.Accent).Into(line);
        Make.Label(text, size).Into(line);
        _toasts.Add((panel, _time + ToastSeconds));
    }

    public void ToggleBuildMenu() => _toolBar.MenuOpen = !_toolBar.MenuOpen;

    public void ToggleObjectives()
    {
        if (_session.Sim.State.Tutorial || ObjectiveSystem.MissionsOpen(_session.Sim.State)) _objectives.Open = !_objectives.Open;
        else Toast(Text.T("MISSIONS_NOT_YET"), "objective");
    }

    public void ToggleColony()
    {
        _colony.Visible = !_colony.Visible;
        _state.Visible = false;
        RefreshNow();
    }

    public void ToggleState()
    {
        if (_state.Visible) _state.Visible = false;
        else ShowState(StateTab.Milestones);
        RefreshNow();
    }

    public void ShowState(StateTab tab)
    {
        _colony.Visible = _toolBar.MenuOpen = false;
        _state.Open(tab);
        RefreshNow();
    }

    public string Describe(BuildingDef def) => _toolBar.Describe(def);

    /// <summary>Closes the panel in front, if there is one.</summary>
    public bool CloseTopPanel()
    {
        if (_state.Visible) { _state.Visible = false; return true; }
        if (_colony.Visible) { _colony.Visible = false; return true; }
        // The card of the tutorial stays: there, the key is for dropping the tool.
        if (_objectives.Open && !_session.Sim.State.Tutorial) { _objectives.Open = false; return true; }
        if (_toolBar.MenuOpen && _session.Tools.Current != Tool.Build) { _toolBar.MenuOpen = false; return true; }
        return false;
    }

    public bool MenuOpen => _toolBar.MenuOpen;

    public void ShowBuilding(BuildingDef def) => _toolBar.Choose(def);

    /// <summary>The base stands: the story begins, and with it the missions.</summary>
    public void AnnounceMissions()
    {
        _objectives.Open = false; // The card of the tutorial has done its job.
        var box = Announce("objective", "MISSIONS_TITLE", Text.T("MISSIONS_TEXT"));
        Make.Button(Text.T("MISSIONS_OPEN"), () => { CloseModal(); _objectives.Open = true; }, "objective").Into(box);
        Make.Button(Text.T("MISSIONS_LATER"), CloseModal).Into(box);
    }

    /// <summary>What can be done from now on with the security centre, key by key.</summary>
    public void AnnounceAlarm()
    {
        var box = Announce("shield", "ALARM_READY_TITLE", Text.T("ALARM_READY_TEXT"));
        foreach (var level in new[] { AlarmLevel.Yellow, AlarmLevel.Orange, AlarmLevel.Red, AlarmLevel.None })
        {
            var line = new HBoxContainer().Into(box);
            line.AddThemeConstantOverride("separation", 10);
            var key = new PanelContainer { CustomMinimumSize = new Vector2(30, 30), SizeFlagsVertical = Control.SizeFlags.ShrinkCenter }.Into(line);
            key.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Raised, 6, AlarmBar.ColorOf(level), 2, 4, 2));
            Make.Label(AlarmBar.KeyOf(level).ToString(), 16).Into(key).HorizontalAlignment = HorizontalAlignment.Center;
            Make.Image(AlarmBar.IconOf(level), 24, AlarmBar.ColorOf(level)).Into(line);
            var texts = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill }.Into(line);
            texts.AddThemeConstantOverride("separation", 0);
            Make.Label(Text.T("ALARM_" + level), 15, AlarmBar.ColorOf(level)).Into(texts);
            Make.Label(Text.T("ALARM_" + level + "_DESC"), 13, ThemeFactory.Muted, wrap: true).Into(texts).CustomMinimumSize = new Vector2(370, 0);
        }
        Make.Button(Text.T("ALARM_READY_OK"), CloseModal, "check").Into(box);
    }

    /// <summary>The State recognises something for the first time: what its points are for.</summary>
    public void AnnounceState(int milestones)
    {
        var box = Announce("medal", "STATE_NEWS_TITLE", Text.T(milestones == 1 ? "STATE_NEWS_ONE" : "STATE_NEWS_MANY", milestones, _session.Sim.State.StatePoints));
        foreach (var (icon, key) in new[] { ("helicopter", "STATE_NEWS_SUPPLIES"), ("blueprint", "STATE_NEWS_BLUEPRINTS") })
        {
            var line = new HBoxContainer().Into(box);
            line.AddThemeConstantOverride("separation", 10);
            Make.Image(icon, 24, ThemeFactory.Warm).Into(line);
            Make.Label(Text.T(key), 14, wrap: true).Into(line).CustomMinimumSize = new Vector2(424, 0);
        }
        Make.Button(Text.T("STATE_NEWS_OPEN"), () => { CloseModal(); ShowState(StateTab.Milestones); }, "state").Into(box);
        Make.Button(Text.T("MISSIONS_LATER"), CloseModal).Into(box);
    }

    private VBoxContainer Announce(string icon, string title, string text)
    {
        CloseModal();
        var box = OpenModal(Text.T(title));
        var image = Make.Image(icon, 44, ThemeFactory.Accent).Into(box);
        box.MoveChild(image, 0);
        Make.Label(text, 15, wrap: true).Into(box).CustomMinimumSize = new Vector2(460, 0);
        return box;
    }

    public void OpenPauseMenu()
    {
        if (_modal is not null) return;
        var box = OpenModal(Text.T("PAUSE_TITLE"));
        Make.Button(Text.T("PAUSE_RESUME"), CloseModal, "play").Into(box);
        Make.Button(Text.T("PAUSE_SAVE"), () => _session.Save(manual: true), "save").Into(box);
        new VolumeControls(_session.Settings).Into(box);
        Make.Label(Text.T("PAUSE_CONTROLS"), 15, ThemeFactory.Accent).Into(box);
        Make.Label(Text.T("CONTROLS_TEXT"), 13, ThemeFactory.Muted).Into(box);
        Make.Button(Text.T("PAUSE_TO_MENU"), _session.Exit).Into(box);
    }

    public void ShowGameOver()
    {
        if (_modal is not null) CloseModal();
        var box = OpenModal(Text.T("GAMEOVER_TITLE"));
        var text = Make.Label(Text.T("GAMEOVER_TEXT", Text.Number(_session.Sim.State.Grid.ReclaimedPercent)), 15, wrap: true).Into(box);
        text.CustomMinimumSize = new Vector2(380, 0);
        Make.Button(Text.T("GAMEOVER_MENU"), _session.Exit).Into(box);
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_modal is null || !@event.IsActionPressed(InputActions.Cancel) || _session.Sim.State.GameOver) return;
        CloseModal();
        GetViewport().SetInputAsHandled();
    }

    private VBoxContainer OpenModal(string title)
    {
        _session.Interrupted = true;
        var shade = new ColorRect { Color = new Color(0, 0, 0, 0.55f) }.Into(_root);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer().Into(shade);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var box = new VBoxContainer().Into(Make.Panel(400).Into(center));
        box.AddThemeConstantOverride("separation", 9);
        Make.Label(title, 24).Into(box).HorizontalAlignment = HorizontalAlignment.Center;
        _modal = shade;
        return box;
    }

    public void CloseModal()
    {
        if (_modal is null) return;
        _modal.QueueFree();
        _modal = null;
        _session.Interrupted = false;
    }

    private void ShowTips()
    {
        var tips = _session.Tools.Tips;
        _tips.Visible = tips.Count > 0 && _modal is null;
        if (!_tips.Visible) return;
        _tipRows.Show(tips.Select(t => new Row(t.Text, Color: t.Bad ? ThemeFactory.Danger : ThemeFactory.Ink)).ToList());
        _tips.CustomMinimumSize = new Vector2(Math.Clamp(tips.Max(t => t.Text.Length) * 6.6f + 18, 60, 330), 0);
        _tips.ResetSize();
        var mouse = _session.Tools.Pointer ?? _root.GetLocalMousePosition();
        var position = mouse + new Vector2(22, 18);
        if (position.X + _tips.Size.X > _root.Size.X) position.X = mouse.X - _tips.Size.X - 14;
        if (position.Y + _tips.Size.Y > _root.Size.Y) position.Y = mouse.Y - _tips.Size.Y - 14;
        _tips.Position = position;
    }

    private static void Anchor(Control control, Control.LayoutPreset preset, Control.GrowDirection x, Control.GrowDirection y, Vector2 offset)
    {
        control.SetAnchorsPreset(preset);
        control.GrowHorizontal = x;
        control.GrowVertical = y;
        control.OffsetLeft = control.OffsetRight = offset.X;
        control.OffsetTop = control.OffsetBottom = offset.Y;
    }
}
