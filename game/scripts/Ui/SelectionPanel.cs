using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.Ui;

/// <summary>Details of the selected cell, building or colonist.</summary>
public sealed partial class SelectionPanel : PanelContainer
{
    private GameSession _session = null!;
    private Label _title = null!, _subtitle = null!;
    private RowList _rows = null!;
    private Button _toggle = null!, _demolish = null!, _furnish = null!, _more = null!;
    private VBoxContainer _requestBox = null!, _cables = null!;
    private CheckBox _people = null!, _trade = null!;
    private Label _seats = null!, _refusal = null!;
    private Button _call = null!, _open = null!, _supplies = null!;
    private readonly List<(Button Button, int[] Other)> _cableButtons = [];
    /// <summary>Whether the explanations are shown. Folded, the panel only says what matters while playing.</summary>
    private bool _expanded;
    private readonly Dictionary<Role, Label> _wanted = [];

    private GameState State => _session.Sim.State;

    public void Setup(GameSession session)
    {
        _session = session;
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 8, ThemeFactory.Line, 1, 9, 7));
        var box = new VBoxContainer().Into(this);
        box.AddThemeConstantOverride("separation", 4);
        var head = new HBoxContainer().Into(box);
        _title = Make.Label(size: 14, wrap: true).Into(head);
        _title.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _more = Make.Button("", () => { _expanded = !_expanded; Refresh(); }, tooltip: Text.T("DETAILS_HINT")).Into(head);
        _more.AddThemeFontSizeOverride("font_size", 11);
        foreach (var style in new[] { "normal", "hover", "pressed" }) _more.AddThemeStyleboxOverride(style, ThemeFactory.Box(ThemeFactory.Raised, 5, style == "hover" ? ThemeFactory.Accent : ThemeFactory.Line, 1, 6, 1));
        _more.SizeFlagsVertical = SizeFlags.ShrinkBegin;
        _subtitle = Make.Label(size: 12, wrap: true).Into(box);
        _rows = new RowList { FontSize = 12 }.Into(box);
        _cables = new VBoxContainer().Into(box);
        _cables.AddThemeConstantOverride("separation", 3);
        _open = Make.Button(Text.T("CRATE_OPEN"), OpenCrate, "crate").Into(box);

        _requestBox = new VBoxContainer().Into(box);
        _requestBox.AddThemeConstantOverride("separation", 3);
        Make.Label(Text.T("PAD_ACCEPTS"), 12, ThemeFactory.Accent).Into(_requestBox);
        _people = Option("PAD_PEOPLE");
        _trade = Option("PAD_TRADE");
        _seats = Make.Label(size: 12, color: ThemeFactory.Accent, wrap: true).Into(_requestBox);
        foreach (var role in Roles.All)
        {
            var line = new HBoxContainer { TooltipText = Text.T("ROLE_" + role + "_DESC"), MouseFilter = MouseFilterEnum.Stop }.Into(_requestBox);
            Make.Image(Roles.Icon(role), 17, Roles.Suit(role)).Into(line);
            Make.Label(Text.T("ROLE_" + role), 12).Into(line).SizeFlagsHorizontal = SizeFlags.ExpandFill;
            _wanted[role] = Make.Stepper(line, 26, by => { _session.Sim.SetRequest(role, State.Request.GetValueOrDefault(role) + by); Refresh(); });
        }
        _call = Make.Button(Text.T("PAD_CALL"), CallHelicopter, "helicopter").Into(_requestBox);
        _refusal = Make.Label(size: 12, color: ThemeFactory.Warm, wrap: true).Into(_requestBox);
        _supplies = Make.Button(Text.T("PAD_SUPPLIES"), () => _session.Hud.ShowState(StateTab.Supplies), "crate", Text.T("PAD_SUPPLIES_HINT")).Into(_requestBox);
        // Without a width, a text that wraps asks for a very tall panel until the first layout.
        _seats.CustomMinimumSize = _refusal.CustomMinimumSize = new Vector2(WideWidth, 0);
        _furnish = Make.Button(Text.T("FURNISH"), () => _session.Furnish(_session.Selection.Id), "furnish", Text.T("FURNISH_HINT")).Into(box);
        _toggle = Make.Button("", ToggleBuilding).Into(box);
        _demolish = Make.Button("", Demolish, "demolish").Into(box);
        foreach (var button in new[] { _furnish, _toggle, _demolish, _call, _open, _supplies })
        {
            button.AddThemeFontSizeOverride("font_size", 13);
            button.AddThemeConstantOverride("icon_max_width", 18);
        }

        CheckBox Option(string key)
        {
            var option = new CheckBox { Text = Text.T(key), TooltipText = Text.T(key + "_HINT"), FocusMode = FocusModeEnum.None }.Into(_requestBox);
            option.AddThemeFontSizeOverride("font_size", 12);
            foreach (var style in new[] { "normal", "hover", "pressed", "hover_pressed" }) option.AddThemeStyleboxOverride(style, new StyleBoxEmpty());
            foreach (var (name, icon) in new[] { ("checked", "box_on"), ("unchecked", "box_off") }) option.AddThemeIconOverride(name, Make.Icon(icon));
            option.Toggled += _ => { _session.Sim.SetPad(_session.Selection.Id, _people.ButtonPressed, _trade.ButtonPressed); Refresh(); };
            return option;
        }
    }

    /// <summary>A text that has just been given its width needs fewer lines than it asked for at first.</summary>
    public override void _Process(double delta)
    {
        if (Visible && Size.Y > GetCombinedMinimumSize().Y + 1) ResetSize();
    }

    private const float NarrowWidth = 186, WideWidth = 226;

    public void Refresh()
    {
        var selection = _session.Selection;
        // The ground needs less room than a building or a person. While furnishing, the pieces have their own panel.
        var width = selection.Kind == SelectionKind.Cell && !_expanded ? NarrowWidth : WideWidth;
        CustomMinimumSize = new Vector2(width + 20, 0);
        _title.CustomMinimumSize = new Vector2(width - 60, 0);
        _subtitle.CustomMinimumSize = new Vector2(width, 0);
        _more.Text = Text.T(_expanded ? "DETAILS_LESS" : "DETAILS_MORE");
        _furnish.Visible = _cables.Visible = false;
        var visible = selection.Kind switch
        {
            SelectionKind.Cell => ShowCell(selection.Id),
            SelectionKind.Building => State.BuildingById(selection.Id) is { } b && ShowBuilding(b),
            SelectionKind.Colonist => State.Colonists.FirstOrDefault(c => c.Id == selection.Id) is { } c && ShowColonist(c),
            _ => false,
        };
        // With a tool in the hand, what matters is the ground.
        Visible = visible && _session.Tools.Current is (Tool.Select or Tool.Furnish);
        var building = selection.Kind == SelectionKind.Building ? State.BuildingById(selection.Id) : null;
        _open.Visible = building is { Def.Crate: true, Opened: false };
        _requestBox.Visible = building is { Completed: true, Def.LandingPad: true };
        if (_requestBox.Visible) ShowRequest();
        if (visible) ResetSize();
    }

    /// <summary>The panel only grows with explanations when asked to.</summary>
    private void Detail(List<Row> rows, Row row)
    {
        if (_expanded) rows.Add(row);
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
        if (grid.Water[cell] is var water and not WaterKind.None)
        {
            _title.Text = Text.T(water == WaterKind.River ? "CELL_RIVER" : "CELL_SWAMP");
            Subtitle(Text.T(water == WaterKind.River ? "CELL_RIVER_DESC" : "CELL_SWAMP_DESC"), ThemeFactory.Muted);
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
        Detail(rows, new(Text.T("CELL_VEGETATION", Text.Whole(grid.Vegetation[cell] * 100))));
        Detail(rows, new(Text.T("CELL_DUST_HOLD", Text.Whole(DustSystem.Fixation(State, cell) * 100))));
        if (grid.Reclaimed[cell]) rows.Add(new(Text.T("CELL_RECLAIMED"), Color: ThemeFactory.Accent));
        if (grid.Debris[cell]) rows.Add(new(Text.T("CELL_DEBRIS"), Color: ThemeFactory.Warm));
        if (grid.HotspotAt(cell) is { } hotspot)
            rows.Add(new(Text.T("CELL_HOTSPOT", Text.Whole(Math.Ceiling(100 * hotspot.Strength / hotspot.InitialStrength))), Color: ThemeFactory.Danger));
        if (grid.HasDrum[cell]) rows.Add(grid.Drums.Find(d => d.Cell == cell) is { Progress: > 0 } drum ? new(Text.T("CELL_DRUM_DIGGING"), Fraction: drum.Progress) : new(Text.T("CELL_DRUM"), Color: ThemeFactory.Danger));
        if (grid.Zone[cell] != State.HomeZone) rows.Add(new(Text.T("CELL_UNREACHABLE"), Color: ThemeFactory.Warm));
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
        var level = $"{Text.Dose(breakdown.Dose)} · {Text.T("LEVEL_" + breakdown.Level)}";
        Subtitle(_expanded ? $"{level}\n{Text.T("LEVEL_SHIFT_" + breakdown.Level, limit)}" : level, LevelColor(breakdown.Level));
        if (!_expanded) return [];

        var rows = new List<Row> { new(Text.T("DOSE_FROM"), Heading: true) };
        foreach (var item in breakdown.Items)
        {
            if (Math.Abs(item.Value) < 0.005) continue;
            var name = Text.T("SOURCE_" + item.Source);
            if (item.Source is DoseSource.Hotspot or DoseSource.Drum or DoseSource.WasteStore)
                name = Text.T("SOURCE_DISTANCE", name, Text.Number(item.DistanceCells));
            rows.Add(new(name, Text.Dose(item.Value).Replace("-", "−")));
        }
        return rows;
    }

    private bool ShowBuilding(Building b)
    {
        _title.Text = Text.BuildingName(b.Def.Id);
        var color = b.Status is BuildingStatus.Working ? ThemeFactory.Accent
            : b.Status is BuildingStatus.UnderConstruction or BuildingStatus.OpeningMine or BuildingStatus.NoSun or BuildingStatus.NoWind ? ThemeFactory.Ink : ThemeFactory.Warm;
        Subtitle(b.Def.Crate ? Text.T(b.Opened ? "CRATE_OPENED" : "CRATE_CLOSED") : Text.T("STATUS_" + b.Status), color);

        var rows = new List<Row>();
        Detail(rows, new(Text.BuildingDescription(b.Def.Id), Color: ThemeFactory.Muted));
        if (!b.Completed) rows.Add(new(Text.T("BUILDING_PROGRESS", Text.Whole(b.BuildProgress * 100)), Fraction: b.BuildProgress));
        else if (!b.Def.Mine) ShowWork(b, rows);
        if (b is { Completed: true, Connected: true } && (b.Def.Distribution || b.Stations.Any(s => s.UsesNetwork) && (_expanded || b.Service < 0.995)))
            rows.Add(new(Text.T("BUILDING_SERVICE"), Text.T("PERCENT", Text.Whole(ServiceOf(b) * 100)), ServiceOf(b) < State.Config.Balance.Distribution.WarnBelow ? ThemeFactory.Warm : ThemeFactory.Accent, ServiceOf(b)));
        if (b.Def.Electrical && b.Completed)
        {
            rows.Add(new(Text.T("BUILDING_CONDITION"), $"{Text.Whole(b.Condition * 100)} %",
                b.Condition < 0.25 ? ThemeFactory.Danger : b.Condition < State.Config.Balance.Wear.RepairBelow ? ThemeFactory.Warm : ThemeFactory.Accent, b.Condition));
            if (b.RepairProgress > 0) rows.Add(new(Text.T("BUILDING_REPAIRING"), Fraction: b.RepairProgress));
        }
        if (b.Completed || b.Def.Mine) ShowCrew(b, rows);
        if (b.Def.Crate && !b.Opened)
        {
            rows.Add(new(Text.T("CRATE_CONTENTS"), Heading: true));
            foreach (var (type, amount) in State.Config.Balance.Start.Crate) rows.Add(new(Text.T("RESOURCE_" + type), Text.Amount(type, amount)));
        }
        if (b.Def.OxygenFor > 0)
        {
            Detail(rows, new(Text.T("BUILDING_OXYGEN", Text.Number(b.Def.OxygenFor))));
            rows.Add(new(Text.T(State.OxygenCoverage > 0 ? "OXYGEN_COVERAGE" : "OXYGEN_NONE", Text.Whole(State.OxygenCoverage * 100)), Fraction: State.OxygenCoverage));
        }
        if (b.Def.RefillSpeed > 1) rows.Add(new(Text.T("BUILDING_REFILL", Text.Number(b.Def.RefillSpeed))));
        if (b.Furniture.Any(f => f.Def.Security) && b.Completed)
        {
            var (armed, needed) = (RaidSystem.ArmedGuards(State), RaidSystem.GuardsNeeded(State, RaidSystem.SizeFor(State)));
            rows.Add(new(Text.T("SECURITY_READY"), $"{armed}/{needed}", armed >= needed ? ThemeFactory.Accent : ThemeFactory.Warm));
            Detail(rows, new(Text.T("SECURITY_LIMIT", Text.Whole(HealthSystem.WithdrawAt(State) * 100))));
        }
        if (b.Beds > 0) rows.Add(new(Text.T("BUILDING_BEDS", b.Beds)));
        if (b.Seats > 0) rows.Add(new(Text.T("BUILDING_SEATS", b.Seats)));
        if (b.Patients > 0) rows.Add(new(Text.T("BUILDING_PATIENTS", b.Patients)));
        if (b.StorageOf(ResourceType.Medicine) > 0 && b.Def.Interior) rows.Add(new(Text.T("BUILDING_STORES"), Text.AmountOf(ResourceType.Medicine, b.StorageOf(ResourceType.Medicine))));
        if (b.Def.StorageOf(ResourceType.Waste) > 0) ShowFill(ResourceType.Waste, rows);
        if (b.Def.Id == "energy_collector") ShowFill(ResourceType.Energy, rows);
        if (b.Def.Id == "water_tank") ShowFill(ResourceType.Water, rows);
        if (b.Def.StorageOf(ResourceType.RawWater) > 0) ShowFill(ResourceType.RawWater, rows);
        if (b.Def.InteriorShielding > 0) Detail(rows, new(Text.T("BUILDING_SHIELD", Text.Number(b.Def.InteriorShielding))));
        _rows.Show(rows);
        ShowCables(b);

        _furnish.Visible = b.Def.Interior && b.Completed && _session.Tools.Room != b;
        _toggle.Visible = b.Completed && !b.Def.Mine && b.Stations.Any(s => s.NeedsPeople || s.Consumes.Count > 0);
        _toggle.Text = Text.T(b.Enabled ? "BUILDING_DISABLE" : "BUILDING_ENABLE");
        _demolish.Visible = b.Def.Demolishable && (!b.Def.Crate || b.Opened) && _session.Tools.Room != b;
        _demolish.Text = Text.T(b.Def.Crate ? "CRATE_RECYCLE" : MiningSystem.IsUseless(State, b) ? "MINER_POST_PACK" : b.Completed ? "BUILDING_DEMOLISH" : "BUILDING_CANCEL");
        _demolish.Disabled = b.Def.Crate && !_session.Sim.CanRecycleCrate(b);
        _demolish.TooltipText = _demolish.Disabled ? Text.T("REASON_StillNeeded") : "";
        return true;
    }

    /// <summary>A station passes on what it receives, which may be more than what reaches the ground where it stands.</summary>
    private double ServiceOf(Building b) => !b.Def.Distribution ? b.Service
        : DistributionSystem.Nodes(State).Where(n => n.Station == b).Select(n => n.Service).DefaultIfEmpty(0).First();

    /// <summary>What it makes and uses right now, added up, and how each of its machines is doing.</summary>
    private void ShowWork(Building b, List<Row> rows)
    {
        if (b.Stations.Count == 0) return;
        if (b.Def.PowerSource != PowerSource.Constant)
        {
            // The weather decides: how much of its maximum it gives, and why.
            var most = b.Def.Produces[ResourceType.Energy];
            rows.Add(new(Text.T("POWER_NOW"), Text.T("POWER_OF", Text.Number(most * b.Efficiency), Text.Number(most)), ThemeFactory.Accent, b.Efficiency));
            rows.Add(b.Def.PowerSource == PowerSource.Sun ? new(Text.T("SUNLIGHT"), Text.T("PERCENT", Text.Whole(Daylight.SolarOutput(State) * 100)))
                : new(Text.T("WIND"), Text.T("WIND_SPEED", Text.Whole(Daylight.WindKmh(State)))));
            return;
        }
        rows.Add(new(Text.T("BUILDING_EFFICIENCY", Text.Whole(b.Efficiency * 100)), Fraction: b.Efficiency));
        var flows = new SortedDictionary<ResourceType, double>();
        foreach (var s in b.Stations)
        {
            foreach (var (type, rate) in s.Produces) flows[type] = flows.GetValueOrDefault(type) + rate * s.Efficiency;
            foreach (var (type, rate) in s.Consumes) flows[type] = flows.GetValueOrDefault(type) - rate * s.Efficiency;
        }
        foreach (var (type, rate) in flows.OrderByDescending(f => f.Value)) if (Math.Abs(rate) > 0.001) rows.Add(Flow(type, rate));
        if (!b.Def.Interior || !_expanded) return;
        rows.Add(new(Text.T("BUILDING_INSIDE"), Heading: true));
        foreach (var s in b.Stations.Where(s => s.Item is not null))
            rows.Add(new(Text.FurnitureName(s.Item!.Def.Id), s.Item.Def.CycleSeconds > 0 && s.Efficiency > 0 ? $"{Text.Whole(s.Item.Growth * 100)} %" : s.Efficiency > 0 ? $"{Text.Whole(s.Efficiency * 100)} %" : Text.T("SHORT_STATUS_" + s.Status),
                s.Efficiency > 0 ? ThemeFactory.Accent : ThemeFactory.Warm));
    }

    private void ShowCrew(Building b, List<Row> rows)
    {
        // The post shows the same as its mine: who is inside and how each one is doing.
        if ((b.Def.MinerPost ? MiningSystem.MineOf(State, b) : b.Def.Mine ? b : null) is { } mine)
        {
            var miners = State.Colonists.Where(c => c.Job == JobType.Mine && c.Target == mine.Id).ToList();
            if (mine.OreTotal > 0) rows.Add(new(Text.T("MINE_ORE_LEFT"), Text.T("RESOURCE_AMOUNT", Text.Number(mine.OreLeft, 0), Text.Amount(ResourceType.Ore, mine.OreTotal, 0)),
                MiningSystem.IsRunningOut(State, mine) || mine.OreLeft <= 0 ? ThemeFactory.Warm : ThemeFactory.Accent, mine.OreLeft / mine.OreTotal));
            if (mine.Status is BuildingStatus.NoPost or BuildingStatus.Exhausted) return;
            if (!mine.Completed)
            {
                if (b != mine) rows.Add(new(Text.T("MINE_OPENING", Text.Whole(mine.BuildProgress * 100)), Fraction: mine.BuildProgress));
                return;
            }
            rows.Add(new(Text.T("ROLE_" + mine.Def.Role), $"{miners.Count}/{mine.Def.Workers}"));
            foreach (var c in miners) rows.Add(c.Arrived ? Digging(c, c.Name) : new(c.Name, Text.T("DOING_GOING")));
            return;
        }
        var crew = State.Colonists.Where(c => c.Job == JobType.Operate && c.Target == b.Id).ToList();
        foreach (var role in b.Stations.Where(s => s.NeedsPeople).Select(s => s.Role).Distinct())
        {
            var (there, posts) = (crew.Count(c => c.Role == role), b.PostsFor(role));
            rows.Add(new(Text.T("ROLE_" + role), $"{there}/{posts}", there < posts ? ThemeFactory.Warm : ThemeFactory.Ink));
        }
        foreach (var c in crew) Detail(rows, new(c.Name, c.Arrived ? " " : Text.T("DOING_GOING")));
    }

    private void ShowFill(ResourceType type, List<Row> rows)
    {
        var economy = State.Economy;
        rows.Add(new(Text.T("RESOURCE_" + type), Text.T("RESOURCE_AMOUNT", Text.Number(economy.Stock(type), 0), Text.Amount(type, economy.Capacity(type), 0)), Fraction: Math.Min(1, economy.Fill(type))));
    }

    /// <summary>One button per cable, to take it away.</summary>
    private void ShowCables(Building b)
    {
        var cables = State.Cables.Where(c => c.Reaches(b.Id)).ToList();
        _cables.Visible = cables.Count > 0 && _expanded;
        while (_cableButtons.Count < cables.Count)
        {
            var other = new[] { -1 };
            var button = Make.Button("", () => { _session.Sim.RemoveCable(_session.Selection.Id, other[0]); Refresh(); }, "cable", Text.T("CABLE_REMOVE_HINT")).Into(_cables);
            button.Alignment = HorizontalAlignment.Left;
            button.AddThemeFontSizeOverride("font_size", 12);
            button.AddThemeConstantOverride("icon_max_width", 16);
            _cableButtons.Add((button, other));
        }
        for (var i = 0; i < _cableButtons.Count; i++)
        {
            var (button, other) = _cableButtons[i];
            button.Visible = i < cables.Count;
            if (i >= cables.Count) continue;
            other[0] = cables[i].Other(b.Id);
            button.Text = Text.T("CABLE_REMOVE", State.BuildingById(other[0]) is { } end ? Text.BuildingName(end.Def.Id) : "");
        }
    }

    private void ShowRequest()
    {
        if (State.BuildingById(_session.Selection.Id) is { } pad)
        {
            _people.SetPressedNoSignal(pad.AcceptsPeople);
            _trade.SetPressedNoSignal(pad.AcceptsTrade);
            _supplies.Text = State.SupplyIn >= 0 ? Text.T("PAD_SUPPLIES_COMING", Text.Whole(State.SupplyIn)) : Text.T("PAD_SUPPLIES");
        }
        _seats.Text = Text.T("PAD_REQUEST", State.Request.Values.Sum(), ArrivalSystem.Seats(State));
        foreach (var (role, label) in _wanted) label.Text = State.Request.GetValueOrDefault(role).ToString();
        var blocker = ArrivalSystem.Blocker(State);
        _call.Disabled = blocker != Refusal.None;
        _refusal.Text = blocker switch
        {
            Refusal.None => Text.T("PAD_READY", Text.Whole(ArrivalSystem.FlightSeconds(State))),
            Refusal.FlightComing => Text.T("REASON_FlightComing", Text.Whole(State.ArrivalIn)),
            Refusal.FlightCooldown => Text.T("REASON_FlightCooldown", Text.Whole(State.ArrivalCooldown)),
            Refusal.TooManyRequested => Text.T("REASON_TooManyRequested", ArrivalSystem.Seats(State)),
            Refusal.LowStability => Text.T("REASON_LowStability", Text.T("STABILITY_" + StabilitySystem.LevelOf(State)), Text.T("STABILITY_" + StabilityLevel.Good)),
            Refusal.LowWater => Text.T("REASON_LowWater", Text.Amount(ResourceType.Water, ArrivalSystem.Reserve(State, ResourceType.Water))),
            Refusal.LowFood => Text.T("REASON_LowFood", Text.Amount(ResourceType.Food, ArrivalSystem.Reserve(State, ResourceType.Food))),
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

    /// <param name="rate">In the units of the data: kW for energy, per minute for the rest.</param>
    private static Row Flow(ResourceType type, double rate) =>
        new(Text.T("RESOURCE_" + type), Text.Rate(type, rate, signed: true), rate >= 0 ? ThemeFactory.Accent : ThemeFactory.Warm);

    private bool ShowColonist(Colonist c)
    {
        _title.Text = c.Name;
        _toggle.Visible = _demolish.Visible = false;
        Subtitle($"{Text.T("SCIENTIST_CLASS", Text.T("ROLE_" + c.Role))}\n{Doing(State, c)}", HealthSystem.IsPatient(State, c) ? ThemeFactory.Danger : ThemeFactory.Ink);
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
            Need("NEED_Protein", c.Protein) with { Value = Text.T("MEATLESS_DAYS", Text.Whole(Math.Floor(HealthSystem.DaysWithoutMeat(State, c))), Text.Whole(State.Config.Balance.Health.MeatlessDays)) },
            Need("NEED_Rest", c.Rest),
            Need("NEED_Oxygen", c.Oxygen),
            new(Text.T("NEED_Radiation"), $"{Text.Whole(c.Radiation * 100)} % · {RadiationState(State, c)}", RadiationColor(State, c), c.Radiation),
            .. illness,
            new(Text.T("BUILDING_EFFICIENCY", Text.Whole(ColonistSystem.Efficiency(State, c) * 100))),
            .. c is { Job: JobType.Mine, Arrived: true } ? new[] { Digging(c, Text.T("MINE_UNIT")) } : [],
            .. MiningSystem.Carried(c) is var carried and > 0 && !(c is { Job: JobType.Mine, Arrived: true }) ? new[] { new Row(Text.T("CARRYING", Text.Amount(ResourceType.Ore, carried))) } : [],
            .. c.HasDrum ? new[] { new Row(Text.T("CARRYING_DRUM")) } : [],
            .. c.TreatmentProgress > 0 ? new[] { new Row(Text.T("TREATMENT"), Fraction: c.TreatmentProgress) } : [],
            .. c.Healing > 0 ? new[] { new Row(Text.T("HEALING"), Fraction: c.Healing) } : [],
        ]);
        return true;
    }

    /// <summary>How far the unit of ore that they are taking out is, and how many they already have.</summary>
    private Row Digging(Colonist c, string name) =>
        new(name, Text.T("MINE_LOAD", Text.Whole(MiningSystem.Progress(c) * 100), MiningSystem.Carried(c), State.Config.Balance.Mining.LoadSize), ThemeFactory.Accent, MiningSystem.Progress(c));

    private static Row Need(string key, double value) => new(Text.T(key), $"{Text.Whole(value * 100)} %",
        value < 0.25 ? ThemeFactory.Danger : value < 0.5 ? ThemeFactory.Warm : ThemeFactory.Accent, value);

    public static string Doing(GameState state, Colonist c)
    {
        if (ColonistSystem.IsCamping(c) && !c.OutOfOxygen)
            return Text.T(HealthSystem.NeedsMedic(state, c) ? "CAMPING_WaitingMedic" : "CAMPING_Rest");
        if (c.Job == JobType.Rest)
            return Text.T(HealthSystem.NeedsMedic(state, c) && HealthSystem.IsPatient(state, c) ? "RESTING_WaitingMedic" : HealthSystem.Bedridden(state, c) ? "RESTING_Recovering" : c.Withdrawn ? "RESTING_Withdrawn"
                : c.OutOfOxygen ? "RESTING_OutOfOxygen" : c.Tired ? "RESTING_Tired" : "DOING_Rest");
        var target = c.Job is JobType.Operate or JobType.Repair or JobType.Build && state.BuildingById(c.Target) is { } b ? Text.BuildingName(b.Def.Id) : "";
        if (c is { Job: JobType.Haul, HasDrum: true }) return Text.T("DOING_HaulDrum");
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
        var done = _session.Sim.Demolish(_session.Selection.Id);
        if (done.Ok) _session.Select(Selection.None);
        else _session.Hud.Toast(ToolController.Reason(done), "alert");
    }
}
