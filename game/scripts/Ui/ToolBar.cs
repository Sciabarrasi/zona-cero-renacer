using Godot;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>Tools at the bottom and, above them, the building menu.</summary>
public sealed partial class ToolBar : VBoxContainer
{
    private static readonly Dictionary<string, string> BuildingIcons = new()
    {
        ["corridor"] = "corridor", ["waste_store"] = "waste", ["compactor"] = "press", ["well"] = "water", ["greenhouse"] = "food",
        ["solar_panel"] = "sun", ["scrapyard"] = "scrap", ["workshop"] = "gear", ["housing"] = "home", ["depot"] = "store",
        ["pine"] = "tree", ["berm"] = "berm", ["water_tank"] = "tank", ["canteen"] = "canteen", ["factory"] = "factory", ["infirmary"] = "infirmary",
        ["airlock"] = "airlock", ["oxygen_pump"] = "oxygen", ["security_center"] = "shield", ["laboratory"] = "lab", ["landing_pad"] = "helicopter",
    };

    /// <summary>Sections of the building menu.</summary>
    private static readonly (string Id, string Icon)[] Categories =
        [("utilities", "energy"), ("common", "home"), ("extraction", "scrap"), ("terrain", "tree")];

    private readonly Dictionary<Tool, Button> _tools = [];
    private readonly Dictionary<string, (Button Tab, Control Cards)> _sections = [];
    private readonly List<(BuildingDef Def, Button Button, Dictionary<Sim.ResourceType, Label> Cost)> _cards = [];
    private GameSession _session = null!;
    private string _section = Categories[0].Id;
    private Button _heat = null!, _colony = null!, _roofs = null!;
    private PanelContainer _menu = null!, _legend = null!;

    public bool MenuOpen { get => _menu.Visible; set { _menu.Visible = value; Refresh(); } }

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
        menu.AddThemeConstantOverride("separation", 8);
        var tabs = new HBoxContainer().Into(menu);
        foreach (var (id, icon) in Categories)
        {
            var tab = Make.Button(Text.T("CATEGORY_" + id), () => { _section = id; Refresh(); }, icon, Text.T("CATEGORY_" + id + "_HINT")).Into(tabs);
            tab.ToggleMode = true;
            tab.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var grid = new GridContainer { Columns = 5 }.Into(menu);
            grid.AddThemeConstantOverride("h_separation", 6);
            grid.AddThemeConstantOverride("v_separation", 6);
            foreach (var def in session.Sim.State.Config.Buildings.Where(b => b.Buildable && b.Category == id)) AddCard(grid, def);
            _sections[id] = (tab, grid);
        }

