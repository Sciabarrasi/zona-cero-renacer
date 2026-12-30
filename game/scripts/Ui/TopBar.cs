using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.Ui;

/// <summary>Resources, population, reclaimed zone and menu. Hovering a resource shows where it comes from and where it goes.</summary>
public sealed partial class TopBar : PanelContainer
{
    private static readonly Dictionary<ResourceType, (string Icon, Color Color)> Looks = new()
    {
        [ResourceType.Energy] = ("energy", new("ffd45e")),
        [ResourceType.Water] = ("water", new("7fc8f0")),
        [ResourceType.Food] = ("food", new("a9db7a")),
        [ResourceType.Meat] = ("meat", new("f0a08c")),
        [ResourceType.Scrap] = ("scrap", new("d9a184")),
        [ResourceType.Ore] = ("ore", new("c9a06a")),
        [ResourceType.Zirconium] = ("zirconium", new("cfd8e6")),
        [ResourceType.Mycelium] = ("mycelium", new("efd9b4")),
        [ResourceType.Spares] = ("spares", new("9fc4c9")),
        [ResourceType.Weapons] = ("weapons", new("a9b4e8")),
        [ResourceType.Medicine] = ("medicine", new("8fe0c0")),
        [ResourceType.Waste] = ("waste", new("d9b8f0")),
    };

    /// <summary>Having none of these is not a problem by itself.</summary>
    private static readonly ResourceType[] Optional = [ResourceType.Ore, ResourceType.Zirconium, ResourceType.Mycelium, ResourceType.Scrap, ResourceType.Meat, ResourceType.Weapons];

    private readonly Dictionary<ResourceType, (Label Amount, Label Balance, Control Box)> _resources = [];
    private GameSession _session = null!;
    private Label _people = null!, _peopleNote = null!, _reclaimed = null!;
    private Control _peopleBox = null!;
    private ProgressBar _reclaimedBar = null!;
    private PanelContainer _details = null!;
    private RowList _detailRows = null!;
    private ResourceType? _hovered;
    private bool _peopleHovered;

    public static (string Icon, Color Color) Look(ResourceType type) => Looks[type];

