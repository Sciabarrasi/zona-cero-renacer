using Godot;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>
/// A button with the current objective and its progress. Pressed, it opens the short, medium and long-term ones. Below,
/// the current problems as small notices that explain themselves when hovered.
/// </summary>
public sealed partial class ObjectivesPanel : VBoxContainer
{
    private const float ButtonWidth = 232, PanelWidth = 260;

    private static readonly Dictionary<AlertType, string> AlertIcons = new()
    {
        [AlertType.NoWater] = "water", [AlertType.LowWater] = "water", [AlertType.NoFood] = "food", [AlertType.LowFood] = "food",
        [AlertType.LowPower] = "energy", [AlertType.NightReserve] = "moon", [AlertType.WasteOverflow] = "waste", [AlertType.WasteHigh] = "waste",
        [AlertType.Disconnected] = "link", [AlertType.NoWorkers] = "worker",
        [AlertType.Ill] = "medic", [AlertType.HighRadiation] = "radiation", [AlertType.LowProtein] = "meat",
        [AlertType.Raid] = "raid", [AlertType.NoWeapons] = "weapons", [AlertType.NoMedicine] = "medicine", [AlertType.Rain] = "rain",
        [AlertType.Broken] = "bolt_off", [AlertType.NoSpares] = "spares", [AlertType.NoBeds] = "bed",
    };

    private sealed record Entry(VBoxContainer Box, Label Title, Label Hint, ProgressBar Bar, Label Reward);

    private readonly Dictionary<ObjectiveTrack, Entry> _entries = [];
    private readonly List<(PanelContainer Panel, TextureRect Icon, Label Text)> _alerts = [];
    private GameSession _session = null!;
    private Button _button = null!;
    private Label _title = null!, _count = null!, _progress = null!, _done = null!;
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
        Make.Label(Text.T("OBJECTIVES"), 11, ThemeFactory.Accent).Into(head).SizeFlagsHorizontal = SizeFlags.ExpandFill;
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
        _panel.Visible = false;
        _panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 8, ThemeFactory.Line, 1, 10, 8));
        var list = new VBoxContainer().Into(_panel);
        foreach (var track in Enum.GetValues<ObjectiveTrack>())
        {
            var main = track == ObjectiveTrack.Short;
            var box = new VBoxContainer().Into(list);
            box.AddThemeConstantOverride("separation", 1);
            Make.Label(Text.T("TRACK_" + track), 11, ThemeFactory.Accent).Into(box);
            var title = Make.Label(size: main ? 14 : 13, wrap: true).Into(box);
            var hint = Make.Label(size: 12, color: ThemeFactory.Muted, wrap: true).Into(box);
            // Without a width, a text that wraps asks for a very tall panel until the first layout.
            title.CustomMinimumSize = hint.CustomMinimumSize = new Vector2(PanelWidth - 22, 0);
            hint.Visible = main;
            var bar = new ProgressBar { Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 5), MouseFilter = MouseFilterEnum.Ignore }.Into(box);
            var reward = Make.Label(size: 11, color: ThemeFactory.Warm, wrap: true).Into(box);
            _entries[track] = new Entry(box, title, hint, bar, reward);
        }
        _done = Make.Label(Text.T("OBJECTIVES_ALL_DONE"), 13, ThemeFactory.Accent, wrap: true).Into(list);

        _notices = new HFlowContainer { MouseFilter = MouseFilterEnum.Ignore, CustomMinimumSize = new Vector2(PanelWidth, 0) }.Into(this);
        _notices.AddThemeConstantOverride("h_separation", 5);
        _notices.AddThemeConstantOverride("v_separation", 5);
    }

    public void Refresh()
    {
        var state = _session.Sim.State;
        var active = ObjectiveSystem.Active(state).ToDictionary(o => o.Track);
        _count.Text = $"{state.CompletedObjectives.Count}/{state.Config.Objectives.Count}";
        // What there is to do now or, when nothing urgent is left, the next thing.
        var current = active.Values.OrderBy(o => o.Track).FirstOrDefault();
        _title.Text = Text.T(current is null ? "OBJECTIVES_DONE_SHORT" : "OBJECTIVE_" + current.Id);
        _progress.Text = current is { Target: > 1 } ? Steps(current) : "";
        _bar.MaxValue = current?.Target ?? 1;
        _bar.Value = current is null ? 1 : Progress(current);

        if (Open)
        {
            _done.Visible = active.Count == 0;
            foreach (var (track, entry) in _entries)
            {
                entry.Box.Visible = active.TryGetValue(track, out var objective);
                if (objective is null) continue;
                entry.Title.Text = Name(objective);
                entry.Hint.Text = Text.T("OBJECTIVE_" + objective.Id + "_HINT");
                entry.Bar.MaxValue = objective.Target;
                entry.Bar.Value = Progress(objective);
                entry.Bar.Visible = objective.Target > 1;
                entry.Reward.Visible = objective.Reward.Count > 0;
                entry.Reward.Text = Text.T("REWARD", ToolController.CostText(objective.Reward));
            }
            _panel.ResetSize();
        }
        RefreshAlerts();

        double Progress(ObjectiveDef o) => Math.Min(ObjectiveSystem.Progress(state, o), o.Target);
        string Steps(ObjectiveDef o) => $"{Text.Whole(Progress(o))}/{Text.Whole(o.Target)}";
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
