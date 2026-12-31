using Godot;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>Tools at the bottom and, above them, the building menu.</summary>
public sealed partial class ToolBar : VBoxContainer
{
    private static readonly Dictionary<string, string> BuildingIcons = new()
    {
        ["corridor"] = "corridor", ["waste_store"] = "waste", ["compactor"] = "press", ["well"] = "water", ["greenhouse"] = "food",
        ["solar_panel"] = "sun", ["scrapyard"] = "scrap", ["miner_post"] = "pick", ["workshop"] = "gear", ["housing"] = "home", ["depot"] = "store",
        ["pine"] = "tree", ["berm"] = "berm", ["water_tank"] = "tank", ["canteen"] = "canteen", ["factory"] = "factory", ["infirmary"] = "infirmary",
        ["airlock"] = "airlock", ["oxygen_pump"] = "oxygen", ["security_center"] = "shield", ["laboratory"] = "lab", ["landing_pad"] = "helicopter",
        ["wind_turbine"] = "turbine", ["energy_collector"] = "battery",
        ["distribution_station"] = "network", ["river_intake"] = "intake", ["purifier"] = "purifier", ["bridge"] = "bridge",
        ["solar_field"] = "sun", ["solar_tower"] = "sun", ["deep_well"] = "water", ["water_plant"] = "water", ["vertical_farm"] = "food", ["biosphere"] = "food",
        ["residence"] = "home", ["home_tower"] = "home", ["recycling_plant"] = "scrap", ["materials_complex"] = "factory",
    };

    /// <summary>Sections of the building menu.</summary>
    private static readonly (string Id, string Icon)[] Categories =
        [("utilities", "energy"), ("common", "home"), ("extraction", "scrap"), ("terrain", "tree"), ("advanced", "blueprint")];

    public static string IconOf(BuildingDef def) => BuildingIcons.GetValueOrDefault(def.Id, "build");

    private readonly Dictionary<Tool, Button> _tools = [];
    private readonly Dictionary<string, (Button Tab, Control Cards)> _sections = [];
    private readonly List<(BuildingDef Def, Button Button, Dictionary<Sim.ResourceType, Label> Cost, TextureRect Icon)> _cards = [];
    private GameSession _session = null!;
    private string _section = Categories[0].Id;
    private Button _heat = null!, _colony = null!, _roofs = null!, _state = null!;
    private PanelContainer _menu = null!, _legend = null!;
    private HBoxContainer _options = null!, _sizes = null!;
    private readonly List<Button> _sizeButtons = [];
    private InteriorPanel _interior = null!;

    public bool MenuOpen
    {
        get => _menu.Visible;
        set
        {
            _menu.Visible = value;
            // Only one tool at a time: the one that was in the hand is put away.
            if (value && _session.Tools.Current is not (Tool.Select or Tool.Build)) _session.Tools.Use(Tool.Select);
            Refresh();
        }
    }

