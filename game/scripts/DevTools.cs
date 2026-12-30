using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Automation;
using ZonaCero.Sim.Colony;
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

    private async Task Seconds(double seconds) => await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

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
        await ChooseDifficulty();
        _main.NewGame(1, Difficulty.Easy, seed: 42);
        await Frames(10);
        var session = _main.Session!;
        await WatchIntro(session);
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
        foreach (var building in session.Sim.State.Buildings.DistinctBy(b => b.Def.Id).ToList())
        {
            session.Select(new(SelectionKind.Building, building.Id));
            await Frames(2);
        }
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

    /// <summary>From the menu, with the mouse: new game, difficulty and start.</summary>
    private async Task ChooseDifficulty()
    {
        async Task Press(string key, int which)
        {
            await Frames(3);
            await Click(FindButtons(_main).Where(b => b.Text == Text.T(key) && b.IsVisibleInTree()).ElementAt(which).GetGlobalRect().GetCenter());
        }
        await Press("MENU_NEW", 0);
        await Press("MENU_BACK", 0);
        await Press("MENU_NEW", 0);
        await Press("MENU_START", 2);
        Check(_main.Session?.Sim.State is { Difficulty: Difficulty.Hard, Colonists.Count: 6 }, "start a game choosing the difficulty");
    }

    /// <summary>The whole cinematic in a few frames, its end, and the crate opened with its button.</summary>
    private async Task WatchIntro(GameSession session)
    {
        var state = session.Sim.State;
        Check(session.Intro is not null && session.Paused && !session.Hud.Visible, "start with the arrival of the helicopter");
        for (var t = 0f; t < session.Intro!.Length; t += 1.5f)
        {
            session.Intro.Seek(t);
            await Frames(1);
        }
        Check(state.Tick == 0, "hold the game during the cinematic");
        await Key(Godot.Key.Space);
        Check(session.Intro is null && !session.Interrupted && !state.IntroPending && session.Hud.Visible, "skip the cinematic");
        Check(!session.Paused, "not to pause with the key that skips the cinematic");
        await Frames(20);
        await Click(FindButtons(session.Hud).First(b => b.Text == Text.T("CRATE_OPEN") && b.IsVisibleInTree()).GetGlobalRect().GetCenter());
        Check(state.Buildings.Any(b => b.Opened) && state.Economy.Stock(ResourceType.Scrap) >= 150, "open the supply crate");
    }

    /// <summary>The same events a mouse and a keyboard would send, through the real interface.</summary>
    private async Task PlayWithMouseAndKeyboard(GameSession session)
    {
        var state = session.Sim.State;
        var (x, y) = (state.Sector.StartX, state.Sector.StartY);

        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 60, 0);
        await Frames(3);

        await Key(Godot.Key.G);
        await Drag(x + 15, y, x + 16, y + 1);
        Check(state.Surveys.Count > 0, "order a survey by dragging");
        await Key(Godot.Key.L);
        await Drag(x + 3, y - 6, x + 7, y - 2);
        Check(state.Grid.Marked.Any(m => m), "order a cleaning by dragging");

        await Click(Center("TOOL_BUILD"));
        await Frames(15);
        await Click(Center("CATEGORY_common"));
        await Frames(15);
        Check(Card("canteen") is not null && Card("well") is null, "change the section of the building menu");
        await Click(Center("CATEGORY_utilities"));
        await Frames(15);
        await Click(Card("well")!.GetGlobalRect().GetCenter());
        Check(session.Tools.Blueprint?.Id == "well", "choose a building");
        var spot = state.Grid.CellsWithin(state.Grid.Index(x, y), 8).OrderBy(c => state.Grid.Distance(c, state.Grid.Index(x, y)))
            .First(c => session.Sim.CanPlace(_main.Config.Building("well"), state.Grid.X(c) - 1, state.Grid.Y(c) - 1).Ok);
        await Click(Screen(state.Grid.X(spot), state.Grid.Y(spot)));
        Check(state.CountOf("well") == 1, "place a building");
        await Click(Center("TOOL_BUILD"));

        await Key(Godot.Key.Tab);
        Check(session.BuildingsView.RoofsHidden && session.ColonistsView.ShowIndoors, "hide the roofs");
        await Key(Godot.Key.Tab);
        Check(!session.BuildingsView.RoofsHidden, "show the roofs");

        await Key(Godot.Key.G);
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
        async Task Drag(int fromX, int fromY, int toX, int toY)
        {
            await Move(Screen(fromX, fromY));
            Button(true, MouseButton.Left);
            await Move(Screen(toX, toY));
            Button(false, MouseButton.Left);
            await Frames(2);
        }

        Button? Card(string id) => FindButtons(session.Hud).FirstOrDefault(b => b.IsVisibleInTree() && b.TooltipText.StartsWith(Text.BuildingDescription(id)));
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

    private async Task Shots(string folder)
    {
        System.IO.Directory.CreateDirectory(folder);
        // The size of a Steam Deck, the smallest supported.
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1280, 800));
        _main.ShowMenu();
        await Shot("0-menu", 20);
        await Click(FindButtons(_main).First(b => b.Text == Text.T("MENU_NEW")).GetGlobalRect().GetCenter());
        await Shot("0-dificultad", 20);
        _main.NewGame(1, Difficulty.Easy, seed: 42);
        var session = _main.Session!;
        session.SetSpeed(1);
        await Frames(20);
        for (var (i, intro) = (0, session.Intro!); i < 8; i++)
        {
            float[] times = [2.5f, 5.2f, 9.5f, 15, intro.DropTime - 2.2f, intro.DropTime + 0.6f, intro.DropTime + 3, intro.Length - 1];
            intro.Seek(times[i] - 0.5f);
            await Seconds(0.5);
            await Shot("0-intro-" + (i + 1), 1);
        }
        session.Intro!.Skip();
        var state0 = session.Sim.State;
        await Shot("1-inicio", 60);
        session.Sim.OpenCrate(session.Selection.Id);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(state0.Sector.StartX, state0.Sector.StartY + 6), 16, 0.6f);
        await Shot("1-caja-abierta", 60);

        var state = session.Sim.State;
        var (x, y) = (state.Sector.StartX, state.Sector.StartY);
        // The first night in the open.
        session.SetSpeed(0);
        foreach (var c in state.Colonists.Take(6)) (c.Rest, c.Tired, c.Job) = (0.1, true, JobType.None);
        for (var t = 0; t < 12 * state.Config.Balance.TicksPerSecond; t++) session.Sim.Tick();
        await Seconds(3);
        await Shot("1-campamento", 1);
        session.SetSpeed(1);
        Advance(session.Sim, 100);
        session.Hud.ToggleBuildMenu();
        session.Tools.Use(Tool.Build, _main.Config.Building("well"));
        await Shot("2-construir", 60);
        session.Hud.ToggleBuildMenu();
        session.Tools.Use(Tool.Select);

        session.ToggleHeatMap();
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 80, 0.5f);
        session.Select(new(SelectionKind.Cell, state.Grid.Index(x + 5, y - 4)));
        await Shot("3-calor", 60);
        session.ToggleHeatMap();
        session.Select(Selection.None);

        Advance(session.Sim, 1500);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 50, 0.5f);
        await Shot("4-colonia", 90);
        session.ToggleRoofs();
        await Shot("5-interiores", 60);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 20, 0.5f);
        session.Select(new(SelectionKind.Building, state.Buildings.First(b => b.Def.Id == "workshop").Id));
        await Shot("6-taller", 60);
        foreach (var id in new[] { "airlock", "oxygen_pump", "security_center", "laboratory", "factory", "landing_pad", "canteen" })
        {
            if (state.Buildings.Find(b => b.Def.Id == id) is not { } building) { GD.Print("MISSING " + id); continue; }
            session.CameraRig.LookAtPoint(World.Space.ToWorld(building.CenterX, building.CenterY), 19, 0.5f);
            session.Select(new(SelectionKind.Building, building.Id));
            await Shot("12-" + id, 40);
        }
        session.ToggleRoofs();
        session.Select(new(SelectionKind.Colonist, state.Colonists[0].Id));
        session.Hud.ToggleColony();
        await Shot("7-cientificos", 120);
        session.Hud.ToggleColony();
        session.Select(Selection.None);
        var mine = state.Buildings.Where(b => b.Def.Mine).MinBy(b => state.Grid.Distance(state.Grid.Index(b.X, b.Y), state.Grid.Index(x, y)))!;
        session.CameraRig.LookAtPoint(World.Space.ToWorld(mine.CenterX, mine.CenterY), 34, 0.5f);
        await Shot("8-mina", 60);
        while (!state.Rain.Active) Advance(session.Sim, 5);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 34, 0.9f);
        await Shot("9-lluvia", 150);
        Advance(session.Sim, 2400);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 120, 0.5f);
        await Shot("10-avanzado", 90);
        // Reinforcements on the pad and looters on their way.
        var pad = state.Buildings.First(b => b.Def.LandingPad);
        (state.ArrivalIn, state.Raid.NextIn) = (9, 0);
        session.SetSpeed(1);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(pad.CenterX, pad.CenterY), 38, 0.4f);
        await Seconds(5.5);
        await Shot("13-refuerzos", 1);
        await Seconds(5);
        await Shot("14-aterriza", 1);
        session.SetSpeed(0);
        var (rx, ry) = Sim.Colony.RaidSystem.Position(state);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(rx, ry), 26, 0.4f);
        await Shot("15-saqueadores", 40);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 34, 0.9f);
        session.Hud.OpenPauseMenu();
        await Shot("11-pausa", 20);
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
        _main.NewGame(1, Difficulty.Easy, seed: 42);
        var session = _main.Session!;
        session.Intro!.Skip();
        var state = session.Sim.State;
        Array.Clear(state.Grid.Ground);
        Array.Clear(state.Grid.Debris);
        Array.Fill(state.Grid.Measured, true);
        Array.Fill(state.Grid.Vegetation, 1);
        state.Grid.Hotspots.Clear();
        Advance(session.Sim, 1);
        foreach (var type in Enum.GetValues<ResourceType>())
            if (type != ResourceType.Waste) state.Economy.SetStock(type, 1e9);
        string[] ids = ["housing", "well", "workshop", "depot", "scrapyard", "solar_panel", "greenhouse", "canteen", "factory", "airlock", "oxygen_pump", "security_center", "laboratory", "landing_pad"];
        for (var i = 0; state.Buildings.Count < 200 && i < state.Grid.Count; i++)
            if (state.Grid.X(i) % 5 == 0 && state.Grid.Y(i) % 5 == 0 && state.Grid.Distance(i, state.Grid.Index(state.Sector.StartX, state.Sector.StartY)) < 45)
            {
                var def = _main.Config.Building(ids[state.Buildings.Count % ids.Length]);
                foreach (var paid in session.Sim.CostOf(def).Keys) state.Economy.SetStock(paid, 1e9);
                if (session.Sim.Place(def, state.Grid.X(i), state.Grid.Y(i)).Ok) state.Buildings[^1].BuiltSeconds = def.BuildSeconds;
            }
        state.OnBuildingsChanged();
        while (state.Colonists.Count < 150) Sim.Colony.ArrivalSystem.AddColonist(state, state.Sector.StartX - 8 + state.Colonists.Count % 16, state.Sector.StartY + 5 + state.Colonists.Count % 9,
            (Role)(state.Colonists.Count % Enum.GetValues<Role>().Length));
        session.SetSpeed(4);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(state.Sector.StartX, state.Sector.StartY), 110, 0.5f);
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
