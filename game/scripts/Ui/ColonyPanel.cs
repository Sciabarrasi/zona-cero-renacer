using Godot;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.Ui;

/// <summary>Work priorities, which the player decides, and state of every colonist.</summary>
public sealed partial class ColonyPanel : PanelContainer
{
    private readonly Dictionary<JobType, Label> _priorities = [];
    private readonly List<(Button Button, Label Doing, Label Dose, int[] Id)> _lines = [];
    private GameSession _session = null!;
    private VBoxContainer _list = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        CustomMinimumSize = new Vector2(470, 0);
        var box = new VBoxContainer().Into(this);
        var header = new HBoxContainer().Into(box);
        var title = Make.Label(Text.T("COLONY_TITLE"), 20).Into(header);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Make.Button("×", () => session.Hud.ToggleColony()).Into(header);

        Make.Label(Text.T("COLONY_PRIORITIES"), 15, ThemeFactory.Accent).Into(box);
        Make.Label(Text.T("COLONY_PRIORITIES_HINT"), 13, ThemeFactory.Muted, wrap: true).Into(box);
        foreach (var job in new[] { JobType.Build, JobType.Operate, JobType.Clean })
        {
            var line = new HBoxContainer().Into(box);
            var name = Make.Label(Text.T("JOB_" + job)).Into(line);
            name.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            Make.Button("−", () => Change(job, -1)).Into(line).CustomMinimumSize = new Vector2(36, 0);
            var value = _priorities[job] = Make.Label().Into(line);
            value.CustomMinimumSize = new Vector2(80, 0);
            value.HorizontalAlignment = HorizontalAlignment.Center;
            Make.Button("+", () => Change(job, 1)).Into(line).CustomMinimumSize = new Vector2(36, 0);
        }

        Make.Label(Text.T("COLONY_LIST"), 15, ThemeFactory.Accent).Into(box);
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 270), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        }.Into(box);
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }.Into(scroll);
        _list.AddThemeConstantOverride("separation", 3);
    }

    public void Refresh()
    {
        if (!Visible) return;
        var state = _session.Sim.State;
        foreach (var (job, label) in _priorities) label.Text = Text.T("PRIORITY_" + state.Priorities[job]);

        while (_lines.Count < state.Colonists.Count) AddLine();
        for (var i = 0; i < _lines.Count; i++)
        {
            var (button, doing, dose, id) = _lines[i];
            button.Visible = i < state.Colonists.Count;
            if (i >= state.Colonists.Count) continue;
            var c = state.Colonists[i];
            id[0] = c.Id;
            button.Text = c.Name;
            doing.Text = SelectionPanel.Doing(state, c);
            dose.Text = Text.T("DOSE_MSV", Text.Whole(c.Dose));
            dose.Tint(SelectionPanel.DoseColor(state, c));
        }
    }

    private void AddLine()
    {
        var id = new[] { -1 };
        var button = Make.Button("", () => _session.Select(new Selection(SelectionKind.Colonist, id[0]))).Into(_list);
        button.Alignment = HorizontalAlignment.Left;
        button.AddThemeFontSizeOverride("font_size", 14);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(button);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 8);
        new Control { CustomMinimumSize = new Vector2(135, 0), MouseFilter = MouseFilterEnum.Ignore }.Into(line);
        var doing = Make.Label(size: 13, color: ThemeFactory.Muted).Into(line);
        doing.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        doing.ClipText = true;
        var dose = Make.Label(size: 13).Into(line);
        _lines.Add((button, doing, dose, id));
    }

    private void Change(JobType job, int by)
    {
        _session.Sim.SetPriority(job, _session.Sim.State.Priorities[job] + by);
        Refresh();
    }
}