    public void Setup(GameSession session, Control root)
    {
        _session = session;
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 0, ThemeFactory.Line, 0, 8, 5));
        var bar = new HBoxContainer().Into(this);
        bar.AddThemeConstantOverride("separation", 2);

        foreach (var (type, look) in Looks)
        {
            var (box, amount, balance) = Entry(bar, look.Icon, look.Color, 78);
            box.MouseEntered += () => { _hovered = type; Refresh(); };
            box.MouseExited += () => { if (_hovered == type) _hovered = null; Refresh(); };
            _resources[type] = (amount, balance, box);
        }
        (_peopleBox, _people, _peopleNote) = Entry(bar, "people", ThemeFactory.Ink, 86);
        _peopleBox.MouseEntered += () => { _peopleHovered = true; Refresh(); };
        _peopleBox.MouseExited += () => { _peopleHovered = false; Refresh(); };

        new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore }.Into(bar);

        var zone = new VBoxContainer { CustomMinimumSize = new Vector2(96, 0), TooltipText = Text.T("RECLAIMED_HINT"), MouseFilter = MouseFilterEnum.Stop }.Into(bar);
        zone.AddThemeConstantOverride("separation", 2);
        _reclaimed = Make.Label(size: 14, color: ThemeFactory.Accent).Into(zone);
        _reclaimedBar = new ProgressBar { MaxValue = 100, Step = 0, ShowPercentage = false, CustomMinimumSize = new Vector2(0, 8), MouseFilter = MouseFilterEnum.Ignore }.Into(zone);

        Make.Button("", () => session.Hud.OpenPauseMenu(), "menu", Text.T("PAUSE_TITLE")).Into(bar);

        _details = Make.Panel(250).Into(root);
        _details.MouseFilter = MouseFilterEnum.Ignore;
        _details.Visible = false;
        _detailRows = new RowList().Into(_details);
    }

    public void Refresh()
    {
        var state = _session.Sim.State;
        var economy = state.Economy;
        foreach (var (type, (amount, balance, _)) in _resources)
        {
            var (stock, capacity, rate) = (economy.Stock(type), economy.Capacity(type), economy.Flows.PerMinute(type));
            amount.Text = $"{Text.Number(stock, stock < 10 ? 1 : 0)}/{Text.Number(capacity, 0)}";
            balance.Text = Text.T("PER_MINUTE", Text.Signed(rate));
            // For waste, more is worse.
            var bad = type == ResourceType.Waste ? stock > capacity * 0.8 : !Optional.Contains(type) && stock <= 0.01 || rate < -0.05 && stock < -rate * 3;
            amount.Tint(bad ? ThemeFactory.Danger : ThemeFactory.Ink);
            var good = type == ResourceType.Waste ? rate < -0.05 : rate > 0.05;
            balance.Tint(good ? ThemeFactory.Accent : Math.Abs(rate) <= 0.05 ? ThemeFactory.Muted : ThemeFactory.Warm);
        }
        _people.Text = $"{state.Colonists.Count}/{state.Beds}";
        _peopleNote.Text = state.ArrivalIn >= 0 ? $"+ {Text.Whole(state.ArrivalIn)} s" : Text.T("STABILITY_" + StabilitySystem.LevelOf(state));
        _peopleNote.Tint(state.ArrivalIn >= 0 ? ThemeFactory.Accent : ColonyPanel.StabilityColor(StabilitySystem.LevelOf(state)));
        _reclaimed.Text = Text.T("RECLAIMED_SHORT", Text.Number(state.Grid.ReclaimedPercent));
        _reclaimedBar.Value = state.Grid.ReclaimedPercent;
        RefreshDetails(state);
    }

    private void RefreshDetails(GameState state)
    {
        var anchor = _hovered is { } h ? _resources[h].Box : _peopleHovered ? _peopleBox : null;
        _details.Visible = anchor is not null;
        if (anchor is null) return;

        var rows = new List<Row>();
        if (_hovered is { } type)
        {
            var economy = state.Economy;
            rows.Add(new(Text.T("RESOURCE_" + type), Text.T("RESOURCE_AMOUNT", Text.Number(economy.Stock(type)), Text.Number(economy.Capacity(type))), Heading: true));
            rows.Add(new(Text.T($"RESOURCE_{type}_DESC"), Color: ThemeFactory.Muted));
            var flows = economy.Flows.Breakdown(type);
            foreach (var (source, perMinute) in flows)
                rows.Add(new(Text.FlowName(source), Text.T("PER_MINUTE", Text.Signed(perMinute))));
            rows.Add(flows.Count == 0
                ? new(Text.T("RESOURCE_NO_FLOW"), Color: ThemeFactory.Muted)
                : new(Text.T("RESOURCE_BALANCE", Text.Signed(economy.Flows.PerMinute(type))), Color: ThemeFactory.Ink));
        }
        else
        {
            rows.Add(new(Text.T("POPULATION_HINT", state.Colonists.Count, state.Beds), Heading: true));
            foreach (var role in Enum.GetValues<Role>())
                rows.Add(new(Text.T("ROLE_" + role), state.Colonists.Count(c => c.Role == role).ToString()));
            if (state.ArrivalIn >= 0) rows.Add(new(Text.T("ARRIVAL_IN", Text.Whole(state.ArrivalIn)), Color: ThemeFactory.Accent));
            else if (state.ArrivalCooldown > 0) rows.Add(new(Text.T("ARRIVAL_COOLDOWN", Text.Whole(state.ArrivalCooldown)), Color: ThemeFactory.Muted));
            rows.Add(new(Text.T("STABILITY"), $"{Text.T("STABILITY_" + StabilitySystem.LevelOf(state))} · {Text.Whole(state.Stability)}", ColonyPanel.StabilityColor(StabilitySystem.LevelOf(state)), state.Stability / 100));
            rows.Add(new(Text.T(state.OxygenCoverage > 0 ? "OXYGEN_COVERAGE" : "OXYGEN_NONE", Text.Whole(state.OxygenCoverage * 100)), Color: state.OxygenCoverage >= 0.99 ? ThemeFactory.Accent : ThemeFactory.Warm));
        }
        _detailRows.Show(rows);
        _details.ResetSize();
        _details.Position = new Vector2(Math.Min(anchor.GlobalPosition.X, Size.X - _details.Size.X - 8), Size.Y + 6);
    }

    private static (Control Box, Label Amount, Label Note) Entry(Container parent, string icon, Color color, float width)
    {
        var box = new HBoxContainer { CustomMinimumSize = new Vector2(width, 0), MouseFilter = MouseFilterEnum.Stop }.Into(parent);
        Make.Image(icon, 22, color).Into(box);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(box);
        texts.AddThemeConstantOverride("separation", -3);
        var amount = Make.Label(size: 14).Into(texts);
        var note = Make.Label(size: 12, color: ThemeFactory.Muted).Into(texts);
        return (box, amount, note);
    }
}
