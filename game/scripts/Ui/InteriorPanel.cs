using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>While a building is being furnished: what can be placed in it and what can be done with the selected piece.</summary>
public sealed partial class InteriorPanel : PanelContainer
{
    private static readonly Dictionary<string, string> Icons = new()
    {
        ["bunk"] = "bed", ["single_bed"] = "bed", ["table_2"] = "table", ["table_4"] = "table", ["ration_maker"] = "food", ["water_fountain"] = "water",
        ["television"] = "tv", ["radish"] = "leaf", ["chard"] = "leaf", ["potato"] = "leaf", ["tomato"] = "leaf", ["medicinal_herbs"] = "herbs",
        ["smelter"] = "zirconium", ["bio_vat"] = "mycelium", ["spares_machine"] = "spares", ["weapons_machine"] = "weapons", ["stretcher"] = "infirmary",
        ["medicine_cabinet"] = "medicine", ["meat_vat"] = "meat", ["medicine_bench"] = "medicine", ["camera_terminal"] = "shield", ["radio_terminal"] = "radio",
        ["container_press"] = "container", ["distiller"] = "purifier",
    };

    private readonly List<(FurnitureDef Def, Button Button, List<(ResourceType Type, Label Amount)> Costs)> _cards = [];
    private GameSession _session = null!;
    private Label _title = null!, _help = null!, _picked = null!;
    private HBoxContainer _actions = null!;
    private Button _move = null!, _turn = null!, _toggle = null!, _remove = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        AddThemeStyleboxOverride("panel", ThemeFactory.Box(ThemeFactory.Panel, 10, ThemeFactory.Accent, 1, 10, 8));
        var box = new VBoxContainer().Into(this);
        var head = new HBoxContainer().Into(box);
        head.AddThemeConstantOverride("separation", 12);
        Make.Image("furnish", 20, ThemeFactory.Accent).Into(head);
        _title = Make.Label(size: 14).Into(head);
        _help = Make.Label(size: 12, color: ThemeFactory.Muted).Into(head);
        _help.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        Make.Button(Text.T("FURNISH_DONE"), () => session.Tools.Use(Tool.Select), "check", Text.T("FURNISH_DONE_HINT")).Into(head);

        var grid = new GridContainer { Columns = 4 }.Into(box);
        grid.AddThemeConstantOverride("h_separation", 5);
        grid.AddThemeConstantOverride("v_separation", 5);
        foreach (var def in session.Sim.State.Config.Furniture) AddCard(grid, def);

