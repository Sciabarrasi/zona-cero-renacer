using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Automation;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Game;

/// <summary>
/// Checks run from the command line, after "--". They never touch the player's games:
/// --smoke            plays for a while, saves, loads and exits. Prints SMOKE_OK if all went well.
/// --shots=&lt;folder&gt;    saves pictures of several moments of a game.
/// --stress           measures frames per second with 150 colonists and 200 buildings.
/// --save-folder=&lt;folder&gt;  uses another folder for the saved games.
/// </summary>
public sealed partial class DevTools : Node
{
    private readonly Main _main;

    public DevTools(Main main) => _main = main;

    private DevTools() => _main = null!;

    private static string? Argument(string name)
    {
        foreach (var argument in OS.GetCmdlineUserArgs())
            if (argument == name || argument.StartsWith(name + "=")) return argument[name.Length..].TrimStart('=');
        return null;
    }

    public static bool Requested => Argument("--smoke") is not null || Argument("--shots") is not null || Argument("--stress") is not null;

    public static string? SaveFolder => Argument("--save-folder")
        ?? (Requested ? System.IO.Path.Combine(System.IO.Path.GetTempPath(), "zona-cero-dev-" + System.Environment.ProcessId) : null);

    public override async void _Ready()
    {
        try
        {
            if (Argument("--smoke") is not null) await Smoke();
            else if (Argument("--shots") is { } folder) await Shots(folder);
            else await Stress();
        }
        catch (Exception e)
        {
            GD.PrintErr("ERROR: DEV_FAILED " + e);
        }
        if (Argument("--save-folder") is null && System.IO.Directory.Exists(SaveFolder)) System.IO.Directory.Delete(SaveFolder!, true);
        _main.Quit();
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Advance(Simulation sim, double seconds)
    {
        var pilot = new Autopilot(sim);
        for (var s = 0; s < seconds; s++)
        {
            pilot.Act();
            for (var t = 0; t < sim.State.Config.Balance.TicksPerSecond; t++) sim.Tick();
        }
    }

    private async Task Smoke()
    {
        _main.ShowMenu();
        await Frames(5);
        _main.NewGame(1, seed: 42);
        await Frames(10);
        var session = _main.Session!;
        await PlayWithMouseAndKeyboard(session);
        Advance(session.Sim, 420);
        foreach (var tool in Enum.GetValues<Tool>())
        {
            session.Tools.Use(tool, tool == Tool.Build ? _main.Config.Building("well") : null);
            await Frames(2);
        }
        session.ToggleHeatMap();
        session.Hud.ToggleColony();
        session.Hud.ToggleBuildMenu();
        session.Select(new(SelectionKind.Building, 0));
        await Frames(15);
        session.Select(new(SelectionKind.Colonist, session.Sim.State.Colonists[0].Id));
        await Frames(15);
        session.Select(new(SelectionKind.Cell, 100));
        await Frames(15);

        session.SetSpeed(0);
        await Frames(2);
        var before = SaveSerializer.Serialize(SaveData.Capture(session.Sim.State, DateTime.UnixEpoch));
        session.Exit();
        await Frames(5);
        _main.LoadGame(1);
        await Frames(1);
        _main.Session!.SetSpeed(0);
        var loaded = _main.Session.Sim.State;
        var expected = SaveSerializer.Deserialize(before);
        if (loaded.Colonists.Count != expected.Colonists.Count || loaded.Buildings.Count != expected.Buildings.Count || Math.Abs(loaded.Tick - expected.Tick) > 12)
            throw new InvalidOperationException("The loaded game is not the saved one.");
        await Frames(10);
        _main.Store.Delete(1);
        _main.PropagateNotification((int)NotificationWMCloseRequest);
        Check(_main.Store.Inspect(1).Status == SlotStatus.Ok, "save when the window is closed");
        GD.Print($"SMOKE_OK colonists={loaded.Colonists.Count} buildings={loaded.Buildings.Count} reclaimed={loaded.Grid.ReclaimedPercent:0.0} time={loaded.Seconds:0}");
    }

    /// <summary>The same events a mouse and a keyboard would send, through the real interface.</summary>
    private async Task PlayWithMouseAndKeyboard(GameSession session)
    {
        var state = session.Sim.State;
        var (x, y) = (state.Sector.StartX, state.Sector.StartY);

        await Key(Godot.Key.G);
        await Click(Screen(x + 8, y));
        Check(state.Grid.Measured[state.Grid.Index(x + 11, y)], "measure");

        await Key(Godot.Key.L);
        var dirty = Enumerable.Range(0, state.Grid.Count)
            .Where(c => state.Grid.Ground[c] is > 1 and < 9 && state.Grid.Measured[c]).MinBy(c => state.Grid.Distance(c, state.Grid.Index(x, y)));
        var before = state.Grid.Ground[dirty];
        await Move(Screen(state.Grid.X(dirty), state.Grid.Y(dirty)));
        Button(true, MouseButton.Left);
        await Seconds(1.2);
        Button(false, MouseButton.Left);
        await Frames(2);
        Check(state.Grid.Ground[dirty] < before * 0.5, "clean by holding the button");

        await Click(Center("TOOL_BUILD"));
        await Frames(15);
        var card = FindButtons(session.Hud).First(b => b.IsVisibleInTree() && b.TooltipText.StartsWith(Text.BuildingDescription("well")));
        await Click(card.GetGlobalRect().GetCenter());
        Check(session.Tools.Blueprint?.Id == "well", "choose a building");
        await Click(Screen(x + 2, y + 2));
        Check(state.CountOf("well") == 1, "place a building");
        await Click(Center("TOOL_BUILD"));

        await Key(Godot.Key.M);
        await Move(Screen(x - 5, y - 2));
        Button(true, MouseButton.Left);
        await Move(Screen(x - 3, y + 1));
        Button(false, MouseButton.Left);
        await Frames(2);
        Check(state.Grid.Marked.Any(m => m), "mark an area by dragging");

        await Key(Godot.Key.Escape);
        Check(session.Tools.Current == Tool.Select, "drop the tool");
        await Click(Screen(x, y));
        Check(session.Selection.Kind != SelectionKind.None, "select");
        await Key(Godot.Key.H);
        Check(session.Terrain.HeatMap, "heat map");
        await Key(Godot.Key.H);
        await Key(Godot.Key.Space);
        Check(session.Paused, "pause");
        await Key(Godot.Key.Key3);
        Check(session.Speed == 4, "speed");
        await Key(Godot.Key.Escape);
        await Key(Godot.Key.Escape);
        Check(session.Interrupted, "open the menu");
        await Key(Godot.Key.Escape);
        Check(!session.Interrupted, "close the menu");
        GD.Print("INPUT_OK");

        Vector2 Screen(int cx, int cy) => session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(cx, cy));
        Vector2 Center(string key) => FindButtons(session.Hud).First(b => b.Text == Text.T(key)).GetGlobalRect().GetCenter();
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new InvalidOperationException("Did not work: " + what);
    }

