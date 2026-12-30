using Godot;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>The short, medium and long-term objectives, and below them the current problems.</summary>
public sealed partial class ObjectivesPanel : VBoxContainer
{
    private static readonly Dictionary<AlertType, string> AlertIcons = new()
    {
        [AlertType.NoWater] = "water", [AlertType.LowWater] = "water", [AlertType.NoFood] = "food", [AlertType.LowFood] = "food",
        [AlertType.LowPower] = "energy", [AlertType.WasteOverflow] = "waste", [AlertType.WasteHigh] = "waste",
        [AlertType.Disconnected] = "link", [AlertType.NoWorkers] = "worker",
        [AlertType.Ill] = "medic", [AlertType.HighRadiation] = "radiation", [AlertType.LowProtein] = "meat",
        [AlertType.Raid] = "raid", [AlertType.NoWeapons] = "weapons", [AlertType.NoMedicine] = "medicine", [AlertType.Rain] = "rain",
        [AlertType.Broken] = "bolt_off", [AlertType.NoSpares] = "spares", [AlertType.NoBeds] = "bed",
    };

    private sealed record Entry(VBoxContainer Box, Label Title, Label Hint, ProgressBar Bar, Label Reward);

    private readonly Dictionary<ObjectiveTrack, Entry> _entries = [];
    private readonly List<(PanelContainer Panel, TextureRect Icon, Label Text)> _alerts = [];
    private GameSession _session = null!;
    private Label _done = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        CustomMinimumSize = new Vector2(286, 0);
        var list = new VBoxContainer().Into(Make.Panel(286).Into(this));
        foreach (var track in Enum.GetValues<ObjectiveTrack>())
        {
            var main = track == ObjectiveTrack.Short;
            var box = new VBoxContainer().Into(list);
            box.AddThemeConstantOverride("separation", 2);
            Make.Label(Text.T("TRACK_" + track), 12, ThemeFactory.Accent).Into(box);
            var title = Make.Label(size: main ? 16 : 14, wrap: true).Into(box);
            var hint = Make.Label(size: 13, color: ThemeFactory.Muted, wrap: true).Into(box);
            hint.Visible = main;
            var bar = new ProgressBar { Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 6), MouseFilter = MouseFilterEnum.Ignore }.Into(box);
            var reward = Make.Label(size: 12, color: ThemeFactory.Warm, wrap: true).Into(box);
            _entries[track] = new Entry(box, title, hint, bar, reward);
        }
        _done = Make.Label(Text.T("OBJECTIVES_ALL_DONE"), 14, ThemeFactory.Accent, wrap: true).Into(list);
    }

    public void Refresh()
    {
        var state = _session.Sim.State;
        var active = ObjectiveSystem.Active(state).ToDictionary(o => o.Track);
        _done.Visible = active.Count == 0;
        foreach (var (track, entry) in _entries)
        {
            entry.Box.Visible = active.TryGetValue(track, out var objective);
            if (objective is null) continue;
            var progress = Math.Min(ObjectiveSystem.Progress(state, objective), objective.Target);
            entry.Title.Text = objective.Target > 1
                ? $"{Text.T("OBJECTIVE_" + objective.Id)} ({Text.Whole(progress)}/{Text.Whole(objective.Target)})"
                : Text.T("OBJECTIVE_" + objective.Id);
            entry.Hint.Text = Text.T("OBJECTIVE_" + objective.Id + "_HINT");
            entry.Bar.MaxValue = objective.Target;
            entry.Bar.Value = progress;
            entry.Bar.Visible = objective.Target > 1;
            entry.Reward.Visible = objective.Reward.Count > 0;
            entry.Reward.Text = Text.T("REWARD", ToolController.CostText(objective.Reward));
        }
        RefreshAlerts();
    }

    private void RefreshAlerts()
    {
        var alerts = _session.Sim.Alerts;
        while (_alerts.Count < alerts.Count)
        {
            var panel = Make.Panel(286).Into(this);
            var line = new HBoxContainer().Into(panel);
            var icon = Make.Image("alert", 20).Into(line);
            var text = Make.Label(size: 14, wrap: true).Into(line);
            text.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _alerts.Add((panel, icon, text));
        }
        for (var i = 0; i < _alerts.Count; i++)
        {
            var (panel, icon, text) = _alerts[i];
            panel.Visible = i < alerts.Count;
            if (i >= alerts.Count) continue;
            var color = alerts[i].Critical ? ThemeFactory.Danger : ThemeFactory.Warm;
            icon.Texture = Make.Icon(AlertIcons[alerts[i].Type]);
            icon.Modulate = color;
            text.Text = Text.T("ALERT_" + alerts[i].Type, alerts[i].Count);
            panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 8, color, alerts[i].Critical ? 2 : 1, 9, 5));
        }
    }
}
