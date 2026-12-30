using System.Globalization;
using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Game.Ui;

/// <summary>Title, save slots and basic preferences.</summary>
public sealed partial class MainMenu : CanvasLayer
{
    private Main _main = null!;
    private HBoxContainer _slots = null!;
    private Button _back = null!;
    private VBoxContainer _guide = null!;
    private Label _guideText = null!;
    private Button _withTutorial = null!, _withoutTutorial = null!;
    private bool _tutorial = true;
    /// <summary>What makes room for the difficulties, which are taller than the slots.</summary>
    private readonly List<Control> _around = [];

    public void Setup(Main main, string? message)
    {
        _main = main;
        var background = new TextureRect
        {
            Texture = new GradientTexture2D
            {
                Gradient = new Gradient { Colors = [new Color("59605e"), new Color("2a322f"), new Color("35502a")], Offsets = [0, 0.62f, 1] },
                FillFrom = Vector2.Zero, FillTo = Vector2.Down,
            },
            StretchMode = TextureRect.StretchModeEnum.Scale, Theme = GetTree().Root.Theme,
        }.Into(this);
        background.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var center = new CenterContainer().Into(background);
        center.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var box = new VBoxContainer().Into(center);
        box.AddThemeConstantOverride("separation", 14);

        var logo = new TextureRect
        {
            Texture = GD.Load<Texture2D>("res://icon.svg"), CustomMinimumSize = new Vector2(112, 112),
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
        };
        logo.Into(box);
        Make.Label(Text.T("GAME_TITLE"), 46).Into(box).HorizontalAlignment = HorizontalAlignment.Center;
        var subtitle = Make.Label(Text.T("GAME_SUBTITLE"), 18, ThemeFactory.Accent).Into(box);
        subtitle.HorizontalAlignment = HorizontalAlignment.Center;
        if (message is not null) Make.Label(message, 15, ThemeFactory.Danger).Into(box).HorizontalAlignment = HorizontalAlignment.Center;

        _slots = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }.Into(box);
        _slots.AddThemeConstantOverride("separation", 14);
        AddGuideChoice(box);
        _back = Make.Button(Text.T("MENU_BACK"), ShowSlots).Into(box);
        _back.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        ShowSlots();

