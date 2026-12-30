using Godot;

namespace ZonaCero.Game.Ui;

/// <summary>Puts together the interface of a game in progress and refreshes it a few times per second.</summary>
public sealed partial class Hud : CanvasLayer
{
    private const double RefreshSeconds = 0.2;
    private const double ToastSeconds = 5;
    private const int MaxToasts = 3;

    private readonly List<(Control Node, double Until)> _toasts = [];
    private GameSession _session = null!;
    private Control _root = null!;
    private TopBar _topBar = null!;
    private ObjectivesPanel _objectives = null!;
    private ToolBar _toolBar = null!;
    private SelectionPanel _selection = null!;
    private ColonyPanel _colony = null!;
    private SpeedBar _speed = null!;
    private VBoxContainer _toastList = null!;
    private PanelContainer _tips = null!;
    private RowList _tipRows = null!;
    private Label _paused = null!;
    private Control? _modal;
    private double _refresh, _time;

    public bool ColonyOpen => _colony.Visible;

    public void Setup(GameSession session)
    {
        _session = session;
        _root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Theme = GetTree().Root.Theme }.Into(this);
        _root.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);

        _objectives = new ObjectivesPanel().Into(_root);
        _objectives.Setup(session);
        _objectives.Position = new Vector2(8, 50);

        _toolBar = new ToolBar().Into(_root);
        _colony = new ColonyPanel { Visible = false }.Into(_root);
        _toolBar.Setup(session);
        Anchor(_toolBar, Control.LayoutPreset.CenterBottom, Control.GrowDirection.Both, Control.GrowDirection.Begin, new Vector2(0, -10));

        _selection = new SelectionPanel { Visible = false }.Into(_root);
        _selection.Setup(session);
        Anchor(_selection, Control.LayoutPreset.TopRight, Control.GrowDirection.Begin, Control.GrowDirection.End, new Vector2(-8, 50));

        _colony.Setup(session);
        Anchor(_colony, Control.LayoutPreset.Center, Control.GrowDirection.Both, Control.GrowDirection.Both, Vector2.Zero);

        _speed = new SpeedBar().Into(_root);
        _speed.Setup(session);
        Anchor(_speed, Control.LayoutPreset.BottomRight, Control.GrowDirection.Begin, Control.GrowDirection.Begin, new Vector2(-10, -10));

        _toastList = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }.Into(_root);
        Anchor(_toastList, Control.LayoutPreset.CenterTop, Control.GrowDirection.Both, Control.GrowDirection.End, new Vector2(0, 74));
        _root.MoveChild(_colony, -1); // In front of the notices.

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
            _speed.Refresh();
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

    public void ToggleObjectives() => _objectives.Open = !_objectives.Open;

    public void ToggleColony()
    {
        _colony.Visible = !_colony.Visible;
        RefreshNow();
    }

    /// <summary>Closes the panel in front, if there is one.</summary>
    public bool CloseTopPanel()
    {
        if (_colony.Visible) { _colony.Visible = false; return true; }
        if (_objectives.Open) { _objectives.Open = false; return true; }
        if (_toolBar.MenuOpen && _session.Tools.Current != Tool.Build) { _toolBar.MenuOpen = false; return true; }
        return false;
    }

    public bool MenuOpen => _toolBar.MenuOpen;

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

    private void CloseModal()
    {
        _modal?.QueueFree();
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
        var mouse = _root.GetLocalMousePosition();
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
