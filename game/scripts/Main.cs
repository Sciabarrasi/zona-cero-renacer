using Godot;
using ZonaCero.Game.Platform;
using ZonaCero.Game.Ui;
using ZonaCero.Sim;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Game;

/// <summary>Entry point: loads the data and goes from the menu to the game and back.</summary>
public sealed partial class Main : Node
{
    private IPlatformService _platform = null!;
    private MainMenu? _menu;

    public GameConfig Config { get; private set; } = null!;
    public SaveStore Store { get; private set; } = null!;
    public Settings Settings { get; private set; } = null!;
    public GameSession? Session { get; private set; }

    public override void _Ready()
    {
        GetTree().AutoAcceptQuit = false;
        InputActions.Register();
        // Data files live inside the exported package: only Godot can open them.
        Config = GameConfigLoader.Load(name =>
        {
            using var file = FileAccess.Open("res://data/" + name, FileAccess.ModeFlags.Read)
                ?? throw new InvalidOperationException($"Cannot open {name}: {FileAccess.GetOpenError()}");
            return file.GetAsText();
        });
        Settings = Settings.Load();
        _platform = new NullPlatformService();
        Store = new SaveStore(DevTools.SaveFolder ?? ProjectSettings.GlobalizePath("user://partidas"));
        GetTree().Root.Theme = ThemeFactory.Create();
        GetTree().Root.MinSize = new Vector2I(960, 600);

        if (DevTools.Requested) AddChild(new DevTools(this));
        else ShowMenu();
        GD.Print("MAIN_READY");
    }

    public override void _Process(double delta) => _platform.Update();

    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest) return;
        Session?.SaveAndWait();
        Quit();
    }

    public override void _Input(InputEvent @event)
    {
        if (@event.IsActionPressed(InputActions.Fullscreen)) Settings.ToggleFullscreen();
    }

    public async void Quit()
    {
        Settings.Save();
        Session?.QueueFree();
        Session = null;
        _platform.Dispose();
        // The audio thread needs a moment to let go of the background sound.
        await ToSignal(GetTree().CreateTimer(0.15), SceneTreeTimer.SignalName.Timeout);
        GetTree().Quit();
    }

    public void ShowMenu(string? message = null)
    {
        Session?.QueueFree();
        Session = null;
        _menu?.QueueFree();
        _menu = new MainMenu();
        AddChild(_menu);
        _menu.Setup(this, message);
    }

    public void NewGame(int slot, Difficulty difficulty, bool tutorial = false, ulong? seed = null)
    {
        Start(Simulation.NewGame(Config, seed ?? (ulong)Time.GetTicksUsec() ^ (ulong)DateTime.UtcNow.Ticks, difficulty, tutorial), slot);
        Session!.Save(manual: false);
    }

    public void LoadGame(int slot)
    {
        try
        {
            if (Store.Read(slot, out var fromBackup) is not { } data) return;
            Start(data.Restore(Config), slot);
            if (fromBackup) Session!.Hud.Toast(Text.T("LOADED_BACKUP"), "alert");
        }
        catch (Exception e) when (e is SaveException or System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("Could not load the game: " + e.Message);
            ShowMenu(Text.T(e is OutdatedSaveException ? "MENU_SLOT_OUTDATED" : "MENU_SLOT_DAMAGED"));
        }
    }

    private void Start(Simulation simulation, int slot)
    {
        _menu?.QueueFree();
        _menu = null;
        Session?.QueueFree();
        Session = new GameSession();
        AddChild(Session);
        Session.Setup(simulation, slot, Store, _platform, Settings);
        Session.ExitRequested += () => ShowMenu();
    }
}
