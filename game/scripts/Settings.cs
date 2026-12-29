using Godot;

namespace ZonaCero.Game;

/// <summary>Preferences of the player, apart from the saved games.</summary>
public sealed class Settings
{
    public const string GeigerBus = "Geiger";
    private const string FilePath = "user://ajustes.cfg";

    public double MasterVolume { get; private set; } = 0.8;
    public double GeigerVolume { get; private set; } = 0.5;
    public bool Fullscreen { get; private set; }

    public static Settings Load()
    {
        var settings = new Settings();
        var file = new ConfigFile();
        if (file.Load(FilePath) == Error.Ok)
        {
            settings.MasterVolume = Math.Clamp(file.GetValue("audio", "master", settings.MasterVolume).AsDouble(), 0, 1);
            settings.GeigerVolume = Math.Clamp(file.GetValue("audio", "geiger", settings.GeigerVolume).AsDouble(), 0, 1);
            settings.Fullscreen = file.GetValue("video", "fullscreen", false).AsBool();
        }
        if (AudioServer.GetBusIndex(GeigerBus) < 0)
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, GeigerBus);
        }
        settings.ApplyAudio();
        if (settings.Fullscreen) settings.ApplyWindow();
        return settings;
    }

    public void SetMasterVolume(double value) { MasterVolume = value; ApplyAudio(); }
    public void SetGeigerVolume(double value) { GeigerVolume = value; ApplyAudio(); }
    public void ToggleFullscreen() { Fullscreen = !Fullscreen; ApplyWindow(); Save(); }

    public void Save()
    {
        var file = new ConfigFile();
        file.SetValue("audio", "master", MasterVolume);
        file.SetValue("audio", "geiger", GeigerVolume);
        file.SetValue("video", "fullscreen", Fullscreen);
        if (file.Save(FilePath) != Error.Ok) GD.PushWarning("The settings could not be saved.");
    }

    private void ApplyAudio()
    {
        Apply(0, MasterVolume);
        Apply(AudioServer.GetBusIndex(GeigerBus), GeigerVolume);

        static void Apply(int bus, double volume)
        {
            AudioServer.SetBusVolumeDb(bus, (float)Mathf.LinearToDb(Math.Max(volume, 0.0001)));
            AudioServer.SetBusMute(bus, volume <= 0.001);
        }
    }

    private void ApplyWindow() => DisplayServer.WindowSetMode(
        Fullscreen ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Maximized);
}
