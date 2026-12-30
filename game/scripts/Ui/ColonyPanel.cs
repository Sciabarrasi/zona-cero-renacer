using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.Ui;

/// <summary>How stable the colony is and why, what the technicians do first and the state of every colonist.</summary>
public sealed partial class ColonyPanel : PanelContainer
{
    private readonly Dictionary<JobType, Label> _priorities = [];
    private readonly List<(Button Button, TextureRect Role, Label Doing, Label Dose, int[] Id)> _lines = [];
    private readonly Dictionary<Role, Label> _roles = [];
    private RowList _stability = null!;
    private GameSession _session = null!;
    private VBoxContainer _list = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        CustomMinimumSize = new Vector2(640, 0);
        var box = new VBoxContainer().Into(this);
        var header = new HBoxContainer().Into(box);
        var title = Make.Label(Text.T("COLONY_TITLE"), 20).Into(header);
        title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Make.Button("×", () => session.Hud.ToggleColony()).Into(header);

        var columns = new HBoxContainer().Into(box);
        columns.AddThemeConstantOverride("separation", 22);
        _stability = new RowList { FontSize = 13 }.Into(Column("STABILITY"));
        var right = Column("COLONY_PRIORITIES");
        foreach (var job in new[] { JobType.Repair, JobType.Build, JobType.Operate })
        {
            var line = new HBoxContainer().Into(right);
            Make.Label(Text.T("JOB_" + job)).Into(line).SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _priorities[job] = Make.Stepper(line, 56, by => { session.Sim.SetPriority(job, session.Sim.State.Priorities[job] + by); Refresh(); });
        }
        Make.Label(Text.T("COLONY_ROLES"), 15, ThemeFactory.Accent).Into(right);
        var grid = new GridContainer { Columns = 2, SizeFlagsHorizontal = SizeFlags.ExpandFill }.Into(right);
        foreach (var role in Roles.All)
        {
            var line = new HBoxContainer { TooltipText = Text.T("ROLE_" + role + "_DESC"), MouseFilter = MouseFilterEnum.Stop, SizeFlagsHorizontal = SizeFlags.ExpandFill }.Into(grid);
            Make.Image(Roles.Icon(role), 18, Roles.Suit(role)).Into(line);
            Make.Label(Text.T("ROLE_" + role), 13).Into(line).SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _roles[role] = Make.Label(size: 13).Into(line);
        }

        Make.Label(Text.T("COLONY_LIST"), 15, ThemeFactory.Accent).Into(box);
        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 175), HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        }.Into(box);
        _list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }.Into(scroll);
        _list.AddThemeConstantOverride("separation", 3);

        VBoxContainer Column(string key)
        {
            var column = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }.Into(columns);
            Make.Label(Text.T(key), 15, ThemeFactory.Accent).Into(column);
            Make.Label(Text.T(key + "_HINT"), 13, ThemeFactory.Muted, wrap: true).Into(column);
            return column;
        }
    }

    public void Refresh()
    {
        if (!Visible) return;
        var state = _session.Sim.State;
        foreach (var (job, label) in _priorities) label.Text = Text.T("PRIORITY_" + state.Priorities[job]);
        foreach (var (role, count) in _roles) count.Text = state.Colonists.Count(c => c.Role == role).ToString();
        ShowStability(state);

        while (_lines.Count < state.Colonists.Count) AddLine();
        for (var i = 0; i < _lines.Count; i++)
        {
            var (button, role, doing, dose, id) = _lines[i];
            button.Visible = i < state.Colonists.Count;
            if (i >= state.Colonists.Count) continue;
            var c = state.Colonists[i];
            id[0] = c.Id;
            button.Text = c.Name;
            role.Texture = Make.Icon(Roles.Icon(c.Role));
            role.Modulate = Roles.Suit(c.Role);
            role.TooltipText = Text.T("ROLE_" + c.Role);
            doing.Text = $"{Text.T("ROLE_" + c.Role)} · {SelectionPanel.Doing(state, c)}";
            doing.Tint(HealthSystem.Bedridden(state, c) ? ThemeFactory.Danger : ThemeFactory.Muted);
            dose.Text = Text.T("RADIATION_SHORT", Text.Whole(c.Radiation * 100));
            dose.Tint(SelectionPanel.RadiationColor(state, c));
        }
    }

    /// <summary>The level, where it is heading and how much each thing contributes, the worst ones first.</summary>
    private void ShowStability(GameState state)
    {
        var level = StabilitySystem.LevelOf(state);
        var target = StabilitySystem.Target(state);
        var trend = target > state.Stability + 1 ? "STABILITY_UP" : target < state.Stability - 1 ? "STABILITY_DOWN" : "STABILITY_STEADY";
        var rows = new List<Row>
        {
            new($"{Text.T("STABILITY_" + level)} · {Text.T(trend)}", Text.Whole(state.Stability), StabilityColor(level), state.Stability / 100),
        };
        rows.AddRange(state.Config.Balance.Stability.Weights
            .Select(w => (w.Key, w.Value, Now: StabilitySystem.ValueOf(state, w.Key))).OrderBy(f => f.Value * (f.Now - 1))
            .Select(f => new Row(Text.T("FACTOR_" + f.Key), Text.T("STABILITY_POINTS", Text.Whole(f.Value * f.Now + 0.5), f.Value),
                f.Now < 0.4 ? ThemeFactory.Danger : f.Now < 0.8 ? ThemeFactory.Warm : ThemeFactory.Accent)));
        if (state.Shock >= 1) rows.Add(new(Text.T("STABILITY_SHOCK"), "−" + Text.Whole(state.Shock), ThemeFactory.Danger));
        _stability.Show(rows);
    }

    public static Color StabilityColor(StabilityLevel level) => level switch
    {
        StabilityLevel.Bad => ThemeFactory.Danger,
        StabilityLevel.Unstable => new Color("ff9a5c"),
        StabilityLevel.Fair => ThemeFactory.Warm,
        StabilityLevel.Good => ThemeFactory.Accent,
        _ => new Color("8fe8ff"),
    };

    private void AddLine()
    {
        var id = new[] { -1 };
        var button = Make.Button("", () => _session.Select(new Selection(SelectionKind.Colonist, id[0]))).Into(_list);
        button.Alignment = HorizontalAlignment.Left;
        button.AddThemeFontSizeOverride("font_size", 14);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(button);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 8);
        new Control { CustomMinimumSize = new Vector2(150, 0), MouseFilter = MouseFilterEnum.Ignore }.Into(line);
        var role = Make.Image("build", 18).Into(line);
        var doing = Make.Label(size: 13, color: ThemeFactory.Muted).Into(line);
        doing.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        doing.ClipText = true;
        var dose = Make.Label(size: 13).Into(line);
        _lines.Add((button, role, doing, dose, id));
    }
}
