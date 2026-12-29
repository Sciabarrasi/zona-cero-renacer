using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.Ui;

/// <summary>Details of the selected cell, building or colonist.</summary>
public sealed partial class SelectionPanel : PanelContainer
{
    private GameSession _session = null!;
    private Label _title = null!, _subtitle = null!;
    private RowList _rows = null!;
    private Button _toggle = null!, _demolish = null!;

    private GameState State => _session.Sim.State;

    public void Setup(GameSession session)
    {
        _session = session;
        CustomMinimumSize = new Vector2(300, 0);
        var box = new VBoxContainer().Into(this);
        _title = Make.Label(size: 18, wrap: true).Into(box);
        _subtitle = Make.Label(size: 14, wrap: true).Into(box);
        _rows = new RowList().Into(box);
        _toggle = Make.Button("", ToggleBuilding).Into(box);
        _demolish = Make.Button("", Demolish, "demolish").Into(box);
    }

    public void Refresh()
    {
        var selection = _session.Selection;
        var visible = selection.Kind switch
        {
            SelectionKind.Cell => ShowCell(selection.Id),
            SelectionKind.Building => State.BuildingById(selection.Id) is { } b && ShowBuilding(b),
            SelectionKind.Colonist => State.Colonists.FirstOrDefault(c => c.Id == selection.Id) is { } c && ShowColonist(c),
            _ => false,
        };
        Visible = visible;
        if (visible) ResetSize();
    }

    private bool ShowCell(int cell)
    {
        var grid = State.Grid;
        _title.Text = Text.T("CELL_TITLE");
        _toggle.Visible = _demolish.Visible = false;
        if (!grid.Measured[cell])
        {
            Subtitle(Text.T("CELL_UNMEASURED"), ThemeFactory.Muted);
            _rows.Show([]);
            return true;
        }
        var rows = Radiation(cell);
        rows.Add(new(Text.T("CELL_VEGETATION", Text.Whole(grid.Vegetation[cell] * 100))));
        rows.Add(new(Text.T("CELL_DUST_HOLD", Text.Whole(DustSystem.Fixation(State, cell) * 100))));
        if (grid.Reclaimed[cell]) rows.Add(new(Text.T("CELL_RECLAIMED"), Color: ThemeFactory.Accent));
        if (grid.Debris[cell]) rows.Add(new(Text.T("CELL_DEBRIS"), Color: ThemeFactory.Warm));
        if (grid.HotspotAt(cell) is { } hotspot)
            rows.Add(new(Text.T("CELL_HOTSPOT", Text.Whole(Math.Ceiling(100 * hotspot.Strength / hotspot.InitialStrength))), Color: ThemeFactory.Danger));
        if (grid.Marked[cell]) rows.Add(new(Text.T("CELL_MARKED"), Color: new Color("7fd0ff")));
        _rows.Show(rows);
        return true;
    }

    /// <summary>Level of the cell and the explanation of where its dose comes from.</summary>
    private List<Row> Radiation(int cell)
    {
        var breakdown = RadiationSystem.Explain(State, cell);
        var colonists = State.Config.Balance.Colonists;
        var limit = breakdown.Level == RadiationLevel.Caution ? colonists.CautionShiftSeconds : colonists.DangerShiftSeconds;
        Subtitle($"{Text.Dose(breakdown.Dose)} · {Text.T("LEVEL_" + breakdown.Level)}\n{Text.T("LEVEL_SHIFT_" + breakdown.Level, limit)}", LevelColor(breakdown.Level));

        var rows = new List<Row> { new(Text.T("DOSE_FROM"), Heading: true) };
        foreach (var item in breakdown.Items)
        {
            if (Math.Abs(item.Value) < 0.005) continue;
            var name = Text.T("SOURCE_" + item.Source);
            if (item.Source is DoseSource.Hotspot or DoseSource.WasteStore)
                name = Text.T("SOURCE_DISTANCE", name, Text.Number(item.DistanceCells));
            rows.Add(new(name, Text.Dose(item.Value).Replace("-", "−")));
        }
        return rows;
    }

