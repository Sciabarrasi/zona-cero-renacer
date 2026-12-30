using Godot;

namespace ZonaCero.Game.Ui;

/// <summary>Sound and screen preferences, shared by the main menu and the pause menu.</summary>
public sealed partial class VolumeControls : VBoxContainer
{
    public VolumeControls(Settings settings)
    {
        Slider("MENU_MASTER_VOLUME", settings.MasterVolume, settings.SetMasterVolume);
        Slider("MENU_AMBIENT_VOLUME", settings.AmbientVolume, settings.SetAmbientVolume);
        Make.Button(Text.T("MENU_FULLSCREEN"), settings.ToggleFullscreen).Into(this);

        void Slider(string key, double value, Action<double> changed)
        {
            var line = new HBoxContainer().Into(this);
            var label = Make.Label(Text.T(key), 14).Into(line);
            label.CustomMinimumSize = new Vector2(150, 0);
            var slider = new HSlider
            {
                MaxValue = 1, Step = 0.01, Value = value, SizeFlagsHorizontal = SizeFlags.ExpandFill,
                SizeFlagsVertical = SizeFlags.ShrinkCenter, CustomMinimumSize = new Vector2(150, 0), FocusMode = FocusModeEnum.None,
            }.Into(line);
            slider.ValueChanged += v => changed(v);
            slider.DragEnded += _ => settings.Save();
        }
    }

    private VolumeControls() : this(new Settings()) { }
}