        var options = Make.Panel(400).Into(box);
        options.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        new VolumeControls(main.Settings).Into(options);
        var quit = Make.Button(Text.T("MENU_QUIT"), main.Quit).Into(box);
        quit.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var version = Make.Label(Text.T("MENU_VERSION", ProjectSettings.GetSetting("application/config/version")), 13, ThemeFactory.Muted).Into(box);
        version.HorizontalAlignment = HorizontalAlignment.Center;
        _around.AddRange([logo, subtitle, options, quit, version]);
    }

    private void ShowSlots()
    {
        Clear();
        foreach (var control in _around) control.Visible = true;
        for (var slot = 1; slot <= SaveStore.SlotCount; slot++) AddSlot(_main.Store.Inspect(slot));
    }

    private void Clear()
    {
        foreach (var child in _slots.GetChildren()) child.QueueFree();
        _back.Visible = _guide.Visible = false;
    }

    /// <summary>Under the difficulties, whether to learn while playing.</summary>
    private void AddGuideChoice(Container box)
    {
        _guide = new VBoxContainer().Into(box);
        var line = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }.Into(_guide);
        _withTutorial = Option("MENU_TUTORIAL_YES", true, "info");
        _withoutTutorial = Option("MENU_TUTORIAL_NO", false, "fast");
        _guideText = Make.Label(size: 14, color: ThemeFactory.Muted).Into(_guide);
        _guideText.HorizontalAlignment = HorizontalAlignment.Center;
        ChooseGuide(true);

        Button Option(string key, bool tutorial, string icon)
        {
            var button = Make.Button(Text.T(key), () => ChooseGuide(tutorial), icon).Into(line);
            button.ToggleMode = true;
            button.CustomMinimumSize = new Vector2(210, 0);
            return button;
        }
    }

    private void ChooseGuide(bool tutorial)
    {
        _tutorial = tutorial;
        _withTutorial.SetPressedNoSignal(tutorial);
        _withoutTutorial.SetPressedNoSignal(!tutorial);
        _guideText.Text = Text.T(tutorial ? "MENU_TUTORIAL_YES_DESC" : "MENU_TUTORIAL_NO_DESC");
    }

    /// <summary>In place of the slots: who goes on the expedition in each difficulty.</summary>
    private void ShowDifficulties(int slot)
    {
        Clear();
        _back.Visible = _guide.Visible = true;
        foreach (var control in _around) control.Visible = false;
        foreach (var difficulty in Enum.GetValues<Difficulty>())
        {
            var people = _main.Config.Balance.Start.Colonists[difficulty];
            var box = new VBoxContainer().Into(Make.Panel(280).Into(_slots));
            Make.Label(Text.T("DIFFICULTY_" + difficulty), 20).Into(box);
            Make.Label(Text.T("DIFFICULTY_PEOPLE", people.Values.Sum()), 15, ThemeFactory.Accent).Into(box);
            foreach (var role in Enum.GetValues<Role>())
            {
                if (people.GetValueOrDefault(role) is not (> 0 and var count)) continue;
                var line = new HBoxContainer().Into(box);
                Make.Image(Roles.Icon(role), 18, Roles.Suit(role)).Into(line);
                Make.Label(Text.T("ROLE_" + role), 14).Into(line).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
                Make.Label(count.ToString(), 14).Into(line);
            }
            var description = Make.Label(Text.T("DIFFICULTY_" + difficulty + "_DESC"), 13, ThemeFactory.Muted, wrap: true).Into(box);
            description.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
            description.CustomMinimumSize = new Vector2(0, 62);
            Make.Button(Text.T("MENU_START"), () => _main.NewGame(slot, difficulty, _tutorial), "helicopter").Into(box);
        }
    }

    private void AddSlot(SlotInfo info)
    {
        var box = new VBoxContainer().Into(Make.Panel(280).Into(_slots));
        Make.Label(Text.T("MENU_SLOT", info.Slot), 18).Into(box);
        var description = Make.Label(info switch
        {
            { Status: SlotStatus.Outdated } => Text.T("MENU_SLOT_OUTDATED"),
            { Status: SlotStatus.Damaged } => Text.T("MENU_SLOT_DAMAGED"),
            { Data: { } data } => Text.T("MENU_SLOT_INFO", Text.Number(Percent(data)), data.Colonists.Count,
                Text.Clock((double)data.Tick / _main.Config.Balance.TicksPerSecond),
                data.SavedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture), Text.T("DIFFICULTY_" + data.Difficulty)),
            _ => Text.T("MENU_SLOT_EMPTY"),
        }, 14, ThemeFactory.Muted, wrap: true).Into(box);
        description.CustomMinimumSize = new Vector2(0, 86);

        if (info.Status == SlotStatus.Empty)
        {
            Make.Button(Text.T("MENU_NEW"), () => ShowDifficulties(info.Slot), "leaf").Into(box);
            return;
        }
        if (info.Status == SlotStatus.Ok) Make.Button(Text.T("MENU_CONTINUE"), () => _main.LoadGame(info.Slot), "play").Into(box);
        Button delete = null!;
        delete = Make.Button(Text.T("MENU_DELETE"), () =>
        {
            delete.Visible = false;
            Make.Label(Text.T("MENU_DELETE_CONFIRM"), 13, ThemeFactory.Warm, wrap: true).Into(box);
            var line = new HBoxContainer().Into(box);
            Make.Button(Text.T("YES"), () => { _main.Store.Delete(info.Slot); ShowSlots(); }).Into(line).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
            Make.Button(Text.T("NO"), ShowSlots).Into(line).SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        }).Into(box);
    }

    /// <summary>Bit 2 of each cell says whether it is reclaimed, and bit 64 whether it is mountain.</summary>
    private static double Percent(SaveData data) =>
        100.0 * data.Flags.Count(f => (f & 66) == 2) / Math.Max(1, data.Flags.Count(f => (f & 64) == 0));
}
