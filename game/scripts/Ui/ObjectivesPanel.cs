using Godot;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>
/// During the tutorial, the card of the current step. When the base stands, a button with the current mission that opens the
/// rest of them; before that, without the tutorial, nothing. Below, the current problems as small notices that explain themselves when hovered.
/// </summary>
public sealed partial class ObjectivesPanel : VBoxContainer
{
    private const float ButtonWidth = 232, PanelWidth = 280;

    private static readonly Dictionary<AlertType, string> AlertIcons = new()
    {
        [AlertType.NoWater] = "water", [AlertType.LowWater] = "water", [AlertType.NoFood] = "food", [AlertType.LowFood] = "food",
        [AlertType.LowPower] = "energy", [AlertType.NightReserve] = "moon", [AlertType.WasteOverflow] = "waste", [AlertType.WasteHigh] = "waste",
        [AlertType.Disconnected] = "link", [AlertType.NoWorkers] = "worker", [AlertType.NoMinerPost] = "pick",
        [AlertType.WeakService] = "network", [AlertType.MineExhausted] = "pick", [AlertType.MineRunningOut] = "ore", [AlertType.NoContainers] = "container",
        [AlertType.Ill] = "medic", [AlertType.HighRadiation] = "radiation", [AlertType.LowProtein] = "meat",
        [AlertType.Raid] = "raid", [AlertType.NoWeapons] = "weapons", [AlertType.NoMedicine] = "medicine", [AlertType.Rain] = "rain",
        [AlertType.Broken] = "bolt_off", [AlertType.NoSpares] = "spares", [AlertType.NoBeds] = "bed", [AlertType.NoPureOxygen] = "oxygen",
    };

    private sealed record Entry(VBoxContainer Box, Label Title, Label Hint, ProgressBar Bar, Label Reward);

    /// <summary>For each track, as many as can be active at the same time.</summary>
    private readonly Dictionary<ObjectiveTrack, (Control Box, List<Entry> Entries)> _tracks = [];
    private readonly List<(PanelContainer Panel, TextureRect Icon, Label Text)> _alerts = [];
    private GameSession _session = null!;
    private Button _button = null!;
    private Label _heading = null!, _title = null!, _count = null!, _progress = null!, _done = null!;
    private HBoxContainer _help = null!;
    private ProgressBar _bar = null!;
    private PanelContainer _panel = null!;
    private HFlowContainer _notices = null!;

    public bool Open
    {
        get => _panel.Visible;
        set
        {
            _panel.Visible = value;
            _button.SetPressedNoSignal(value);
            Refresh();
        }
    }