    public void Setup(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        Alignment = AlignmentMode.End;
        AddLegend();

        _menu = Make.Panel().Into(this);
        _menu.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _menu.Visible = false;
        var menu = new VBoxContainer().Into(_menu);
        menu.AddThemeConstantOverride("separation", 6);
        var tabs = new HBoxContainer().Into(menu);
        foreach (var (id, icon) in Categories)
        {
            var tab = Make.Button(Text.T("CATEGORY_" + id), () => { _section = id; Refresh(); }, icon, Text.T("CATEGORY_" + id + "_HINT")).Into(tabs);
            tab.ToggleMode = true;
            tab.AddThemeFontSizeOverride("font_size", 13);
            tab.AddThemeConstantOverride("icon_max_width", 18);
            tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var grid = new GridContainer { Columns = 5 }.Into(menu);
            grid.AddThemeConstantOverride("h_separation", 5);
            grid.AddThemeConstantOverride("v_separation", 5);
            foreach (var def in session.Sim.State.Config.Buildings.Where(b => b.Buildable && b.Category == id)
                // Of the advanced ones, the smaller of each line on top of the larger.
                .OrderBy(b => b.Improves is { } previous && session.Sim.State.Config.Building(previous).Blueprint > 0)) AddCard(grid, def);
            _sections[id] = (tab, grid);
        }
        _options = new HBoxContainer().Into(menu);
        _options.AddThemeConstantOverride("separation", 14);
        var turn = Make.Button(Text.T("PIECE_TURN"), session.Tools.Rotate, "turn", Text.T("TURN_HINT")).Into(_options);
        turn.AddThemeFontSizeOverride("font_size", 13);
        turn.AddThemeConstantOverride("icon_max_width", 16);
        _sizes = new HBoxContainer().Into(_options);
        Make.Label(Text.T("SIZE_CHOOSE"), 13, ThemeFactory.Muted).Into(_sizes);
        for (var i = 0; i < session.Sim.State.Config.Buildings.Max(b => b.SizeCount); i++)
        {
            var size = i;
            var button = Make.Button("", () => session.Tools.ChooseSize(size), tooltip: Text.T("SIZE_CHOOSE_HINT")).Into(_sizes);
            button.ToggleMode = true;
            button.AddThemeFontSizeOverride("font_size", 13);
            _sizeButtons.Add(button);
        }

        _interior = new InteriorPanel { Visible = false }.Into(this);
        _interior.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _interior.Setup(session);

        // The empty space on the right leaves room for the speed controls on narrow screens.
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore }.Into(this);
        var panel = Make.Panel().Into(row);
        new Control { CustomMinimumSize = new Vector2(238, 0), MouseFilter = MouseFilterEnum.Ignore }.Into(row);
        panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 10, ThemeFactory.Line, 1, 6, 5));
        var bar = new HBoxContainer().Into(panel);
        bar.AddThemeConstantOverride("separation", 4);
        AddTool(bar, Tool.Select, "select", "TOOL_SELECT", () => session.Tools.Use(Tool.Select));
        AddTool(bar, Tool.Measure, "geiger", "TOOL_MEASURE", () => session.Tools.Use(Tool.Measure));
        AddTool(bar, Tool.Clean, "clean", "TOOL_CLEAN", () => session.Tools.Use(Tool.Clean));
        AddTool(bar, Tool.Build, "build", "TOOL_BUILD", () => MenuOpen = !MenuOpen);
        AddTool(bar, Tool.Cable, "cable", "TOOL_CABLE", () => session.Tools.Use(Tool.Cable));
        AddTool(bar, Tool.Demolish, "demolish", "TOOL_DEMOLISH", () => session.Tools.Use(Tool.Demolish));
        new VSeparator().Into(bar);
        _heat = AddButton(bar, "heat", "TOOL_HEAT", session.ToggleHeatMap);
        _roofs = AddButton(bar, "roof", "TOOL_ROOFS", session.ToggleRoofs);
        _colony = AddButton(bar, "colony", "TOOL_COLONY", () => session.Hud.ToggleColony());
        _state = AddButton(bar, "state", "TOOL_STATE", () => session.Hud.ToggleState());
        session.Tools.Changed += () =>
        {
            if (session.Tools.Current is not (Tool.Select or Tool.Build)) _menu.Visible = false;
            Refresh();
        };
    }

    /// <summary>Opens the menu with a building already chosen.</summary>
    public void Choose(BuildingDef def)
    {
        _section = def.Category;
        MenuOpen = true;
        _session.Tools.Use(Tool.Build, def);
    }

    public void Refresh()
    {
        var current = _session.Tools.Current;
        foreach (var (tool, button) in _tools)
            button.SetPressedNoSignal(tool == Tool.Build ? MenuOpen || current == Tool.Build : tool == current && !MenuOpen);
        _heat.SetPressedNoSignal(_session.Terrain.HeatMap);
        _colony.SetPressedNoSignal(_session.Hud.ColonyOpen);
        _state.SetPressedNoSignal(_session.Hud.StateOpen);
        _state.Text = $"{Text.T("TOOL_STATE")} · {_session.Sim.State.StatePoints}";
        _legend.Visible = _session.Terrain.HeatMap;
        _roofs.SetPressedNoSignal(_session.BuildingsView.RoofsHidden);
        _interior.Refresh();
        if (!MenuOpen) return;
        var blueprint = _session.Tools.Blueprint;
        _options.Visible = blueprint is { Turnable: true };
        _sizes.Visible = blueprint is { SizeCount: > 1 };
        for (var i = 0; _sizes.Visible && i < _sizeButtons.Count; i++)
        {
            _sizeButtons[i].Visible = i < blueprint!.SizeCount;
            if (!_sizeButtons[i].Visible) continue;
            var size = blueprint.Footprint(i, _session.Tools.BuildTurn);
            _sizeButtons[i].Text = $"{size.Width} × {size.Height}";
            _sizeButtons[i].SetPressedNoSignal(i == _session.Tools.Size);
        }
        foreach (var (id, (tab, cards)) in _sections)
        {
            tab.SetPressedNoSignal(id == _section);
            cards.Visible = id == _section;
        }
        foreach (var (def, button, cost, picture) in _cards)
        {
            var known = Sim.Colony.MilestoneSystem.Knows(_session.Sim.State, def);
            // Without its blueprint, a padlock in place of its picture.
            picture.Texture = Make.Icon(known ? IconOf(def) : "lock");
            picture.Modulate = known ? ThemeFactory.Accent : ThemeFactory.Warm;
            button.GetChild<Control>(0).Modulate = known ? Colors.White : new Color(1, 1, 1, 0.65f);
            var price = _session.Sim.CostOf(def, blueprint == def ? _session.Tools.Size : 0);
            foreach (var (type, label) in cost)
            {
                label.Text = Text.Number(price[type]);
                label.Tint(price[type] <= _session.Sim.State.Economy.Stock(type) ? ThemeFactory.Ink : ThemeFactory.Danger);
            }
            button.SetPressedNoSignal(_session.Tools.Blueprint == def);
        }
    }

    private void AddTool(Container bar, Tool tool, string icon, string key, Action pressed) => _tools[tool] = AddButton(bar, icon, key, pressed);

    private Button AddButton(Container bar, string icon, string key, Action pressed)
    {
        var button = Make.Button(Text.T(key), () => { pressed(); Refresh(); }, icon, Text.T(key + "_HINT")).Into(bar);
        button.ToggleMode = true;
        button.IconAlignment = HorizontalAlignment.Center;
        button.VerticalIconAlignment = VerticalAlignment.Top;
        button.AddThemeConstantOverride("icon_max_width", 22);
        button.AddThemeFontSizeOverride("font_size", 12);
        button.CustomMinimumSize = new Vector2(74, 0);
        return button;
    }

    private void AddCard(Container grid, BuildingDef def)
    {
        var button = Make.Button("", () =>
        {
            // Without its blueprint, where to get it.
            if (Sim.Colony.MilestoneSystem.Knows(_session.Sim.State, def)) _session.Tools.Use(Tool.Build, def);
            else _session.Hud.ShowState(StateTab.Blueprints);
            Refresh();
        }).Into(grid);
        button.ToggleMode = true;
        button.CustomMinimumSize = new Vector2(186, 50);
        button.TooltipText = Describe(def);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(button);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 6);
        var picture = Make.Image(IconOf(def), 23, ThemeFactory.Accent).Into(line);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
        texts.AddThemeConstantOverride("separation", -1);
        Make.Label(Text.BuildingName(def.Id), 13).Into(texts);
        var prices = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(texts);
        prices.AddThemeConstantOverride("separation", 4);
        var cost = new Dictionary<Sim.ResourceType, Label>();
        foreach (var type in def.Cost.Keys)
        {
            var (icon, color) = TopBar.Look(type);
            Make.Image(icon, 14, color).Into(prices);
            cost[type] = Make.Label(size: 12).Into(prices);
            cost[type].CustomMinimumSize = new Vector2(def.Cost.Count > 3 ? 0 : 24, 0);
        }
        _cards.Add((def, button, cost, picture));
    }

    public string Describe(BuildingDef def)
    {
        var lines = new List<string> { Text.BuildingDescription(def.Id), "", $"{Text.T("COST")}: {ToolController.CostText(_session.Sim.CostOf(def))}{(def.Bridge ? " " + Text.T("BRIDGE_PER_CELL") : "")}" };
        if (def.Produces.Count > 0) lines.Add($"{Text.T("BUILDING_PRODUCES")}: {Rates(def.Produces)}");
        if (def.Consumes.Count > 0) lines.Add($"{Text.T("BUILDING_CONSUMES")}: {Rates(def.Consumes)}");
        if (def.Storage.Count > 0) lines.Add($"{Text.T("BUILDING_STORES")}: {ToolController.CostText(def.Storage)}");
        if (def.PowerSource != PowerSource.Constant) lines.Add(Text.T("BUILDING_SOURCE_" + def.PowerSource));
        if (def.Workers > 0) lines.Add(Text.T("BUILDING_NEEDS_WORKERS", def.Workers, $" ({Text.T("ROLE_" + def.Role)})"));
        if (def.Interior)
        {
            if (def.Starter.Count > 0) lines.Add(Text.T("BUILDING_COMES_WITH", string.Join(", ", def.Starter.GroupBy(s => s.Id).Select(g => $"{g.Count()} × {Text.FurnitureName(g.Key).ToLower()}"))));
            lines.Add(Text.T("BUILDING_INTERIOR", string.Join(", ", _session.Sim.State.Config.Furniture.Where(f => f.Rooms.Contains(def.Id)).Select(f => Text.FurnitureName(f.Id).ToLower()))));
        }
        if (def.Seats > 0) lines.Add(Text.T("BUILDING_SEATS", def.Seats));
        if (def.Patients > 0) lines.Add(Text.T("BUILDING_PATIENTS", def.Patients));
        if (def.OxygenFor > 0) lines.Add(Text.T("BUILDING_OXYGEN", Text.Number(def.OxygenFor)));
        if (def.RefillSpeed > 1) lines.Add(Text.T("BUILDING_REFILL", Text.Number(def.RefillSpeed)));
        if (def.Electrical) lines.Add(Text.T("BUILDING_ELECTRICAL"));
        if (def.Distribution) lines.Add(Text.T("BUILDING_DISTRIBUTION", Text.Number(_session.Sim.State.Config.Balance.Distribution.StationReach)));
        if (def.Bridge) lines.Add(Text.T("BRIDGE_LENGTH", _session.Sim.State.Config.Balance.Bridges.MaxLength));
        else lines.Add(Text.T("BUILDING_SIZE", string.Join(", ", Enumerable.Range(0, def.SizeCount).Select(i => $"{def.SizeAt(i).Width} × {def.SizeAt(i).Height}"))));
        if (def.Beds > 0) lines.Add(Text.T("BUILDING_BEDS", def.Beds));
        if (def.Comfort > 0) lines.Add(Text.T("PIECE_COMFORT", Text.Number(def.Comfort)));
        if (def.Blueprint > 0) lines.Add(Text.T("BUILDING_BLUEPRINT", def.Blueprint));
        if (def.WasteEmission > 0) lines.Add(Text.T("BUILDING_EMITS", Text.Number(def.WasteEmission)));
        if (def.Fixation > 0) lines.Add(Text.T("BUILDING_FIXATION", Text.Number(def.FixationRadius)));
        if (def.AreaShielding > 0) lines.Add(Text.T("BUILDING_AREA_SHIELD", Text.Number(def.AreaShielding)));
        lines.Add(Text.T("BUILDING_MAX_LEVEL", Text.T("LEVEL_" + def.MaxLevel)));
        if (def.CostGrowth > 1) lines.Add(Text.T("COST_NEXT", Text.Number((def.CostGrowth - 1) * 100, 0)));
        // A long list of pieces must not make a tooltip as wide as the screen.
        return string.Join('\n', lines.Select(l => Wrap(l, 70)));
    }

    private static string Wrap(string text, int width)
    {
        var (result, length) = (new System.Text.StringBuilder(), 0);
        foreach (var word in text.Split(' '))
        {
            if (length > 0 && length + word.Length > width) { result.Append("\n   "); length = 3; }
            else if (length > 0) { result.Append(' '); length++; }
            result.Append(word);
            length += word.Length;
        }
        return result.ToString();
    }

    public static string Rates(Dictionary<Sim.ResourceType, double> rates) => string.Join(", ", rates.Select(r => Text.RateOf(r.Key, r.Value)));

    /// <summary>What each colour and pattern of the heat map means.</summary>
    private void AddLegend()
    {
        _legend = Make.Panel().Into(this);
        _legend.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        _legend.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 8, ThemeFactory.Line, 1, 10, 6));
        var bar = new HBoxContainer().Into(_legend);
        bar.AddThemeConstantOverride("separation", 14);
        var r = _session.Sim.State.Config.Balance.Radiation;
        Item("LEVEL_UNKNOWN", "", "3a4144", "···");
        Item("LEVEL_Safe", $"< {r.CautionFrom}", "289479", "");
        Item("LEVEL_Caution", $"{r.CautionFrom}–{r.DangerFrom}", "edb447", "/ /");
        Item("LEVEL_Danger", $"{r.DangerFrom}–{r.LethalFrom}", "d2502a", "X X");
        Item("LEVEL_Lethal", $"≥ {r.LethalFrom} µSv/h", "6f1f8a", "• •");

        void Item(string key, string range, string color, string pattern)
        {
            var item = new HBoxContainer().Into(bar);
            var swatch = new PanelContainer { CustomMinimumSize = new Vector2(34, 20), SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(item);
            swatch.AddThemeStyleboxOverride("panel", ThemeFactory.Box(new Color(color), 3, Colors.Black, 1, 0));
            var mark = Make.Label(pattern, 12, Colors.White).Into(swatch);
            mark.HorizontalAlignment = HorizontalAlignment.Center;
            Make.Label($"{Text.T(key)} {range}", 13).Into(item);
        }
    }
}