    private static IEnumerable<Button> FindButtons(Node root) =>
        root.FindChildren("*", "Button", true, false).OfType<Button>();

    private Vector2 _mouse;

    private async Task Move(Vector2 to)
    {
        to = GetTree().Root.GetFinalTransform() * to; // From the interface to pixels of the window.
        Input.ParseInputEvent(new InputEventMouseMotion { Position = to, GlobalPosition = to, Relative = to - _mouse });
        _mouse = to;
        await Frames(3);
    }

    private void Button(bool pressed, MouseButton button) => Input.ParseInputEvent(new InputEventMouseButton
    {
        Position = _mouse, GlobalPosition = _mouse, ButtonIndex = button, Pressed = pressed,
        ButtonMask = pressed ? MouseButtonMask.Left : 0,
    });

    private async Task Click(Vector2 at)
    {
        await Move(at);
        Button(true, MouseButton.Left);
        await Frames(2);
        Button(false, MouseButton.Left);
        await Frames(2);
    }

    private async Task Key(Key key)
    {
        foreach (var pressed in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed });
            await Frames(2);
        }
    }

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private async Task Shots(string folder)
    {
        System.IO.Directory.CreateDirectory(folder);
        // The size of a Steam Deck, the smallest supported.
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1280, 800));
        _main.ShowMenu();
        await Shot("0-menu", 20);
        _main.NewGame(1, seed: 42);
        var session = _main.Session!;
        session.SetSpeed(1);
        await Shot("1-inicio", 60);

        var (x, y) = (session.Sim.State.Sector.StartX, session.Sim.State.Sector.StartY);
        Advance(session.Sim, 75);
        session.Hud.ToggleBuildMenu();
        session.Tools.Use(Tool.Build, _main.Config.Building("well"));
        await Shot("2-construir", 60);
        session.Hud.ToggleBuildMenu();
        session.Tools.Use(Tool.Select);

        session.ToggleHeatMap();
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 62, 0.5f);
        session.Select(new(SelectionKind.Cell, session.Sim.State.Grid.Index(x + 5, y - 4)));
        await Shot("3-calor", 60);
        session.ToggleHeatMap();
        session.Select(Selection.None);

        Advance(session.Sim, 800);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 40, 0.5f);
        await Shot("4-colonia", 90);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x + 2, y + 2), 17, 0.9f);
        session.Select(new(SelectionKind.Building, session.Sim.State.Buildings.First(b => b.Def.Id == "well").Id));
        await Shot("5-cerca", 60);
        session.Hud.ToggleColony();
        await Shot("6-colonos", 20);
        session.Hud.ToggleColony();
        Advance(session.Sim, 2400);
        session.Select(Selection.None);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 80, 0.5f);
        await Shot("7-avanzado", 90);
        session.Hud.OpenPauseMenu();
        await Shot("8-pausa", 20);
        GD.Print("SHOTS_OK");

        async Task Shot(string name, int frames)
        {
            await Frames(frames);
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(folder, name + ".png"));
        }
    }

    private async Task Stress()
    {
        _main.NewGame(1, seed: 42);
        var session = _main.Session!;
        var state = session.Sim.State;
        Array.Clear(state.Grid.Ground);
        Array.Clear(state.Grid.Debris);
        Array.Fill(state.Grid.Measured, true);
        Array.Fill(state.Grid.Vegetation, 1);
        state.Grid.Hotspots.Clear();
        Advance(session.Sim, 1);
        foreach (var type in Enum.GetValues<ResourceType>())
            if (type != ResourceType.Waste) state.Economy.SetStock(type, 1e9);
        string[] ids = ["housing", "well", "workshop", "depot", "scrapyard", "solar_panel"];
        for (var i = 0; state.Buildings.Count < 200 && i < state.Grid.Count; i++)
            if (state.Grid.X(i) % 3 == 0 && state.Grid.Y(i) % 3 == 0)
            {
                var def = _main.Config.Building(ids[i % ids.Length]);
                state.Economy.SetStock(ResourceType.Scrap, 1e9);
                state.Economy.SetStock(ResourceType.Materials, 1e9);
                if (session.Sim.Place(def, state.Grid.X(i), state.Grid.Y(i)).Ok) state.Buildings[^1].BuiltSeconds = def.BuildSeconds;
            }
        state.OnBuildingsChanged();
        while (state.Colonists.Count < 150) Sim.Colony.ArrivalSystem.AddColonist(state, 5 + state.Colonists.Count % 35, 10 + state.Colonists.Count % 30);
        session.SetSpeed(4);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(24, 24), 85, 0.5f);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        await Frames(120);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var worst = 0.0;
        const int frames = 600;
        for (var i = 0; i < frames; i++)
        {
            var before = clock.Elapsed.TotalMilliseconds;
            await Frames(1);
            worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds - before);
        }
        var average = clock.Elapsed.TotalMilliseconds / frames;
        clock.Restart();
        for (var i = 0; i < 300; i++) session.Sim.Tick();
        GD.Print($"STRESS buildings={state.Buildings.Count} colonists={state.Colonists.Count} window={DisplayServer.WindowGetSize()} "
            + $"frame={average:0.00}ms fps={1000 / average:0} worst={worst:0.0}ms tick={clock.Elapsed.TotalMilliseconds / 300:0.000}ms");
    }
}