        // The empty space on the right leaves room for the speed controls on narrow screens.
        var row = new HBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore }.Into(this);
        var panel = Make.Panel().Into(row);
        new Control { CustomMinimumSize = new Vector2(232, 0), MouseFilter = MouseFilterEnum.Ignore }.Into(row);
        panel.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 10, ThemeFactory.Line, 1, 8, 7));
        var bar = new HBoxContainer().Into(panel);
        AddTool(bar, Tool.Select, "select", "TOOL_SELECT", () => session.Tools.Use(Tool.Select));
        AddTool(bar, Tool.Measure, "geiger", "TOOL_MEASURE", () => session.Tools.Use(Tool.Measure));
        AddTool(bar, Tool.Clean, "clean", "TOOL_CLEAN", () => session.Tools.Use(Tool.Clean));
        AddTool(bar, Tool.Build, "build", "TOOL_BUILD", () => MenuOpen = !MenuOpen);
        AddTool(bar, Tool.Demolish, "demolish", "TOOL_DEMOLISH", () => session.Tools.Use(Tool.Demolish));
        new VSeparator().Into(bar);
        _heat = AddButton(bar, "heat", "TOOL_HEAT", session.ToggleHeatMap);
        _roofs = AddButton(bar, "roof", "TOOL_ROOFS", session.ToggleRoofs);
        _colony = AddButton(bar, "colony", "TOOL_COLONY", () => session.Hud.ToggleColony());
        session.Tools.Changed += Refresh;
    }

    public void Refresh()
    {
        var current = _session.Tools.Current;
        foreach (var (tool, button) in _tools)
            button.SetPressedNoSignal(tool == Tool.Build ? MenuOpen || current == Tool.Build : tool == current);
        _heat.SetPressedNoSignal(_session.Terrain.HeatMap);
        _colony.SetPressedNoSignal(_session.Hud.ColonyOpen);
        _legend.Visible = _session.Terrain.HeatMap;
        _roofs.SetPressedNoSignal(_session.BuildingsView.RoofsHidden);
        if (!MenuOpen) return;
        foreach (var (id, (tab, cards)) in _sections)
        {
            tab.SetPressedNoSignal(id == _section);
            cards.Visible = id == _section;
        }
        foreach (var (def, button, cost) in _cards)
        {
            var price = _session.Sim.CostOf(def);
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
        button.AddThemeConstantOverride("icon_max_width", 28);
        button.AddThemeFontSizeOverride("font_size", 13);
        button.CustomMinimumSize = new Vector2(88, 0);
        return button;
    }

    private void AddCard(Container grid, BuildingDef def)
    {
        var button = Make.Button("", () =>
        {
            _session.Tools.Use(Tool.Build, def);
            Refresh();
        }).Into(grid);
        button.ToggleMode = true;
        button.CustomMinimumSize = new Vector2(200, 62);
        button.TooltipText = Describe(def);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(button);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 7);
        Make.Image(BuildingIcons.GetValueOrDefault(def.Id, "build"), 26, ThemeFactory.Accent).Into(line);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
        texts.AddThemeConstantOverride("separation", -1);
        Make.Label(Text.BuildingName(def.Id), 13).Into(texts);
        var prices = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(texts);
        prices.AddThemeConstantOverride("separation", 4);
        var cost = new Dictionary<Sim.ResourceType, Label>();
        foreach (var type in def.Cost.Keys)
        {
            var (icon, color) = TopBar.Look(type);
            Make.Image(icon, 16, color).Into(prices);
            cost[type] = Make.Label(size: 13).Into(prices);
            cost[type].CustomMinimumSize = new Vector2(28, 0);
        }
        _cards.Add((def, button, cost));
    }

    private string Describe(BuildingDef def)
    {
        var lines = new List<string> { Text.BuildingDescription(def.Id), "", $"{Text.T("COST")}: {ToolController.CostText(_session.Sim.CostOf(def))}" };
        if (def.Produces.Count > 0) lines.Add($"{Text.T("BUILDING_PRODUCES")}: {Rates(def.Produces)}");
        if (def.Consumes.Count > 0) lines.Add($"{Text.T("BUILDING_CONSUMES")}: {Rates(def.Consumes)}");
        if (def.Storage.Count > 0) lines.Add($"{Text.T("BUILDING_STORES")}: {ToolController.CostText(def.Storage)}");
        foreach (var recipe in def.Recipes)
            lines.Add($"• {Text.T("RECIPE", Text.T("RECIPE_" + recipe.Id), Rates(recipe.Consumes), Rates(recipe.Produces), Text.T("ROLE_" + recipe.Role))}");
        if (def.Workers > 0) lines.Add(Text.T("BUILDING_NEEDS_WORKERS", def.Workers, def.Recipes.Count > 0 ? "" : $" ({Text.T("ROLE_" + def.Role)})"));
        if (def.Seats > 0) lines.Add(Text.T("BUILDING_SEATS", def.Seats));
        if (def.Patients > 0) lines.Add(Text.T("BUILDING_PATIENTS", def.Patients));
        if (def.OxygenFor > 0) lines.Add(Text.T("BUILDING_OXYGEN", Text.Number(def.OxygenFor)));
        if (def.RefillSpeed > 1) lines.Add(Text.T("BUILDING_REFILL", Text.Number(def.RefillSpeed)));
        if (def.Electrical) lines.Add(Text.T("BUILDING_ELECTRICAL"));
        lines.Add(Text.T("BUILDING_SIZE", def.Width, def.Height));
        if (def.Beds > 0) lines.Add(Text.T("BUILDING_BEDS", def.Beds));
        if (def.WasteEmission > 0) lines.Add(Text.T("BUILDING_EMITS", Text.Number(def.WasteEmission)));
        if (def.Fixation > 0) lines.Add(Text.T("BUILDING_FIXATION", Text.Number(def.FixationRadius)));
        if (def.AreaShielding > 0) lines.Add(Text.T("BUILDING_AREA_SHIELD", Text.Number(def.AreaShielding)));
        lines.Add(Text.T("BUILDING_MAX_LEVEL", Text.T("LEVEL_" + def.MaxLevel)));
        if (def.CostGrowth > 1) lines.Add(Text.T("COST_NEXT", Text.Number((def.CostGrowth - 1) * 100, 0)));
        return string.Join('\n', lines);
    }

    private static string Rates(Dictionary<Sim.ResourceType, double> rates) =>
        string.Join(", ", rates.Select(r => $"{Text.T("PER_MINUTE", Text.Number(r.Value))} {Text.T("RESOURCE_" + r.Key).ToLower()}"));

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
