using Godot;

namespace ZonaCero.Game;

/// <summary>Preferences of the player, apart from the saved games.</summary>
public sealed class Settings
{
    public const string AmbientBus = "Ambient";
    private const string FilePath = "user://ajustes.cfg";

    public double MasterVolume { get; private set; } = 0.8;
    public double AmbientVolume { get; private set; } = 0.5;
    public bool Fullscreen { get; private set; }

    public static Settings Load()
    {
        var settings = new Settings();
        var file = new ConfigFile();
        if (file.Load(FilePath) == Error.Ok)
        {
            settings.MasterVolume = Math.Clamp(file.GetValue("audio", "master", settings.MasterVolume).AsDouble(), 0, 1);
            settings.AmbientVolume = Math.Clamp(file.GetValue("audio", "ambient", settings.AmbientVolume).AsDouble(), 0, 1);
            settings.Fullscreen = file.GetValue("video", "fullscreen", false).AsBool();
        }
        if (AudioServer.GetBusIndex(AmbientBus) < 0)
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, AmbientBus);
        }
        settings.ApplyAudio();
        if (settings.Fullscreen) settings.ApplyWindow();
        return settings;
    }

    public void SetMasterVolume(double value) { MasterVolume = value; ApplyAudio(); }
    public void SetAmbientVolume(double value) { AmbientVolume = value; ApplyAudio(); }
    public void ToggleFullscreen() { Fullscreen = !Fullscreen; ApplyWindow(); Save(); }

    public void Save()
    {
        var file = new ConfigFile();
        file.SetValue("audio", "master", MasterVolume);
        file.SetValue("audio", "ambient", AmbientVolume);
        file.SetValue("video", "fullscreen", Fullscreen);
        if (file.Save(FilePath) != Error.Ok) GD.PushWarning("The settings could not be saved.");
    }

    private void ApplyAudio()
    {
        Apply(0, MasterVolume);
        Apply(AudioServer.GetBusIndex(AmbientBus), AmbientVolume);

        static void Apply(int bus, double volume)
        {
            AudioServer.SetBusVolumeDb(bus, (float)Mathf.LinearToDb(Math.Max(volume, 0.0001)));
            AudioServer.SetBusMute(bus, volume <= 0.001);
        }
    }

    private void ApplyWindow() => DisplayServer.WindowSetMode(
        Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Maximized);
}
