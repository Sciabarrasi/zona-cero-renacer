using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

public enum StateTab { Milestones, Supplies, Blueprints }

/// <summary>
/// Dealings with the State that sent the expedition: what it recognises, and what its points can be exchanged for. One thing
/// at a time, in three tabs.
/// </summary>
public sealed partial class StatePanel : PanelContainer
{
    private const float PanelWidth = 640;

    private sealed record Goal(Control Box, TextureRect Icon, Label Name, Label Hint, ProgressBar Bar, Label Progress, Label Points);
    private sealed record Crate(SupplyCrateDef Def, Label Contents, Label Price, Label Count);
    private sealed record Card(BuildingDef Def, PanelContainer Box, Button Get, Dictionary<ResourceType, Label> Cost);

    private readonly Dictionary<StateTab, (Button Button, Control Page)> _tabs = [];
    private readonly List<Button> _stages = [], _sizes = [];
    private readonly List<Goal> _goals = [];
    private readonly List<Crate> _crates = [];
    private readonly List<Card> _cards = [];
    private GameSession _session = null!;
    private Label _points = null!, _total = null!, _refusal = null!;
    private Button _call = null!;
    private StateTab _tab;
    /// <summary>0 = the first one with something left to do.</summary>
    private int _stage;

    private GameState State => _session.Sim.State;

    public void Setup(GameSession session)
    {
        _session = session;
        CustomMinimumSize = new Vector2(PanelWidth, 0);
        var box = new VBoxContainer().Into(this);
        box.AddThemeConstantOverride("separation", 9);
        var header = new HBoxContainer().Into(box);
        Make.Image("state", 26, ThemeFactory.Accent).Into(header);
        Make.Label(Text.T("STATE_TITLE"), 20).Into(header).SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _points = Make.Label(size: 20, color: ThemeFactory.Warm).Into(header);
        _points.MouseFilter = MouseFilterEnum.Stop;
        _points.TooltipText = Text.T("STATE_POINTS_HINT");
        Make.Button("×", () => session.Hud.ToggleState()).Into(header);

        var tabs = new HBoxContainer().Into(box);
        foreach (var (tab, icon) in new[] { (StateTab.Milestones, "medal"), (StateTab.Supplies, "helicopter"), (StateTab.Blueprints, "blueprint") })
        {
            var button = Toggle(tabs, Text.T("STATE_TAB_" + tab), () => { _tab = tab; Refresh(); }, icon);
            var page = new VBoxContainer().Into(box);
            page.AddThemeConstantOverride("separation", 7);
            _tabs[tab] = (button, page);
            // Without a width, a text that wraps asks for a very tall panel until the first layout.
            Make.Label(Text.T($"STATE_TAB_{tab}_HINT"), 13, ThemeFactory.Muted, wrap: true).Into(page).CustomMinimumSize = new Vector2(PanelWidth - 26, 0);
        }
        AddMilestones((Container)_tabs[StateTab.Milestones].Page);
        AddSupplies((Container)_tabs[StateTab.Supplies].Page);
        AddBlueprints((Container)_tabs[StateTab.Blueprints].Page);
    }

    /// <summary>The first time a tab is seen its texts do not know their width yet, and ask for much more height than they need.</summary>
    public override void _Process(double delta)
    {
        if (Visible && Size.Y > GetCombinedMinimumSize().Y + 1) ResetSize();
    }

    public void Open(StateTab tab)
    {
        (_tab, _stage, Visible) = (tab, 0, true);
        Refresh();
        ResetSize();
    }

    public void Refresh()
    {
        if (!Visible) return;
        _points.Text = Text.T("STATE_POINTS", State.StatePoints);
        foreach (var (tab, (button, page)) in _tabs)
        {
            button.SetPressedNoSignal(tab == _tab);
            page.Visible = tab == _tab;
        }
        if (_tab == StateTab.Milestones) RefreshMilestones();
        else if (_tab == StateTab.Supplies) RefreshSupplies();
        else RefreshBlueprints();
        ResetSize();
    }

