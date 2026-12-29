using System.Globalization;
using Godot;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Game.Ui;

/// <summary>Title, save slots and basic preferences.</summary>
public sealed partial class MainMenu : CanvasLayer
{
    private Main _main = null!;
    private HBoxContainer _slots = null!;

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
        Make.Label(Text.T("GAME_SUBTITLE"), 18, ThemeFactory.Accent).Into(box).HorizontalAlignment = HorizontalAlignment.Center;
        if (message is not null) Make.Label(message, 15, ThemeFactory.Danger).Into(box).HorizontalAlignment = HorizontalAlignment.Center;

        _slots = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }.Into(box);
        _slots.AddThemeConstantOverride("separation", 14);
        ShowSlots();

        var options = Make.Panel(400).Into(box);
        options.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        new VolumeControls(main.Settings).Into(options);
        var quit = Make.Button(Text.T("MENU_QUIT"), main.Quit).Into(box);
        quit.SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter;
        var version = Make.Label(Text.T("MENU_VERSION", ProjectSettings.GetSetting("application/config/version")), 13, ThemeFactory.Muted).Into(box);
        version.HorizontalAlignment = HorizontalAlignment.Center;
    }

    private void ShowSlots()
    {
        foreach (var child in _slots.GetChildren()) child.QueueFree();
        for (var slot = 1; slot <= SaveStore.SlotCount; slot++) AddSlot(_main.Store.Inspect(slot));
    }

    private void AddSlot(SlotInfo info)
    {
        var box = new VBoxContainer().Into(Make.Panel(280).Into(_slots));
        Make.Label(Text.T("MENU_SLOT", info.Slot), 18).Into(box);
        var description = Make.Label(info switch
        {
            { Status: SlotStatus.Damaged } => Text.T("MENU_SLOT_DAMAGED"),
            { Data: { } data } => Text.T("MENU_SLOT_INFO", Text.Number(Percent(data)), data.Colonists.Count,
                Text.Clock((double)data.Tick / _main.Config.Balance.TicksPerSecond),
                data.SavedAtUtc.ToLocalTime().ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture)),
            _ => Text.T("MENU_SLOT_EMPTY"),
        }, 14, ThemeFactory.Muted, wrap: true).Into(box);
        description.CustomMinimumSize = new Vector2(0, 66);

        if (info.Status == SlotStatus.Empty)
        {
            Make.Button(Text.T("MENU_NEW"), () => _main.NewGame(info.Slot), "leaf").Into(box);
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

    /// <summary>Bit 2 of each cell says whether it is reclaimed.</summary>
    private static double Percent(SaveData data) => 100.0 * data.Flags.Count(f => (f & 2) != 0) / data.Flags.Length;
}