    private bool ShowBuilding(Building b)
    {
        _title.Text = Text.BuildingName(b.Def.Id);
        var good = b.Status is BuildingStatus.Working;
        Subtitle(Text.T("STATUS_" + b.Status), good ? ThemeFactory.Accent : b.Status == BuildingStatus.UnderConstruction ? ThemeFactory.Ink : ThemeFactory.Warm);

        var rows = new List<Row> { new(Text.BuildingDescription(b.Def.Id), Color: ThemeFactory.Muted) };
        if (!b.Completed) rows.Add(new(Text.T("BUILDING_PROGRESS", Text.Whole(b.BuildProgress * 100)), Fraction: b.BuildProgress));
        else if (b.Def.Produces.Count + b.Def.Consumes.Count > 0)
        {
            rows.Add(new(Text.T("BUILDING_EFFICIENCY", Text.Whole(b.Efficiency * 100)), Fraction: b.Efficiency));
            foreach (var (type, rate) in b.Def.Produces) rows.Add(Flow(type, rate * b.Efficiency));
            foreach (var (type, rate) in b.Def.Consumes) rows.Add(Flow(type, -rate * b.Efficiency));
        }
        if (b.Def.Workers > 0 && b.Completed)
        {
            var crew = State.Colonists.Where(c => c.Job == JobType.Operate && c.Target == b.Id).ToList();
            rows.Add(new(Text.T("BUILDING_WORKERS", crew.Count, b.Def.Workers)));
            rows.AddRange(crew.Select(c => new Row(c.Name, c.Arrived ? " " : Text.T("DOING_GOING"))));
        }
        if (b.Def.Beds > 0) rows.Add(new(Text.T("BUILDING_BEDS", b.Def.Beds)));
        if (b.Def.StorageOf(ResourceType.Waste) > 0)
            rows.Add(new(Text.T("RESOURCE_Waste"), $"{Text.Whole(State.Economy.Fill(ResourceType.Waste) * 100)} %", Fraction: Math.Min(1, State.Economy.Fill(ResourceType.Waste))));
        if (b.Def.InteriorShielding > 0) rows.Add(new(Text.T("BUILDING_SHIELD", Text.Number(b.Def.InteriorShielding))));
        _rows.Show(rows);

        _toggle.Visible = b.Completed && b.Def.Workers > 0;
        _toggle.Text = Text.T(b.Enabled ? "BUILDING_DISABLE" : "BUILDING_ENABLE");
        _demolish.Visible = b.Def.Demolishable;
        _demolish.Text = Text.T(b.Completed ? "BUILDING_DEMOLISH" : "BUILDING_CANCEL");
        return true;
    }

    private static Row Flow(ResourceType type, double perMinute) =>
        new(Text.T("RESOURCE_" + type), Text.T("PER_MINUTE", Text.Signed(perMinute)), perMinute >= 0 ? ThemeFactory.Accent : ThemeFactory.Warm);

    private bool ShowColonist(Colonist c)
    {
        _title.Text = c.Name;
        _toggle.Visible = _demolish.Visible = false;
        Subtitle(Doing(State, c), ThemeFactory.Ink);
        var config = State.Config.Balance.Colonists;
        _rows.Show(
        [
            Need("NEED_Health", c.Health / 100),
            Need("NEED_Hydration", c.Hydration),
            Need("NEED_Nutrition", c.Nutrition),
            Need("NEED_Rest", c.Rest),
            new(Text.T("NEED_Dose"), $"{Text.T("DOSE_MSV", Text.Whole(c.Dose))} · {DoseState(State, c)}", DoseColor(State, c), Math.Min(1, c.Dose / config.DoseLethalAt)),
            new(Text.T("NEED_Shift"), $"{Text.Whole(c.ShiftUsed * 100)} %", c.ShiftOver ? ThemeFactory.Warm : null, c.ShiftUsed),
            new(Text.T("BUILDING_EFFICIENCY", Text.Whole(ColonistSystem.Efficiency(State, c) * 100))),
        ]);
        return true;
    }

    private static Row Need(string key, double value) => new(Text.T(key), $"{Text.Whole(value * 100)} %",
        value < 0.25 ? ThemeFactory.Danger : value < 0.5 ? ThemeFactory.Warm : ThemeFactory.Accent, value);

    public static string Doing(GameState state, Colonist c)
    {
        if (c.Job == JobType.Rest)
            return Text.T(c.Sick ? "RESTING_Sick" : c.ShiftOver ? "RESTING_ShiftOver" : c.Tired ? "RESTING_Tired" : "DOING_Rest");
        var target = c.Job is JobType.Operate && state.BuildingById(c.Target) is { } b ? Text.BuildingName(b.Def.Id) : "";
        return Text.T("DOING_" + c.Job, target);
    }

    public static string DoseState(GameState state, Colonist c)
    {
        var config = state.Config.Balance.Colonists;
        return Text.T(c.Sick ? "DOSE_STATE_SICK" : c.Dose >= config.DoseWeakFrom ? "DOSE_STATE_WEAK" : "DOSE_STATE_OK");
    }

    public static Color DoseColor(GameState state, Colonist c) =>
        c.Sick ? ThemeFactory.Danger : c.Dose >= state.Config.Balance.Colonists.DoseWeakFrom ? ThemeFactory.Warm : ThemeFactory.Accent;

    private static Color LevelColor(RadiationLevel level) => level switch
    {
        RadiationLevel.Safe => ThemeFactory.Accent,
        RadiationLevel.Caution => ThemeFactory.Warm,
        RadiationLevel.Danger => new Color("ff9a5c"),
        _ => new Color("e59bff"),
    };

    private void Subtitle(string text, Color color)
    {
        _subtitle.Text = text;
        _subtitle.Tint(color);
    }

    private void ToggleBuilding()
    {
        if (State.BuildingById(_session.Selection.Id) is { } b) _session.Sim.SetEnabled(b.Id, !b.Enabled);
        Refresh();
    }

    private void Demolish()
    {
        if (_session.Sim.Demolish(_session.Selection.Id).Ok) _session.Select(Selection.None);
    }
}