    private static Button Toggle(Container parent, string text, Action pressed, string? icon = null)
    {
        var button = Make.Button(text, pressed, icon).Into(parent);
        button.ToggleMode = true;
        button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        button.AddThemeFontSizeOverride("font_size", 14);
        button.AddThemeConstantOverride("icon_max_width", 19);
        return button;
    }

    // ---- What it recognises ----

    private void AddMilestones(Container page)
    {
        var stages = State.Config.Milestones.GroupBy(m => m.Stage).ToList();
        var bar = new HBoxContainer().Into(page);
        foreach (var stage in stages) _stages.Add(Toggle(bar, "", () => { _stage = stage.Key; Refresh(); }));
        for (var i = 0; i < stages.Max(s => s.Count()); i++)
        {
            var line = new HBoxContainer { CustomMinimumSize = new Vector2(0, 40) }.Into(page);
            line.AddThemeConstantOverride("separation", 10);
            var icon = Make.Image("medal", 22).Into(line);
            var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
            texts.AddThemeConstantOverride("separation", 0);
            var name = Make.Label(size: 14).Into(texts);
            var hint = Make.Label(size: 12, color: ThemeFactory.Muted).Into(texts);
            var progress = Make.Label(size: 12).Into(line);
            progress.HorizontalAlignment = HorizontalAlignment.Right;
            progress.CustomMinimumSize = new Vector2(92, 0);
            var fill = new ProgressBar { Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(110, 7), SizeFlagsVertical = SizeFlags.ShrinkCenter, MouseFilter = MouseFilterEnum.Ignore }.Into(line);
            var points = Make.Label(size: 15, color: ThemeFactory.Warm).Into(line);
            points.CustomMinimumSize = new Vector2(48, 0);
            points.HorizontalAlignment = HorizontalAlignment.Right;
            _goals.Add(new Goal(line, icon, name, hint, fill, progress, points));
        }
    }

    private void RefreshMilestones()
    {
        var all = State.Config.Milestones;
        bool Done(MilestoneDef m) => State.CompletedMilestones.Contains(m.Id);
        var shown = _stage > 0 ? _stage : (all.FirstOrDefault(m => !Done(m)) ?? all[^1]).Stage;
        for (var i = 0; i < _stages.Count; i++)
        {
            var stage = all.Where(m => m.Stage == i + 1).ToList();
            _stages[i].Text = $"{Text.T("STAGE_" + (i + 1))} {stage.Count(Done)}/{stage.Count}";
            _stages[i].SetPressedNoSignal(i + 1 == shown);
        }
        var goals = all.Where(m => m.Stage == shown).ToList();
        for (var i = 0; i < _goals.Count; i++)
        {
            var line = _goals[i];
            line.Box.Visible = i < goals.Count;
            if (i >= goals.Count) continue;
            var (goal, done) = (goals[i], Done(goals[i]));
            var progress = done ? goal.Target : Math.Min(MilestoneSystem.Progress(State, goal), goal.Target);
            line.Icon.Texture = Make.Icon(done ? "check" : "medal");
            line.Icon.Modulate = done ? ThemeFactory.Accent : ThemeFactory.Muted;
            line.Name.Text = Text.T("MILESTONE_" + goal.Id);
            line.Name.Tint(done ? ThemeFactory.Accent : ThemeFactory.Ink);
            line.Hint.Text = Text.T($"MILESTONE_{goal.Id}_HINT");
            line.Bar.MaxValue = goal.Target;
            line.Bar.Value = progress;
            line.Progress.Text = done ? Text.T("MILESTONE_DONE") : $"{Text.Number(Math.Floor(progress), 0)} / {Text.Number(Math.Ceiling(goal.Target), 0)}";
            line.Points.Text = "+" + goal.Points;
            line.Points.Tint(done ? ThemeFactory.Muted : ThemeFactory.Warm);
        }
    }

    // ---- Supplies ----

