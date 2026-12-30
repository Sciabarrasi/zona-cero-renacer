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
    private VBoxContainer _recipeBox = null!, _requestBox = null!;
    private Label _seats = null!, _refusal = null!;
    private Button _call = null!, _open = null!;
    private readonly List<Button> _recipes = [];
    private readonly Dictionary<Role, Label> _wanted = [];

    private GameState State => _session.Sim.State;

    public void Setup(GameSession session)
    {
        _session = session;
        CustomMinimumSize = new Vector2(300, 0);
        var box = new VBoxContainer().Into(this);
        _title = Make.Label(size: 18, wrap: true).Into(box);
        _subtitle = Make.Label(size: 14, wrap: true).Into(box);
        _rows = new RowList().Into(box);
        _recipeBox = new VBoxContainer().Into(box);
        Make.Label(Text.T("RECIPES"), 14, ThemeFactory.Accent).Into(_recipeBox);
        _open = Make.Button(Text.T("CRATE_OPEN"), OpenCrate, "crate").Into(box);

        _requestBox = new VBoxContainer().Into(box);
        _seats = Make.Label(size: 14, color: ThemeFactory.Accent, wrap: true).Into(_requestBox);
        foreach (var role in Roles.All)
        {
            var line = new HBoxContainer { TooltipText = Text.T("ROLE_" + role + "_DESC"), MouseFilter = MouseFilterEnum.Stop }.Into(_requestBox);
            Make.Image(Roles.Icon(role), 18, Roles.Suit(role)).Into(line);
            Make.Label(Text.T("ROLE_" + role), 14).Into(line).SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _wanted[role] = Make.Stepper(line, 26, by => { _session.Sim.SetRequest(role, State.Request.GetValueOrDefault(role) + by); Refresh(); });
        }
        _call = Make.Button(Text.T("PAD_CALL"), CallHelicopter, "helicopter").Into(_requestBox);
        _refusal = Make.Label(size: 13, color: ThemeFactory.Warm, wrap: true).Into(_requestBox);
        // Without a width, a text that wraps asks for a very tall panel until the first layout.
        _title.CustomMinimumSize = _subtitle.CustomMinimumSize = _seats.CustomMinimumSize = _refusal.CustomMinimumSize = new Vector2(276, 0);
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
        var building = selection.Kind == SelectionKind.Building ? State.BuildingById(selection.Id) : null;
        _recipeBox.Visible = building is { Completed: true, Def.Recipes.Count: > 0 };
        _open.Visible = building is { Def.Crate: true, Opened: false };
        _requestBox.Visible = building is { Completed: true, Def.LandingPad: true };
        if (_requestBox.Visible) ShowRequest();
        if (visible) ResetSize();
    }

    private bool ShowCell(int cell)
    {
        var grid = State.Grid;
        _title.Text = Text.T("CELL_TITLE");
        _toggle.Visible = _demolish.Visible = false;
        if (grid.Rock[cell])
        {
            _title.Text = Text.T("CELL_ROCK");
            Subtitle(Text.T("CELL_ROCK_DESC"), ThemeFactory.Muted);
            _rows.Show([]);
            return true;
        }
        if (!grid.Measured[cell])
        {
            Subtitle(Text.T("CELL_UNMEASURED"), ThemeFactory.Muted);
            var survey = State.Surveys.Find(s => s.Covers(grid.X(cell), grid.Y(cell)));
            _rows.Show(survey is null ? [] :
            [
                new(Text.T("CELL_SURVEY", State.Colonists.Count(c => c.Job == JobType.Measure && c.Target == survey.Id), State.Config.Balance.Survey.MaxTeam), Fraction: survey.Progress),
            ]);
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
        var limit = breakdown.Level switch
        {
            RadiationLevel.Safe => colonists.SafeOxygenSeconds,
            RadiationLevel.Caution => colonists.CautionOxygenSeconds,
            _ => colonists.DangerOxygenSeconds,
        };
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
        Subtitle(b.Def.Crate ? Text.T(b.Opened ? "CRATE_OPENED" : "CRATE_CLOSED") : Text.T("STATUS_" + b.Status), good ? ThemeFactory.Accent : b.Status == BuildingStatus.UnderConstruction ? ThemeFactory.Ink : ThemeFactory.Warm);

        var rows = new List<Row> { new(Text.BuildingDescription(b.Def.Id), Color: ThemeFactory.Muted) };
        if (!b.Completed) rows.Add(new(Text.T("BUILDING_PROGRESS", Text.Whole(b.BuildProgress * 100)), Fraction: b.BuildProgress));
        else if (b.Produces.Count + b.Consumes.Count > 0)
        {
            rows.Add(new(Text.T("BUILDING_EFFICIENCY", Text.Whole(b.Efficiency * 100)), Fraction: b.Efficiency));
            foreach (var (type, rate) in b.Produces) rows.Add(Flow(type, rate * b.Efficiency));
            foreach (var (type, rate) in b.Consumes) rows.Add(Flow(type, -rate * b.Efficiency));
        }
        if (b.Def.Electrical && b.Completed)
        {
            rows.Add(new(Text.T("BUILDING_CONDITION"), $"{Text.Whole(b.Condition * 100)} %",
                b.Condition < 0.25 ? ThemeFactory.Danger : b.Condition < State.Config.Balance.Wear.RepairBelow ? ThemeFactory.Warm : ThemeFactory.Accent, b.Condition));
            if (b.RepairProgress > 0) rows.Add(new(Text.T("BUILDING_REPAIRING"), Fraction: b.RepairProgress));
        }
        if (b.Def.Workers > 0 && b.Completed)
        {
            rows.Add(new(Text.T("BUILDING_WHO"), Text.T("ROLE_" + b.Role)));
            var job = b.Def.Mine ? JobType.Mine : JobType.Operate;
            var crew = State.Colonists.Where(c => c.Job == job && c.Target == b.Id).ToList();
            rows.Add(new(Text.T("BUILDING_WORKERS", crew.Count, b.Def.Workers)));
            rows.AddRange(crew.Select(c => new Row(c.Name, c.Arrived ? " " : Text.T("DOING_GOING"))));
        }
        if (b.Def.Crate && !b.Opened)
        {
            rows.Add(new(Text.T("CRATE_CONTENTS"), Heading: true));
            foreach (var (type, amount) in State.Config.Balance.Start.Crate) rows.Add(new(Text.T("RESOURCE_" + type), Text.Number(amount)));
        }
        if (b.Def.OxygenFor > 0)
        {
            rows.Add(new(Text.T("BUILDING_OXYGEN", Text.Number(b.Def.OxygenFor))));
            rows.Add(new(Text.T(State.OxygenCoverage > 0 ? "OXYGEN_COVERAGE" : "OXYGEN_NONE", Text.Whole(State.OxygenCoverage * 100)), Fraction: State.OxygenCoverage));
        }
        if (b.Def.RefillSpeed > 1) rows.Add(new(Text.T("BUILDING_REFILL", Text.Number(b.Def.RefillSpeed))));
        if (b.Def.Security && b.Completed)
        {
            var (armed, needed) = (RaidSystem.ArmedGuards(State), RaidSystem.GuardsNeeded(State, RaidSystem.SizeFor(State)));
            rows.Add(new(Text.T("SECURITY_READY"), $"{armed}/{needed}", armed >= needed ? ThemeFactory.Accent : ThemeFactory.Warm));
            rows.Add(new(Text.T("SECURITY_LIMIT", Text.Whole(HealthSystem.WithdrawAt(State) * 100))));
        }
        if (b.Def.Beds > 0) rows.Add(new(Text.T("BUILDING_BEDS", b.Def.Beds)));
        if (b.Def.Seats > 0) rows.Add(new(Text.T("BUILDING_SEATS", b.Def.Seats)));
        if (b.Def.Patients > 0) rows.Add(new(Text.T("BUILDING_PATIENTS", b.Def.Patients)));
        if (b.Def.StorageOf(ResourceType.Waste) > 0)
            rows.Add(new(Text.T("RESOURCE_Waste"), $"{Text.Whole(State.Economy.Fill(ResourceType.Waste) * 100)} %", Fraction: Math.Min(1, State.Economy.Fill(ResourceType.Waste))));
        if (b.Def.InteriorShielding > 0) rows.Add(new(Text.T("BUILDING_SHIELD", Text.Number(b.Def.InteriorShielding))));
        _rows.Show(rows);

        while (_recipes.Count < b.Def.Recipes.Count)
        {
            var index = _recipes.Count;
            var button = Make.Button("", () => { _session.Sim.SetRecipe(_session.Selection.Id, index); Refresh(); }).Into(_recipeBox);
            button.ToggleMode = true;
            button.Alignment = HorizontalAlignment.Left;
            _recipes.Add(button);
        }
        for (var i = 0; i < _recipes.Count; i++)
        {
            _recipes[i].Visible = i < b.Def.Recipes.Count;
            if (!_recipes[i].Visible) continue;
            var recipe = b.Def.Recipes[i];
            _recipes[i].Text = $"{Text.T("RECIPE_" + recipe.Id)} ({Text.T("ROLE_" + recipe.Role)})";
            _recipes[i].SetPressedNoSignal(i == b.Recipe);
        }

        _toggle.Visible = b.Completed && b.Def.Workers > 0;
        _toggle.Text = Text.T(b.Enabled ? "BUILDING_DISABLE" : "BUILDING_ENABLE");
        _demolish.Visible = b.Def.Demolishable && (!b.Def.Crate || b.Opened);
        _demolish.Text = Text.T(b.Def.Crate ? "CRATE_RECYCLE" : b.Completed ? "BUILDING_DEMOLISH" : "BUILDING_CANCEL");
        _demolish.Disabled = b.Def.Crate && !_session.Sim.CanRecycleCrate(b);
        _demolish.TooltipText = _demolish.Disabled ? Text.T("REASON_StillNeeded") : "";
        return true;
    }

    private void ShowRequest()
    {
        _seats.Text = Text.T("PAD_REQUEST", State.Request.Values.Sum(), ArrivalSystem.Seats(State));
        foreach (var (role, label) in _wanted) label.Text = State.Request.GetValueOrDefault(role).ToString();
        var blocker = ArrivalSystem.Blocker(State);
        _call.Disabled = blocker != Refusal.None;
        _refusal.Text = blocker switch
        {
            Refusal.None => Text.T("PAD_READY", Text.Whole(State.Config.Balance.Arrivals.FlightSeconds)),
            Refusal.FlightComing => Text.T("REASON_FlightComing", Text.Whole(State.ArrivalIn)),
            Refusal.FlightCooldown => Text.T("REASON_FlightCooldown", Text.Whole(State.ArrivalCooldown)),
            Refusal.TooManyRequested => Text.T("REASON_TooManyRequested", ArrivalSystem.Seats(State)),
            Refusal.LowStability => Text.T("REASON_LowStability", Text.T("STABILITY_" + StabilitySystem.LevelOf(State)), Text.T("STABILITY_" + StabilityLevel.Good)),
            Refusal.LowWater => Text.T("REASON_LowWater", Text.Number(ArrivalSystem.Reserve(State, ResourceType.Water))),
            Refusal.LowFood => Text.T("REASON_LowFood", Text.Number(ArrivalSystem.Reserve(State, ResourceType.Food))),
            _ => Text.T("REASON_" + blocker),
        };
        _refusal.Tint(blocker is Refusal.None or Refusal.FlightComing ? ThemeFactory.Accent : ThemeFactory.Warm);
    }

    private void CallHelicopter()
    {
        _session.Sim.RequestReinforcements();
        Refresh();
    }

    private void OpenCrate()
    {
        _session.Sim.OpenCrate(_session.Selection.Id);
        _session.Hud.RefreshNow();
    }

    private static Row Flow(ResourceType type, double perMinute) =>
        new(Text.T("RESOURCE_" + type), Text.T("PER_MINUTE", Text.Signed(perMinute)), perMinute >= 0 ? ThemeFactory.Accent : ThemeFactory.Warm);

    private bool ShowColonist(Colonist c)
    {
        _title.Text = c.Name;
        _toggle.Visible = _demolish.Visible = false;
        Subtitle($"{Text.T("SCIENTIST_CLASS", Text.T("ROLE_" + c.Role))}\n{Doing(State, c)}", HealthSystem.Bedridden(State, c) ? ThemeFactory.Danger : ThemeFactory.Ink);
        var illness = new List<Row>();
        if (c.Illness != Illness.None)
        {
            illness.Add(new(Text.T("ILLNESS_" + c.Illness), Heading: true));
            illness.Add(new(Text.T("ILLNESS_" + c.Illness + "_DESC"), Color: ThemeFactory.Warm));
            if (HealthSystem.DefOf(State, c) is { Medicine: > 0 and var medicine }) illness.Add(new(Text.T("ILLNESS_MEDICINE"), Text.Whole(medicine)));
        }
        if (c.Convalescence > 0)
            illness.Add(new(Text.T("CONVALESCENCE"), Text.T("DAYS_LEFT", Text.Number(Math.Ceiling(c.Convalescence / State.Config.Balance.DaySeconds * 10) / 10)), ThemeFactory.Warm));
        _rows.Show(
        [
            Need("NEED_Health", c.Health / 100),
            Need("NEED_Hydration", c.Hydration),
            Need("NEED_Nutrition", c.Nutrition),
            Need("NEED_Protein", c.Protein),
            Need("NEED_Rest", c.Rest),
            Need("NEED_Oxygen", c.Oxygen),
            new(Text.T("NEED_Radiation"), $"{Text.Whole(c.Radiation * 100)} % · {RadiationState(State, c)}", RadiationColor(State, c), c.Radiation),
            .. illness,
            new(Text.T("BUILDING_EFFICIENCY", Text.Whole(ColonistSystem.Efficiency(State, c) * 100))),
            .. c.Load > 0 ? new[] { new Row(Text.T("CARRYING", Text.Number(c.Load))) } : [],
            .. c.TreatmentProgress > 0 ? new[] { new Row(Text.T("TREATMENT"), Fraction: c.TreatmentProgress) } : [],
            .. c.Healing > 0 ? new[] { new Row(Text.T("HEALING"), Fraction: c.Healing) } : [],
        ]);
        return true;
    }

    private static Row Need(string key, double value) => new(Text.T(key), $"{Text.Whole(value * 100)} %",
        value < 0.25 ? ThemeFactory.Danger : value < 0.5 ? ThemeFactory.Warm : ThemeFactory.Accent, value);

    public static string Doing(GameState state, Colonist c)
    {
        if (ColonistSystem.IsCamping(c) && !c.OutOfOxygen)
            return Text.T(HealthSystem.NeedsMedic(state, c) ? "CAMPING_WaitingMedic" : "CAMPING_Rest");
        if (c.Job == JobType.Rest)
            return Text.T(HealthSystem.NeedsMedic(state, c) ? "RESTING_WaitingMedic" : HealthSystem.Bedridden(state, c) ? "RESTING_Recovering" : c.Withdrawn ? "RESTING_Withdrawn"
                : c.OutOfOxygen ? "RESTING_OutOfOxygen" : c.Tired ? "RESTING_Tired" : "DOING_Rest");
        var target = c.Job is JobType.Operate or JobType.Repair or JobType.Build && state.BuildingById(c.Target) is { } b ? Text.BuildingName(b.Def.Id) : "";
        if (c.Job == JobType.Treat) target = state.ColonistById(c.Target)?.Name ?? "";
        return Text.T("DOING_" + c.Job, target);
    }

    private static string RadiationState(GameState state, Colonist c)
    {
        var health = state.Config.Balance.Health;
        return Text.T(c.Radiation >= health.WarnFrom ? "RADIATION_HIGH" : c.Radiation >= health.WeakFrom ? "RADIATION_WEAK" : "RADIATION_OK");
    }

    public static Color RadiationColor(GameState state, Colonist c) => c.Radiation >= state.Config.Balance.Health.WarnFrom ? ThemeFactory.Danger
        : c.Radiation >= state.Config.Balance.Health.WeakFrom ? ThemeFactory.Warm : ThemeFactory.Accent;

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