        _actions = new HBoxContainer().Into(box);
        _picked = Make.Label(size: 12, wrap: true).Into(_actions);
        _picked.SizeFlagsHorizontal = SizeFlags.ExpandFill;
        _picked.CustomMinimumSize = new Vector2(330, 0);
        _move = Make.Button(Text.T("PIECE_MOVE"), session.Tools.MovePicked, "move").Into(_actions);
        _turn = Make.Button(Text.T("PIECE_TURN"), session.Tools.Turn, "turn").Into(_actions);
        _toggle = Make.Button("", TogglePiece).Into(_actions);
        _remove = Make.Button(Text.T("PIECE_REMOVE"), session.Tools.RemovePicked, "demolish", Text.T("PIECE_REMOVE_HINT")).Into(_actions);
        foreach (var button in new[] { _move, _turn, _toggle, _remove })
        {
            button.AddThemeFontSizeOverride("font_size", 12);
            button.AddThemeConstantOverride("icon_max_width", 17);
        }
    }

    public void Refresh()
    {
        var room = _session.Tools.Room;
        Visible = room is not null;
        if (room is null) return;
        var state = _session.Sim.State;
        _title.Text = Text.T("FURNISH_TITLE", Text.BuildingName(room.Def.Id), room.Width, room.Height);
        _help.Text = Text.T(_session.Tools.Piece is null ? "FURNISH_HELP" : "FURNISH_HELP_PIECE");
        foreach (var (def, button, costs) in _cards)
        {
            button.Visible = def.Rooms.Contains(room.Def.Id);
            button.SetPressedNoSignal(_session.Tools.Piece == def && !_session.Tools.Moving);
            foreach (var (type, amount) in costs) amount.Tint(state.Economy.Stock(type) >= def.Cost[type] ? ThemeFactory.Ink : ThemeFactory.Danger);
        }

        _actions.Visible = _session.Tools.Picked is not null;
        if (_session.Tools.Picked is not { } piece) { ResetSize(); return; }
        var station = room.Stations.FirstOrDefault(s => s.Item == piece);
        var doing = station is null ? "" : piece.Def.CycleSeconds > 0
            ? $" · {Text.T("CROP_GROWTH", Text.Whole(piece.Growth * 100))} · {Text.T("STATUS_" + station.Status)}" : $" · {Text.T("STATUS_" + station.Status)}";
        _picked.Text = Text.FurnitureName(piece.Def.Id) + doing;
        _toggle.Visible = station is not null;
        _toggle.Text = Text.T(piece.Enabled ? "BUILDING_DISABLE" : "BUILDING_ENABLE");
        _move.SetPressedNoSignal(_session.Tools.Moving);
        ResetSize();
    }

    private void TogglePiece()
    {
        if (_session.Tools.Room is { } room && _session.Tools.Picked is { } piece) _session.Sim.SetFurnitureEnabled(room.Id, piece.Id, !piece.Enabled);
        _session.FurnitureView.RefreshNow();
        Refresh();
    }

    private void AddCard(Container grid, FurnitureDef def)
    {
        var button = Make.Button("", () => _session.Tools.Hold(_session.Tools.Piece == def && !_session.Tools.Moving ? null : def)).Into(grid);
        button.ToggleMode = true;
        button.CustomMinimumSize = new Vector2(182, 46);
        button.TooltipText = Describe(def);
        var line = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(button);
        line.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect, LayoutPresetMode.Minsize, 6);
        Make.Image(Icons.GetValueOrDefault(def.Id, "furnish"), 22, ThemeFactory.Accent).Into(line);
        var texts = new VBoxContainer { MouseFilter = MouseFilterEnum.Ignore, SizeFlagsVertical = SizeFlags.ShrinkCenter }.Into(line);
        texts.AddThemeConstantOverride("separation", -1);
        Make.Label(Text.FurnitureName(def.Id), 12).Into(texts);
        var prices = new HBoxContainer { MouseFilter = MouseFilterEnum.Ignore }.Into(texts);
        prices.AddThemeConstantOverride("separation", 4);
        var costs = new List<(ResourceType, Label)>();
        foreach (var (type, amount) in def.Cost)
        {
            var (picture, color) = TopBar.Look(type);
            Make.Image(picture, 13, color).Into(prices);
            costs.Add((type, Make.Label(Text.Number(amount), 11).Into(prices)));
        }
        _cards.Add((def, button, costs));
    }

    public static string Describe(FurnitureDef def)
    {
        var lines = new List<string> { Text.T("FURNITURE_" + def.Id + "_DESC"), "", $"{Text.T("COST")}: {ToolController.CostText(def.Cost)}" };
        if (def.Produces.Count > 0) lines.Add($"{Text.T("BUILDING_PRODUCES")}: {ToolBar.Rates(def.Produces)}");
        if (def.Consumes.Count > 0) lines.Add($"{Text.T("BUILDING_CONSUMES")}: {ToolBar.Rates(def.Consumes)}");
        if (def.CycleSeconds > 0) lines.Add(Text.T("CROP_CYCLE", Text.Clock(def.CycleSeconds)));
        if (def.Care > 0) lines.Add(Text.T("CROP_CARE", Text.Whole(def.Care * 100), Text.T("ROLE_" + def.Role)));
        if (def.Workers > 0) lines.Add(Text.T("BUILDING_NEEDS_WORKERS", def.Workers, $" ({Text.T("ROLE_" + def.Role)})"));
        if (def.Beds > 0) lines.Add(Text.T("BUILDING_BEDS", def.Beds));
        if (def.Seats > 0) lines.Add(Text.T("BUILDING_SEATS", def.Seats));
        if (def.Patients > 0) lines.Add(Text.T("BUILDING_PATIENTS", def.Patients));
        if (def.Storage.Count > 0) lines.Add($"{Text.T("BUILDING_STORES")}: {ToolController.CostText(def.Storage)}");
        if (def.Comfort > 0) lines.Add(Text.T("PIECE_COMFORT", Text.Number(def.Comfort)));
        lines.Add(Text.T("PIECE_SIZE", def.Width, def.Height));
        return string.Join('\n', lines);
    }
}