    private void AddSupplies(Container page)
    {
        var supplies = State.Config.Supplies;
        var bar = new HBoxContainer().Into(page);
        for (var i = 0; i < supplies.Sizes.Count; i++)
        {
            var size = i;
            _sizes.Add(Toggle(bar, Text.T("SUPPLY_SIZE_" + supplies.Sizes[i].Id), () => { _session.Sim.SetOrderSize(size); Refresh(); }));
        }
        foreach (var crate in supplies.Crates)
        {
            var line = new HBoxContainer { CustomMinimumSize = new Vector2(0, 36) }.Into(page);
            line.AddThemeConstantOverride("separation", 10);
            var (icon, color) = TopBar.Look(crate.Contents.Keys.First());
            Make.Image(icon, 21, color).Into(line);
            var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
            texts.AddThemeConstantOverride("separation", 0);
            Make.Label(Text.T("SUPPLY_" + crate.Id), 14).Into(texts);
            var contents = Make.Label(size: 12, color: ThemeFactory.Muted).Into(texts);
            var price = Make.Label(size: 14, color: ThemeFactory.Warm).Into(line);
            price.CustomMinimumSize = new Vector2(80, 0);
            price.HorizontalAlignment = HorizontalAlignment.Right;
            var count = Make.Stepper(line, 30, by => { _session.Sim.SetOrder(crate.Id, State.Order.GetValueOrDefault(crate.Id) + by); Refresh(); });
            _crates.Add(new Crate(crate, contents, price, count));
        }
        new HSeparator().Into(page);
        var foot = new HBoxContainer().Into(page);
        foot.AddThemeConstantOverride("separation", 12);
        var summary = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill }.Into(foot);
        summary.AddThemeConstantOverride("separation", 1);
        _total = Make.Label(size: 15).Into(summary);
        _refusal = Make.Label(size: 13, wrap: true).Into(summary);
        _refusal.CustomMinimumSize = new Vector2(380, 0);
        _call = Make.Button(Text.T("SUPPLY_CALL"), () => { _session.Sim.RequestSupplies(); Refresh(); }, "helicopter").Into(foot);
        _call.SizeFlagsVertical = SizeFlags.ShrinkCenter;
    }

    private void RefreshSupplies()
    {
        for (var i = 0; i < _sizes.Count; i++) _sizes[i].SetPressedNoSignal(i == State.OrderSize);
        var size = State.Config.Supplies.Sizes[State.OrderSize];
        foreach (var (def, contents, price, count) in _crates)
        {
            contents.Text = string.Join(" · ", def.Contents.Select(c => Text.AmountOf(c.Key, c.Value * size.Contents)));
            price.Text = Text.T("STATE_POINTS", (int)SupplySystem.PriceOf(State, def));
            count.Text = State.Order.GetValueOrDefault(def.Id).ToString();
        }
        _total.Text = Text.T("SUPPLY_TOTAL", SupplySystem.CratesOrdered(State), State.Config.Supplies.CratesPerFlight, SupplySystem.Price(State));
        var blocker = SupplySystem.Blocker(State);
        _call.Disabled = blocker != Refusal.None;
        _refusal.Text = blocker switch
        {
            Refusal.None => Text.T("PAD_READY", Text.Whole(SupplySystem.FlightSeconds(State))),
            Refusal.SuppliesComing => Text.T("REASON_SuppliesComing", Text.Whole(State.SupplyIn)),
            Refusal.SuppliesCooldown => Text.T("REASON_SuppliesCooldown", Text.Whole(State.SupplyCooldown)),
            _ => Text.T("REASON_" + blocker),
        };
        _refusal.Tint(blocker is Refusal.None or Refusal.SuppliesComing ? ThemeFactory.Accent : ThemeFactory.Warm);
    }

    // ---- Blueprints ----

    private void AddBlueprints(Container page)
    {
        var grid = new GridContainer { Columns = 2 }.Into(page);
        grid.AddThemeConstantOverride("h_separation", 8);
        grid.AddThemeConstantOverride("v_separation", 6);
        // Each line of buildings on its own row, from the smaller to the larger.
        var advanced = State.Config.Buildings.Where(b => b.Blueprint > 0).ToList();
        foreach (var first in advanced.Where(b => State.Config.Building(b.Improves!).Blueprint == 0))
            for (var def = first; def is not null; def = advanced.Find(b => b.Improves == def.Id)) AddCard(grid, def);
    }

    private void AddCard(Container grid, BuildingDef def)
    {
        var box = new PanelContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill, TooltipText = _session.Hud.Describe(def) }.Into(grid);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(box);
        Make.Image(ToolBar.IconOf(def), 24, ThemeFactory.Accent).Into(line);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsHorizontal = SizeFlags.ExpandFill, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
        texts.AddThemeConstantOverride("separation", -1);
        Make.Label(Text.BuildingName(def.Id), 14).Into(texts);
        Make.Label(Benefit(def), 12, ThemeFactory.Accent).Into(texts);
        var prices = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(texts);
        prices.AddThemeConstantOverride("separation", 4);
        var cost = new Dictionary<ResourceType, Label>();
        foreach (var type in def.Cost.Keys)
        {
            var (icon, color) = TopBar.Look(type);
            Make.Image(icon, 13, color).Into(prices);
            cost[type] = Make.Label(size: 12).Into(prices);
        }
        var get = Make.Button("", () =>
        {
            if (MilestoneSystem.Knows(State, def)) { _session.Hud.ToggleState(); _session.Hud.ShowBuilding(def); }
            else { _session.Sim.BuyBlueprint(def); Refresh(); }
        }).Into(line);
        get.AddThemeFontSizeOverride("font_size", 13);
        get.AddThemeConstantOverride("icon_max_width", 16);
        get.CustomMinimumSize = new Vector2(92, 0);
        get.SizeFlagsVertical = SizeFlags.ShrinkCenter;
        _cards.Add(new Card(def, box, get, cost));
    }

    private void RefreshBlueprints()
    {
        foreach (var (def, box, get, cost) in _cards)
        {
            var (known, blocker) = (MilestoneSystem.Knows(State, def), MilestoneSystem.BlueprintBlocker(State, def));
            box.AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Raised, 7, known ? ThemeFactory.Accent : ThemeFactory.Line, 1, 8, 5));
            get.Text = known ? Text.T("BLUEPRINT_BUILD") : Text.T("STATE_POINTS", def.Blueprint);
            get.Icon = Make.Icon(known ? "build" : blocker == Refusal.NeedsPreviousBlueprint ? "lock" : "blueprint");
            get.Disabled = !known && blocker != Refusal.None;
            get.TooltipText = known ? Text.T("BLUEPRINT_BUILD_HINT") : blocker switch
            {
                Refusal.None => Text.T("BLUEPRINT_GET_HINT"),
                Refusal.NeedsPreviousBlueprint => Text.T("BLUEPRINT_AFTER", Text.BuildingName(def.Improves!)),
                Refusal.NotEnoughPoints => Text.T("BLUEPRINT_MISSING", def.Blueprint - State.StatePoints),
                _ => Text.T("REASON_" + blocker),
            };
            foreach (var (type, amount) in _session.Sim.CostOf(def))
            {
                cost[type].Text = Text.Number(amount);
                // What does not even fit in the stores is the first thing to solve.
                cost[type].Tint(State.Economy.Capacity(type) < amount ? ThemeFactory.Danger : ThemeFactory.Ink);
            }
        }
    }

    /// <summary>Its size, what it is for and how many times the building of always that is.</summary>
    private string Benefit(BuildingDef def)
    {
        var config = State.Config;
        var root = def;
        while (root.Improves is { } previous) root = config.Building(previous);
        var type = def.Beds > 0 ? (ResourceType?)null : def.Produces.Keys.First();
        double Gives(BuildingDef b) => type is { } t ? b.Produces.GetValueOrDefault(t) + b.Starter.Sum(s => config.FurnitureOf(s.Id).Produces.GetValueOrDefault(t))
            : b.Beds + b.Starter.Sum(s => config.FurnitureOf(s.Id).Beds);
        var what = type is { } made ? Text.Rate(made, Gives(def)) : Text.T("BLUEPRINT_BEDS", def.Beds);
        return $"{def.Width} × {def.Height} · {what} (×{Text.Number(Gives(def) / Gives(root), 0)})";
    }
}