    public void Setup(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        _button = Make.Button("", () => Open = !Open, tooltip: Text.T("OBJECTIVES_HINT")).Into(this);
        _button.ToggleMode = true;
        _button.CustomMinimumSize = new Vector2(ButtonWidth, 46);
        _button.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(_button);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 6);
        Make.Image("objective", 22, ThemeFactory.Accent).Into(line);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
        texts.AddThemeConstantOverride("separation", 0);
        var head = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(texts);
        _heading = Make.Label(size: 11, color: ThemeFactory.Accent).Into(head);
        _heading.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _count = Make.Label(size: 11, color: ThemeFactory.Muted).Into(head);
        var now = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(texts);
        _title = Make.Label(size: 12).Into(now);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _progress = Make.Label(size: 12, color: ThemeFactory.Warm).Into(now);
        _title.ClipText = true;
        _title.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        _bar = new ProgressBar { Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 3), MouseFilter = MouseFilterEnum.Ignore }.Into(texts);

        _panel = Make.Panel(PanelWidth).Into(this);
        _panel.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        // The tutorial starts explaining itself.
        _panel.Visible = session.Sim.State.Tutorial;
        _button.SetPressedNoSignal(_panel.Visible);
        _panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 8, ThemeFactory.Line, 1, 10, 8));
        var list = new VBoxContainer().Into(_panel);
        foreach (var track in Enum.GetValues<ObjectiveTrack>())
        {
            var section = new VBoxContainer().Into(list);
            Make.Label(Text.T("TRACK_" + track), 11, ThemeFactory.Accent).Into(section).Visible = track != ObjectiveTrack.Tutorial;
            var entries = new List<Entry>();
            for (var i = 0; i < (track == ObjectiveTrack.Short ? session.Sim.State.Config.Balance.Missions.ShortAtOnce : 1); i++)
            {
                var box = new VBoxContainer().Into(section);
                box.AddThemeConstantOverride("separation", 1);
                var title = Make.Label(size: track == ObjectiveTrack.Tutorial ? 15 : 13, wrap: true).Into(box);
                var hint = Make.Label(size: track == ObjectiveTrack.Tutorial ? 13 : 12, color: ThemeFactory.Muted, wrap: true).Into(box);
                // Without a width, a text that wraps asks for a very tall panel until the first layout.
                title.CustomMinimumSize = hint.CustomMinimumSize = new Vector2(PanelWidth - 22, 0);
                var bar = new ProgressBar { Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 5), MouseFilter = MouseFilterEnum.Ignore }.Into(box);
                var reward = Make.Label(size: 11, color: ThemeFactory.Warm, wrap: true).Into(box);
                entries.Add(new Entry(box, title, hint, bar, reward));
            }
            _tracks[track] = (section, entries);
        }
        _help = new HBoxContainer().Into(list);
        Make.Button(Text.T("TUTORIAL_SHOW"), session.ShowStep, "select", Text.T("TUTORIAL_SHOW_HINT")).Into(_help).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Make.Button(Text.T("TUTORIAL_SKIP"), session.SkipTutorial, tooltip: Text.T("TUTORIAL_SKIP_HINT")).Into(_help);
        foreach (var button in _help.GetChildren().OfType<Button>()) button.AddThemeFontSizeOverride("font_size", 13);
        _done = Make.Label(Text.T("OBJECTIVES_ALL_DONE"), 13, ThemeFactory.Accent, wrap: true).Into(list);

        _notices = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(PanelWidth, 0) }.Into(this);
        _notices.AddThemeConstantOverride("h_separation", 5);
        _notices.AddThemeConstantOverride("v_separation", 5);
    }

    public void Refresh()
    {
        var state = _session.Sim.State;
        var active = ObjectiveSystem.Active(state).ToList();
        // Without the tutorial there is nothing to ask for until the base stands.
        _button.Visible = state.Tutorial || ObjectiveSystem.MissionsOpen(state);
        if (!_button.Visible) Hide();
        var all = (state.Tutorial ? ObjectiveSystem.Steps(state) : ObjectiveSystem.Missions(state)).ToList();
        _heading.Text = Text.T(state.Tutorial ? "TRACK_Tutorial" : "OBJECTIVES");
        _count.Text = $"{all.Count(o => state.CompletedObjectives.Contains(o.Id))}/{all.Count}";
        _help.Visible = state.Tutorial;
        // What there is to do now or, when nothing urgent is left, the next thing.
        var current = active.FirstOrDefault();
        _title.Text = Text.T(current is null ? "OBJECTIVES_DONE_SHORT" : "OBJECTIVE_" + current.Id);
        _progress.Text = current is { Target: > 1 } ? Steps(current) : "";
        _bar.MaxValue = current?.Target ?? 1;
        _bar.Value = current is null ? 1 : Progress(current);

        if (Open)
        {
            _done.Visible = active.Count == 0;
            foreach (var (track, (section, entries)) in _tracks)
            {
                var objectives = active.Where(o => o.Track == track).ToList();
                section.Visible = objectives.Count > 0;
                for (var i = 0; i < entries.Count; i++) Show(entries[i], i < objectives.Count ? objectives[i] : null);
            }
            _panel.ResetSize();
        }
        RefreshAlerts();

        void Hide()
        {
            _panel.Visible = false;
            _button.SetPressedNoSignal(false);
        }
        void Show(Entry entry, ObjectiveDef? objective)
        {
            entry.Box.Visible = objective is not null;
            if (objective is null) return;
            entry.Title.Text = Name(objective);
            entry.Hint.Text = Text.T("OBJECTIVE_" + objective.Id + "_HINT");
            entry.Bar.MaxValue = objective.Target;
            entry.Bar.Value = Progress(objective);
            entry.Bar.Visible = objective.Target > 1;
            entry.Reward.Visible = objective.Reward.Count > 0;
            entry.Reward.Text = Text.T("REWARD", ToolController.CostText(objective.Reward));
        }

        double Progress(ObjectiveDef o) => Math.Min(ObjectiveSystem.Progress(state, o), o.Target);
        // Of the building site, how much of what is needed.
        string Steps(ObjectiveDef o) => o.Condition is ObjectiveCondition.SiteMeasured or ObjectiveCondition.SiteCleaned
            ? $"{Text.Whole(Math.Floor(100 * Progress(o) / o.Target))} %" : $"{Text.Whole(Progress(o))}/{Text.Whole(o.Target)}";
        string Name(ObjectiveDef o) => o.Target > 1
            ? $"{Text.T("OBJECTIVE_" + o.Id)} ({Steps(o)})" : Text.T("OBJECTIVE_" + o.Id);
    }

    /// <summary>What is serious, in words; the rest, an icon and a number.</summary>
    private void RefreshAlerts()
    {
        var alerts = _session.Sim.Alerts;
        while (_alerts.Count < alerts.Count)
        {
            var panel = new PanelContainer { MouseFilter = MouseFilterEnum.Stop }.Into(_notices);
            var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(panel);
            line.AddThemeConstantOverride("separation", 4);
            var icon = Make.Image("alert", 17).Into(line);
            _alerts.Add((panel, icon, Make.Label(size: 12).Into(line)));
        }
        for (var i = 0; i < _alerts.Count; i++)
        {
            var (panel, icon, text) = _alerts[i];
            panel.Visible = i < alerts.Count;
            if (i >= alerts.Count) continue;
            var (alert, message) = (alerts[i], Text.T("ALERT_" + alerts[i].Type, alerts[i].Count));
            var color = alert.Critical ? ThemeFactory.Danger : ThemeFactory.Warm;
            icon.Texture = Make.Icon(AlertIcons[alert.Type]);
            icon.Modulate = color;
            text.Text = alert.Critical ? message : alert.Count > 0 ? alert.Count.ToString() : "!";
            panel.TooltipText = message;
            panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 7, color, alert.Critical ? 2 : 1, 7, 3));
        }
    }
}
