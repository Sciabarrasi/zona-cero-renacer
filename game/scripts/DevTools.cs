using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Automation;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Game;

/// <summary>
/// Checks run from the command line, after "--". They never touch the player's games:
/// --smoke            plays for a while, saves, loads and exits. Prints SMOKE_OK if all went well.
/// --shots=&lt;folder&gt;    saves pictures of several moments of a game. With --part=1, 2 or 3, only a third of them, to take them at once.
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

    /// <summary>Puts some people to build something at once, and leaves the game paused with everyone in their place.</summary>
    private async Task SendToWork(GameSession session, IReadOnlyList<Colonist> crew, Building site)
    {
        session.SetSpeed(0);
        foreach (var c in crew) (c.X, c.Y, c.Path, c.PathStep, c.Job) = (site.CenterX, site.CenterY, [], 0, JobType.None);
        await Seconds(0.8);
        foreach (var c in crew) (c.Job, c.Target) = (JobType.Build, site.Id);
        await Seconds(2.2);
    }

    /// <summary>The same as Advance, closing the announcements that come up meanwhile.</summary>
    private async Task Play(GameSession session, double seconds)
    {
        Advance(session.Sim, seconds);
        await Frames(3);
        session.DismissAnnouncements();
    }

    private async Task Smoke()
    {
        _main.ShowMenu();
        await Frames(5);
        await ChooseDifficulty();
        _main.NewGame(1, Difficulty.Easy, tutorial: true, seed: 42);
        await Frames(10);
        var session = _main.Session!;
        await WatchIntro(session);
        await FollowTutorial(session);
        _main.NewGame(1, Difficulty.Easy, seed: 42);
        await Frames(5);
        session = _main.Session!;
        session.Intro!.Skip();
        session.Sim.OpenCrate(session.Sim.State.Buildings.Single(b => b.Def.Crate).Id);
        await Frames(25);
        await PlayWithMouseAndKeyboard(session);
        await Play(session, 420);
        await FurnishAndLayCables(session);
        await GiveAlarms(session);
        await TradeWithTheState(session);
        await CrossTheWater(session);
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
        Check(_main.Session?.Sim.State is { Difficulty: Difficulty.Hard, Colonists.Count: 6, Tutorial: true }, "start a game choosing the difficulty, with the tutorial");
        _main.ShowMenu();
        await Press("MENU_NEW", 0);
        await Press("MENU_TUTORIAL_NO", 0);
        await Press("MENU_START", 1);
        Check(_main.Session?.Sim.State is { Difficulty: Difficulty.Normal, Tutorial: false }, "start a game without the tutorial");
        await Frames(3);
        _main.Session!.Intro!.Skip();
        await Frames(3);
        await Key(Godot.Key.O);
        Check(!FindButtons(_main.Session.Hud).Any(b => b.IsVisibleInTree() && b.TooltipText == Text.T("OBJECTIVES_HINT")), "no missions until the base stands");
    }

    /// <summary>The whole cinematic in a few frames, its end, and the crate opened with its button.</summary>
    private async Task WatchIntro(GameSession session)
    {
        var state = session.Sim.State;
        Check(session.Intro is not null && session.Paused && !session.Hud.Visible, "start with the arrival of the helicopter");
        var helicopter = Helicopters(session.Intro!).First();
        var (lean, shake, last) = (0f, 0f, 0f);
        for (var step = 0; step * 0.05f < session.Intro!.DropTime; step++)
        {
            session.Intro.Seek(step * 0.05f);
            if (step % 30 == 0) await Frames(1);
            Measure(helicopter, 0.05f, step, ref lean, ref shake, ref last);
        }
        CheckLoad("arrival", lean, shake);
        for (var t = session.Intro.DropTime; t < session.Intro.Length; t += 1.5f)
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

    private static IEnumerable<World.Helicopter> Helicopters(Node root) => root.FindChildren("*", "", true, false).OfType<World.Helicopter>();

    /// <summary>How far from upright the load that hangs is, in degrees, and how fast that changes, in degrees per second.</summary>
    private static void Measure(World.Helicopter helicopter, float seconds, int step, ref float lean, ref float shake, ref float last)
    {
        var now = Mathf.RadToDeg(helicopter.Load.Basis.Y.AngleTo(Vector3.Up));
        lean = Math.Max(lean, now);
        if (step > 0) shake = Math.Max(shake, Math.Abs(now - last) / seconds);
        last = now;
    }

    /// <summary>A heavy crate sways a little; it is not thrown about.</summary>
    private static void CheckLoad(string flight, float lean, float shake)
    {
        GD.Print($"LOAD {flight} lean={lean:0.0} shake={shake:0.0}/s");
        Check(lean < 10 && shake < 12, $"keep the crate calm in the {flight}");
    }

    /// <summary>The card of the tutorial, its help and the way out.</summary>
    private async Task FollowTutorial(GameSession session)
    {
        for (var i = 0; i < 300 && ObjectiveSystem.Active(session.Sim.State).Single().Id == "open_crate"; i++) await Frames(1);
        await Frames(20);
        await Press("TUTORIAL_SHOW");
        Check(session.Tools.Current == Tool.Measure, "the tutorial takes out the tool of its step");
        await Key(Godot.Key.Escape);
        await Press("TUTORIAL_SKIP");
        await Frames(3);
        Check(!session.Sim.State.Tutorial && !Visible("TUTORIAL_SKIP").Any(), "skip the tutorial");

        IEnumerable<Button> Visible(string key) => FindButtons(session.Hud).Where(b => b.Text == Text.T(key) && b.IsVisibleInTree());
        async Task Press(string key)
        {
            await Click(Visible(key).First().GetGlobalRect().GetCenter());
            await Frames(2);
        }
    }

    /// <summary>Nothing without the security centre; with it, the announcement, the keys and the buttons.</summary>
    private async Task GiveAlarms(GameSession session)
    {
        var (sim, state) = (session.Sim, session.Sim.State);
        foreach (var old in state.Buildings.Where(b => b.Def.Alarm).ToList()) sim.Demolish(old.Id);
        await Key(Godot.Key.Key2);
        Check(state.Alarm == AlarmLevel.None, "no alarm without a security centre");

        var def = _main.Config.Building("security_center");
        foreach (var type in Enum.GetValues<ResourceType>()) if (type != ResourceType.Waste) state.Economy.SetStock(type, 90);
        var center = state.Grid.Index(state.Sector.StartX, state.Sector.StartY);
        var cell = state.Grid.CellsWithin(center, 30).OrderBy(c => state.Grid.Distance(c, center)).First(c => sim.CanPlace(def, state.Grid.X(c), state.Grid.Y(c)).Ok);
        sim.Place(def, state.Grid.X(cell), state.Grid.Y(cell));
        for (var s = 0; s < 240 && !AlarmSystem.Available(state); s++) Advance(sim, 1);
        await Frames(10);
        await Click(FindButtons(session.Hud).First(b => b.Text == Text.T("ALARM_READY_OK") && b.IsVisibleInTree()).GetGlobalRect().GetCenter());
        Check(!session.Interrupted, "announce the alarm");
        sim.SetAlarm(AlarmLevel.None);
        foreach (var (key, level) in new[] { (Godot.Key.Key2, AlarmLevel.Yellow), (Godot.Key.Key3, AlarmLevel.Orange), (Godot.Key.Key4, AlarmLevel.Red), (Godot.Key.Key1, AlarmLevel.None), (Godot.Key.Key2, AlarmLevel.Yellow), (Godot.Key.Key2, AlarmLevel.None) })
        {
            await Key(key);
            Check(state.Alarm == level, "give the alarm " + level);
            await Frames(12);
        }
        await Click(FindButtons(session.Hud).First(b => b.IsVisibleInTree() && b.TooltipText.StartsWith(Text.T("ALARM_Orange"))).GetGlobalRect().GetCenter());
        Check(state.Alarm == AlarmLevel.Orange, "give the alarm with its button");
        await Key(Godot.Key.Key1);
        GD.Print("ALARM_OK");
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
        await Key(Godot.Key.Space);
        await Key(Godot.Key.Period);
        await Key(Godot.Key.Period);
        Check(session.Speed == 4, "speed up");
        await Key(Godot.Key.Comma);
        Check(session.Speed == 2, "slow down");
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

        Button? Card(string id) => FindButtons(session.Hud).FirstOrDefault(b => b.IsVisibleInTree() && b.TooltipText.Replace("\n   ", " ").StartsWith(Text.BuildingDescription(id)));
        Vector2 Center(string key) => FindButtons(session.Hud).First(b => b.Text == Text.T(key)).GetGlobalRect().GetCenter();
    }

    /// <summary>A canteen furnished and two solar panels joined by hand, with the mouse and the keyboard.</summary>
    private async Task FurnishAndLayCables(GameSession session)
    {
        var (sim, state) = (session.Sim, session.Sim.State);
        session.SetSpeed(0);
        var grid = state.Grid;
        foreach (var cell in grid.CellsWithin(grid.Index(state.Sector.StartX, state.Sector.StartY), 34))
            (grid.Ground[cell], grid.Debris[cell], grid.Measured[cell]) = (0, false, true);
        sim.Tick();
        var canteen = Put("canteen", 1, 0);
        var (a, b) = (Put("solar_panel", 0, 14), Put("solar_panel", 0, 14));
        state.OnBuildingsChanged();
        Check(state.Cables.Any(c => c.Reaches(a.Id)), "lay a cable by itself with a building placed apart");
        foreach (var type in Enum.GetValues<ResourceType>()) if (type != ResourceType.Waste) state.Economy.SetStock(type, 90);

        session.CameraRig.LookAtPoint(World.BuildingsView.Center(canteen), 24, 0.4f);
        session.Select(new(SelectionKind.Building, canteen.Id));
        await Frames(20);
        await Key(Godot.Key.F);
        Check(session.Tools.Room == canteen, "open the inside of a building");
        await Seconds(1.2);
        var before = canteen.Furniture.Count;
        await Click(FindButtons(session.Hud).First(f => f.IsVisibleInTree() && f.TooltipText.StartsWith(Text.T("FURNITURE_television_DESC"))).GetGlobalRect().GetCenter());
        Check(session.Tools.Piece?.Id == "television", "choose a piece of furniture");
        await Key(Godot.Key.R);
        var spot = (from y in Enumerable.Range(0, Interior.Height(canteen)) from x in Enumerable.Range(0, Interior.Width(canteen))
            where sim.CanFurnish(canteen.Id, session.Tools.Piece!, x, y, 1).Ok select (x, y)).First();
        await Click(Tile(canteen, spot.x + 0.5f, spot.y + 1));
        Check(canteen.Furniture.Count == before + 1 && canteen.Furniture[^1].Turn == 1, "place a piece of furniture turned");
        await Key(Godot.Key.Escape);
        await Click(Tile(canteen, spot.x + 0.5f, spot.y + 1));
        Check(session.Tools.Picked?.Def.Id == "television", "choose a piece that is in its place");
        await Click(FindButtons(session.Hud).First(f => f.IsVisibleInTree() && f.Text == Text.T("PIECE_REMOVE")).GetGlobalRect().GetCenter());
        Check(canteen.Furniture.Count == before, "remove a piece of furniture");
        await Key(Godot.Key.Escape);
        Check(session.Tools.Current == Tool.Select, "close the inside of a building");

        await TurnAndShareTheWork();
        await WorkAtTheMine();

        session.CameraRig.LookAtPoint((World.BuildingsView.Center(a) + World.BuildingsView.Center(b)) / 2, 70, 0);
        await Frames(5);
        foreach (var building in new[] { a, b }) foreach (var cable in state.Cables.Where(c => c.Reaches(building.Id)).ToList()) sim.RemoveCable(cable.A, cable.B);
        await Key(Godot.Key.K);
        await Click(On(a));
        await Click(On(b));
        Check(state.Cables.Contains(Cable.Between(a.Id, b.Id)), "lay a cable");
        await Key(Godot.Key.Escape);
        await Click(On(b));
        await Click(On(a));
        Check(!state.Cables.Contains(Cable.Between(a.Id, b.Id)), "remove a cable");
        await Key(Godot.Key.Escape);
        await Key(Godot.Key.Escape);
        session.SetSpeed(1);
        GD.Print("FURNISH_OK");

        // A building turned with the T key and another one with the button, posts of the cables at the corners, and a whole crew at one site.
        async Task TurnAndShareTheWork()
        {
            foreach (var type in Enum.GetValues<ResourceType>()) if (type != ResourceType.Waste) state.Economy.SetStock(type, 400);
            foreach (var site in state.Buildings.Where(o => !o.Completed).ToList()) sim.Demolish(site.Id);
            foreach (var c in state.Colonists) (c.Hydration, c.Nutrition, c.Rest, c.Oxygen, c.Radiation, c.Load) = (1, 1, 1, 1, 0, 0);
            var def = _main.Config.Building("infirmary");
            await Frames(2);
            session.Tools.Use(Tool.Build, def);
            await Key(Godot.Key.T);
            Check(session.Tools.BuildTurn == 1, "turn a building with the keyboard");
            var place = grid.CellsWithin(grid.Index(state.Sector.StartX, state.Sector.StartY), 55).OrderBy(c => grid.Distance(c, grid.Index(state.Sector.StartX, state.Sector.StartY)))
                .First(c => sim.CanPlace(def, grid.X(c), grid.Y(c), 0, 1).Ok);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(grid.X(place) + 1, grid.Y(place) + 2), 40, 0);
            await Frames(5);
            await Click(session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(grid.X(place) + (def.Height - 1) / 2, grid.Y(place) + (def.Width - 1) / 2)));
            var turned = state.Buildings[^1];
            Check(turned.Def == def && (turned.X, turned.Y, turned.Turn, turned.Width) == (grid.X(place), grid.Y(place), 1, def.Height), "place it turned");

            session.Hud.ToggleBuildMenu();
            session.Tools.Use(Tool.Build, _main.Config.Building("solar_panel"));
            await Frames(5);
            var button = FindButtons(session.Hud).First(f => f.IsVisibleInTree() && f.Text == Text.T("PIECE_TURN"));
            await Click(button.GetGlobalRect().GetCenter());
            Check(session.Tools.BuildTurn == 1, "turn a building with the button");
            session.Hud.ToggleBuildMenu();
            await Key(Godot.Key.Escape);

            await Frames(5);
            foreach (var cable in state.Cables)
            {
                var posts = session.CablesView.PostsOf(cable)!.Value;
                Check(AtCorner(state.BuildingById(cable.A)!, posts.From) && AtCorner(state.BuildingById(cable.B)!, posts.To), $"put the posts of the cables at the corners ({cable} {posts})");
            }
            Check(state.Cables.Count > 0, "have some cable to look at");

            // Everybody at the same site: sent there one by one, wherever the order comes from.
            var crew = state.Colonists.Where(c => c.Health > 0.5).Take(9).ToList();
            await SendToWork(session, crew, turned);
            var seen = crew.Select(c => session.ColonistsView.Look(c.Id)).ToList();
            var closest = seen.SelectMany((a, i) => seen.Skip(i + 1).Select(b => a is null || b is null ? 0 : a.Value.Position.DistanceTo(b.Value.Position))).Min();
            Check(closest > 0.9f && seen.All(s => s is { } one && Outside(turned, one.Position) is > 0.2f and < 1.2f), $"see each builder in a different place around the site ({closest:0.00} m)");
            GD.Print($"TURN_OK cables={state.Cables.Count} crew={crew.Count} closest={closest:0.00}");

            static float Outside(Building b, Vector3 at) => Math.Max(Math.Abs(at.X - World.BuildingsView.Center(b).X) - b.Width, Math.Abs(at.Z - World.BuildingsView.Center(b).Z) - b.Height);

            bool AtCorner(Building b, Vector3 post)
            {
                var from = post - World.BuildingsView.Center(b);
                return Math.Abs(Math.Abs(from.X) - b.Width) < 0.4f && Math.Abs(Math.Abs(from.Z) - b.Height) < 0.4f;
            }
        }

        // A post placed with the mouse, someone who builds it from outside, and a miner who goes in and is no longer seen.
        async Task WorkAtTheMine()
        {
            foreach (var old in state.Buildings.Where(o => o.Def.MinerPost).ToList()) sim.Demolish(old.Id);
            var place = FootOfAMountain(session);
            foreach (var site in state.Buildings.Where(o => !o.Completed).ToList()) sim.Demolish(site.Id);
            foreach (var c in state.Colonists) (c.Hydration, c.Nutrition, c.Rest, c.Oxygen, c.Radiation, c.Load) = (1, 1, 1, 1, 0, 0);
            state.Economy.SetStock(ResourceType.Ore, 0);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(grid.X(place), grid.Y(place)), 60, 0);
            await Frames(5);
            var def = _main.Config.Building("miner_post");
            session.Tools.Use(Tool.Build, def);
            await Click(session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(grid.X(place) + 1, grid.Y(place))));
            Check(state.CountOf("miner_post") == 1 && state.Buildings.Exists(b => b.Def.Mine && MiningSystem.IsClosed(state, b)), "place a miners' post at the foot of a mountain");
            var post = state.Buildings.First(b => b.Def.MinerPost);
            var mine = MiningSystem.MineOf(state, post)!;
            Colonist? builder = null;
            for (var i = 0; i < 900 && !post.Completed && builder is null; i++)
            {
                sim.Tick();
                builder = state.Colonists.Find(c => c is { Job: JobType.Build, Arrived: true } && c.Target == post.Id);
            }
            await Seconds(1.5);
            var seen = builder is null ? null : session.ColonistsView.Look(builder.Id);
            var way = World.BuildingsView.Center(post) - (seen?.Position ?? Vector3.Zero);
            Check(seen is not null && way.Normalized().Dot(seen.Value.Looking) > 0.6f && Math.Max(Math.Abs(way.X) - 3, Math.Abs(way.Z) - 2) > 0.2f && (builder!.Role == Role.Technician ? seen.Value.Tool is World.Prop.Hammer or World.Prop.Torch : seen.Value.Tool is World.Prop.Shovel),
                $"see someone build from outside, looking at it ({builder?.Role} {way} {seen}; post finished: {post.Completed})");
            Colonist? digger = null;
            for (var i = 0; i < 6000 && digger is null && !mine.Completed; i++)
            {
                sim.Tick();
                digger = state.Colonists.Find(c => c is { Job: JobType.Build, Arrived: true } && c.Target == mine.Id);
            }
            await Seconds(1);
            Check(digger is { Role: Role.Miner } && !MiningSystem.IsClosed(state, mine) && session.ColonistsView.Look(digger.Id) is not null && session.Hud.MineMarks.Shown > 0, $"see a miner open the entrance ({digger?.Role}, {mine.Status})");
            Colonist? miner = null;
            for (var i = 0; i < 6000 && miner is null; i++)
            {
                sim.Tick();
                miner = state.Colonists.Find(c => c is { Job: JobType.Mine, Arrived: true });
            }
            await Frames(5);
            Check(miner is not null && session.ColonistsView.Look(miner.Id) is null && session.Hud.MineMarks.Shown > 0, "see the progress of a miner who is inside the mine, and not the miner");
            GD.Print("MINE_OK");
        }

        Building Put(string id, int size, double away) => DevTools.Put(session, id, size, away);
        Vector2 On(Building building) => session.CameraRig.Camera.UnprojectPosition(World.BuildingsView.Center(building));
        Vector2 Tile(Building room, float x, float y) => session.CameraRig.Camera.UnprojectPosition(World.FurnitureView.PointOf(room, x, y));
    }

    /// <summary>The announcement, the panel with its three tabs, an order that arrives and a blueprint that is used, with the mouse.</summary>
    private async Task TradeWithTheState(GameSession session)
    {
        var (sim, state) = (session.Sim, session.Sim.State);
        session.DismissAnnouncements();
        session.Hud.AnnounceState(1);
        await Frames(5);
        await Press(Text.T("STATE_NEWS_OPEN"));
        Check(!session.Interrupted && session.Hud.StateOpen, "go from the announcement to the milestones");
        await Key(Godot.Key.Escape);
        Check(!session.Hud.StateOpen, "close the panel of the State");
        state.StatePoints = 200;
        state.Blueprints.Clear();
        if (SupplySystem.Pad(state) is null) Put(session, "landing_pad");
        state.ArrivalIn = -1;

        await Key(Godot.Key.P);
        await Press(Text.T("STATE_TAB_Supplies"));
        await Press("+");
        Check(SupplySystem.CratesOrdered(state) == 1, "order a crate");
        await Press(Text.T("SUPPLY_CALL"));
        Check(state.SupplyIn > 0 && state.StatePoints < 200, "call the supplies");
        // The last seconds, as they are seen.
        state.SupplyIn = 11;
        session.SetSpeed(4);
        World.Helicopter? helicopter = null;
        var (lean, shake, last, before, steps) = (0f, 0f, 0f, state.SupplyIn, 0);
        while (state.SupplyIn > 0.5)
        {
            await Frames(1);
            helicopter ??= Helicopters(session).FirstOrDefault(h => h.Visible && h.GetParent() is World.PadFlight);
            if (helicopter is null || before - state.SupplyIn < 0.09) continue;
            Measure(helicopter, (float)(before - state.SupplyIn), steps++, ref lean, ref shake, ref last);
            before = state.SupplyIn;
        }
        session.SetSpeed(1);
        CheckLoad("supply flight", lean, shake);
        // Without the autopilot, which has its own plans for the points.
        for (var t = 0; t < (SupplySystem.FlightSeconds(state) + 1) * state.Config.Balance.TicksPerSecond; t++) sim.Tick();
        Check(state.Stats.SupplyFlights == 1, "receive the supplies");

        var def = _main.Config.Building("solar_field");
        await Press(Text.T("STATE_TAB_Blueprints"));
        await Press(Text.T("STATE_POINTS", def.Blueprint));
        Check(state.Blueprints.Contains(def.Id), "get a blueprint");
        await Press(Text.T("BLUEPRINT_BUILD"));
        Check(!session.Hud.StateOpen && session.Tools.Blueprint == def, "take the building out of its blueprint");
        await Key(Godot.Key.Escape);
        foreach (var type in sim.CostOf(def).Keys) state.Economy.SetStock(type, 1000);
        Put(session, def.Id);
        foreach (var advanced in _main.Config.Buildings.Where(b => b.Blueprint > 0)) World.BuildingMeshes.For(advanced);
        await Frames(10);
        session.DismissAnnouncements();
        GD.Print("STATE_OK");

        async Task Press(string text)
        {
            await Frames(12);
            await Click(FindButtons(session.Hud).First(b => b.IsVisibleInTree() && !b.Disabled && b.Text == text && (text != Text.T("TOOL_BUILD") || b.TooltipText == Text.T("BLUEPRINT_BUILD_HINT"))).GetGlobalRect().GetCenter());
            await Frames(3);
        }
    }

    /// <summary>A finished building in the free place closest to the start, at some distance if asked.</summary>
    private static Building Put(GameSession session, string id, int size = 0, double away = 0)
    {
        var (sim, state) = (session.Sim, session.Sim.State);
        var grid = state.Grid;
        var def = state.Config.Building(id);
        foreach (var type in sim.CostOf(def, size).Keys) state.Economy.SetStock(type, 1000);
        state.Economy.SetStock(ResourceType.Scrap, 1000);
        var center = grid.Index(state.Sector.StartX, state.Sector.StartY);
        var refusals = grid.CellsWithin(center, 55).Select(c => sim.CanPlace(def, grid.X(c), grid.Y(c), size).Refusal).CountBy(r => r).ToList();
        if (refusals.All(r => r.Key != Refusal.None)) throw new InvalidOperationException($"No room for {id}: {string.Join(", ", refusals)}");
        var cell = grid.CellsWithin(center, 55).Where(c => grid.Distance(c, center) > away).OrderBy(c => grid.Distance(c, center))
            .First(c => sim.CanPlace(def, grid.X(c), grid.Y(c), size).Ok && (away == 0 || !CableSystem.Touches(state, grid.X(c), grid.Y(c), def.Width, def.Height)));
        sim.Place(def, grid.X(cell), grid.Y(cell), size);
        state.Buildings[^1].BuiltSeconds = def.BuildSeconds;
        state.OnBuildingsChanged();
        return state.Buildings[^1];
    }

    /// <summary>A bridge with the mouse, what the panels say of a river and of a drum, and the reach of a distribution station.</summary>
    private async Task CrossTheWater(GameSession session)
    {
        var (sim, grid) = (session.Sim, session.Sim.State.Grid);
        session.SetSpeed(0);
        foreach (var type in new[] { ResourceType.Scrap, ResourceType.Zirconium }) sim.State.Economy.SetStock(type, 500);
        var bridge = _main.Config.Building("bridge");
        var place = Enumerable.Range(0, grid.Count).Where(c => BridgeSystem.Find(sim.State, grid.X(c), grid.Y(c), 0, out _) == Refusal.None).OrderBy(c => grid.Distance(c, sim.State.CampCell)).First();
        foreach (var cell in grid.CellsWithin(place, 12)) grid.Measured[cell] = true;
        session.CameraRig.LookAtPoint(World.Space.ToWorld(grid.X(place), grid.Y(place)), 40, 0);
        await Seconds(1.2);
        var bridges = sim.State.CountOf("bridge");
        session.Tools.Use(Tool.Build, bridge);
        await Move(session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(grid.X(place), grid.Y(place))));
        Check(session.Tools.Tips.Any(t => !t.Bad) && session.Tools.Tips.All(t => !t.Bad), "the tip of a bridge: " + string.Join(" | ", session.Tools.Tips.Select(t => t.Text)));
        await Key(Godot.Key.T);
        await Key(Godot.Key.T);
        await Click(_mouse / GetTree().Root.GetFinalTransform().Scale);
        Check(sim.State.CountOf("bridge") == bridges + 1, "placing a bridge");
        session.Select(new(SelectionKind.Building, sim.State.Buildings[^1].Id));
        await Frames(3);
        session.Select(new(SelectionKind.Cell, place));
        await Frames(3);
        if (grid.Drums.FirstOrDefault() is { } drum)
        {
            grid.Measured[drum.Cell] = true;
            session.Select(new(SelectionKind.Cell, drum.Cell));
            await Frames(3);
        }
        foreach (var id in new[] { "distribution_station", "river_intake", "purifier" })
        {
            session.Tools.Use(Tool.Build, _main.Config.Building(id));
            await Frames(3);
        }
        session.Tools.Use(Tool.Select);
        session.SetSpeed(1);
    }

    /// <summary>Where a miners' post fits, as close as possible to the camp, with the ground around it clean and without sources.</summary>
    private static int FootOfAMountain(GameSession session)
    {
        var (sim, grid) = (session.Sim, session.Sim.State.Grid);
        var def = sim.State.Config.Building("miner_post");
        foreach (var type in sim.CostOf(def).Keys) sim.State.Economy.SetStock(type, 1000);
        foreach (var place in Enumerable.Range(0, grid.Count).OrderBy(c => grid.Distance(c, sim.State.CampCell)))
        {
            // A mine that is already open there would be used again.
            if (sim.State.Buildings.Any(b => b.Def.Mine && grid.Distance(place, grid.Index(b.X, b.Y)) < 14)) continue;
            if (!grid.IsLand(place) || MiningSystem.FindEntrance(sim.State, grid.X(place), grid.Y(place), def.Width, def.Height, out _) != Refusal.None) continue;
            foreach (var cell in grid.CellsWithin(place, 14).Where(grid.IsLand)) (grid.Ground[cell], grid.Debris[cell], grid.Measured[cell]) = (0, false, true);
            foreach (var drum in grid.Drums.Where(d => grid.Distance(d.Cell, place) < 40).ToList()) grid.Unearth(drum);
            grid.Hotspots.RemoveAll(h => grid.Distance(h.Cell, place) < 40);
            Sim.World.RadiationSystem.UpdateDose(sim.State);
            if (sim.CanPlace(def, grid.X(place), grid.Y(place)).Ok) return place;
        }
        throw new InvalidOperationException("No mountain has room for a miners' post.");
    }

    /// <summary>Clean ground where there was anything else.</summary>
    private static void Flatten(Sim.World.WorldGrid grid, int cell)
    {
        (grid.Ground[cell], grid.Debris[cell], grid.Measured[cell], grid.Tree[cell], grid.Rock[cell], grid.Water[cell]) = (0, false, true, false, false, Sim.World.WaterKind.None);
        if (grid.Drums.Find(d => d.Cell == cell) is { } drum) grid.Unearth(drum);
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
        var part = Argument("--part");
        // The size of a Steam Deck, the smallest supported.
        DisplayServer.WindowSetMode(DisplayServer.WindowMode.Windowed);
        DisplayServer.WindowSetSize(new Vector2I(1280, 800));
        if (part == "7")
        {
            await WaterShots();
            GD.Print("SHOTS_OK");
            return;
        }
        if (part == "6")
        {
            await TurnShots();
            GD.Print("SHOTS_OK");
            return;
        }
        if (part == "5")
        {
            await WorkShots();
            GD.Print("SHOTS_OK");
            return;
        }
        if (part == "4")
        {
            await StateShots();
            GD.Print("SHOTS_OK");
            return;
        }
        if (part is null or "1")
        {
            _main.ShowMenu();
            await Shot("0-menu", 20);
            await Click(FindButtons(_main).First(b => b.Text == Text.T("MENU_NEW")).GetGlobalRect().GetCenter());
            await Shot("0-dificultad", 20);
        }
        _main.NewGame(1, Difficulty.Easy, tutorial: true, seed: 42);
        var session = _main.Session!;
        session.SetSpeed(1);
        await Frames(20);
        if (part is null or "1") for (var (i, intro) = (0, session.Intro!); i < 8; i++)
        {
            float[] times = [0.9f, 3.2f, 9.5f, 15, intro.DropTime - 2.2f, intro.DropTime + 0.6f, intro.DropTime + 3, intro.Length - 1];
            intro.Seek(times[i] - 0.5f);
            await Seconds(0.5);
            await Shot("0-intro-" + (i + 1), 1);
            if (i != 4) continue;
            // From below, where nothing can be missing.
            intro.ProcessMode = ProcessModeEnum.Disabled;
            var camera = GetViewport().GetCamera3D();
            var above = intro.FindChildren("*", "", true, false).OfType<World.Helicopter>().First().GlobalPosition;
            camera.LookAtFromPosition(above + new Vector3(6, -8, 6), above + Vector3.Up);
            await Shot("0-intro-desde-abajo", 3);
            intro.ProcessMode = ProcessModeEnum.Inherit;
        }
        session.Intro!.Skip();
        var state0 = session.Sim.State;
        await Shot("1-inicio", 60);
        session.Sim.OpenCrate(session.Selection.Id);
        if (part is null or "1")
        {
            await Seconds(1.5);
            session.ShowStep();
            await Move(session.CameraRig.Camera.UnprojectPosition(World.SiteView.Center(state0.Sector)));
            await Seconds(1.5);
            await Shot("1-tutorial", 1);
            session.Sim.OrderSurvey(state0.Sector.StartX - 4, state0.Sector.StartY - 8, state0.Sector.StartX + 13, state0.Sector.StartY + 9, true);
            session.Tools.Use(Tool.Select);
            await Seconds(6);
            await Shot("1-tutorial-midiendo", 1);
            session.Tools.Use(Tool.Select);
        }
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
        await Play(session, 100);
        if (part is "2" or "3")
        {
            await Play(session, 1500);
            if (part == "3") await Play(session, 2400);
            else await Colony();
            if (part == "3") await Advanced();
            GD.Print("SHOTS_OK");
            return;
        }
        session.Hud.ToggleBuildMenu();
        session.Tools.Use(Tool.Build, _main.Config.Building("canteen"));
        await Shot("2-construir", 60);
        session.Hud.ToggleBuildMenu();
        session.Tools.Use(Tool.Select);

        session.ToggleHeatMap();
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 80, 0.5f);
        session.Select(new(SelectionKind.Cell, state.Grid.Index(x + 5, y - 4)));
        await Shot("3-calor", 60);
        session.ToggleHeatMap();
        session.Select(Selection.None);

        await StageShots(session);
        if (part is null)
        {
            await Play(session, 1500);
            await Colony();
            await Play(session, 2400);
            await Advanced();
        }
        GD.Print("SHOTS_OK");

        // Every trade at work, frame by frame, and the mine with its post.
        async Task WorkShots()
        {
            _main.NewGame(1, Difficulty.Easy, seed: 42);
            var session = _main.Session!;
            session.Intro!.Skip();
            var (sim, state) = (session.Sim, session.Sim.State);
            await Play(session, 420);
            while (Math.Abs(state.Hour - 11) > 0.15) Advance(sim, 1);
            await Play(session, 0);
            session.DismissAnnouncements();
            session.SetSpeed(0);

            // A sheet with one row per activity and one column per moment.
            session.Hud.Visible = false;
            var floor = new Vector3(0, 300, 0);
            var stage = new Node3D { Position = floor };
            session.AddChild(stage);
            stage.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(60, 0.1f, 60) }, Position = new Vector3(0, -0.05f, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("8a8d78") } });
            var figures = new World.Figures();
            stage.AddChild(figures);
            var camera = new Camera3D { Fov = 24 };
            stage.AddChild(camera);
            camera.MakeCurrent();
            var rows = new (string Name, Role Role, JobType Job, string? Station, float Every)[]
            {
                ("medir", Role.Dosimetrist, JobType.Measure, null, 1.13f), ("limpiar", Role.Decontaminator, JobType.Clean, null, 1.43f), ("construir", Role.Technician, JobType.Build, null, 1.77f),
                ("cavar", Role.Miner, JobType.Build, null, 0.3f), ("reparar", Role.Technician, JobType.Repair, null, 0.8f), ("palanca", Role.Technician, JobType.Operate, "spares_machine", 1.2f),
                ("horno", Role.Technician, JobType.Operate, "smelter", 0.6f), ("cultivar", Role.Botanist, JobType.Operate, "potato", 1.71f), ("laboratorio", Role.Medic, JobType.Operate, "medicine_bench", 1.1f),
                ("curar", Role.Medic, JobType.Treat, null, 1.1f), ("vigilar", Role.Guard, JobType.Operate, "camera_terminal", 1.6f), ("caminar", Role.Dosimetrist, JobType.Measure, "walk", 0.7f),
                ("cargar", Role.Miner, JobType.Haul, "walk", 0.7f), ("comer", Role.Medic, JobType.Eat, "camp", 0.4f), ("refugio", Role.Botanist, JobType.Shelter, "red", 0.5f),
                ("desenterrar", Role.Decontaminator, JobType.Unearth, null, 0.3f), ("ir-a-desenterrar", Role.Decontaminator, JobType.Unearth, "walk", 0.7f), ("llevar-bidon", Role.Decontaminator, JobType.Haul, "walk", 0.7f),
            };
            for (var page = 0; page * 5 < rows.Length; page++)
            {
                for (var r = 0; r < 5 && page * 5 + r < rows.Length; r++)
                {
                    var (_, role, job, station, every) = rows[page * 5 + r];
                    var someone = new Colonist { Id = 2, Name = "", Role = role, Job = job, Load = job == JobType.Haul ? 4 : 0, HasDrum = role == Role.Decontaminator && job == JobType.Haul };
                    for (var i = 0; i < 8; i++)
                    {
                        var t = 0.35f + i * every;
                        var motion = station switch
                        {
                            "walk" => World.Motions.Walk(someone, t, false), "camp" => World.Motions.Eat(t, true), "red" => World.Motions.Shelter(t, i > 3),
                            _ => World.Motions.Work(state, someone, t, station),
                        };
                        var at = new Vector3((i - 3.5f) * 2.0f, 0, (r - 2) * 3.0f);
                        var hand = figures.Add(new Transform3D(new Basis(Vector3.Up, 0.6f), at), motion.Posture, Ui.Roles.Suit(role), motion.Right, motion.Left, motion.Chest, motion.Back);
                        if (motion.Effect != World.Effect.None) World.Motions.Emit(figures, motion.Effect, hand, motion.Reach, t, 0);
                    }
                }
                figures.Flush();
                camera.LookAtFromPosition(floor + new Vector3(0, 20, 28), floor + new Vector3(0, 0.4f, 0.4f), Vector3.Up);
                await Shot($"30-oficios-{page + 1}", 10);
            }
            stage.QueueFree();
            session.CameraRig.Camera.MakeCurrent();
            session.Hud.Visible = true;

            // The mine.
            foreach (var old in state.Buildings.Where(b => b.Def.MinerPost).ToList()) sim.Demolish(old.Id);
            var place = FootOfAMountain(session);
            MiningSystem.FindEntrance(state, state.Grid.X(place), state.Grid.Y(place), 3, 2, out var entrance);
            var between = (World.Space.ToWorld(state.Grid.X(place), state.Grid.Y(place)) + World.Space.ToWorld(entrance.X + 1, entrance.Y + 1)) / 2;
            session.CameraRig.LookAtPoint(between, 34, 0.5f);
            await Frames(40);
            session.Tools.Use(Tool.Build, _main.Config.Building("miner_post"));
            await Move(session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(state.Grid.X(place) + 1, state.Grid.Y(place))));
            await Shot("31-colocar-puesto", 30);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(state.Sector.StartX, state.Sector.StartY), 150, 0.5f);
            await Shot("35-montanas", 60);
            session.CameraRig.LookAtPoint(between, 28, 0.5f + World.FurnitureView.YawOf(entrance.Turn));
            session.Tools.Use(Tool.Select);
            sim.Place(_main.Config.Building("miner_post"), state.Grid.X(place), state.Grid.Y(place));
            var post = state.Buildings[^1];
            var mine = MiningSystem.MineOf(state, post)!;
            post.BuiltSeconds = post.Def.BuildSeconds;
            state.OnBuildingsChanged();
            for (var i = 0; i < 3; i++) ArrivalSystem.AddColonist(state, (int)mine.CenterX, (int)mine.CenterY + 3, Role.Miner);
            session.Select(new(SelectionKind.Building, post.Id));
            state.Economy.SetStock(ResourceType.Ore, 0);
            for (var t = 0; t < 2400 && mine.BuildProgress < 0.4; t++) sim.Tick();
            session.SetSpeed(1);
            await Shot("31-abriendo-mina", 60);
            for (var t = 0; t < 2400 && !mine.Completed; t++) sim.Tick();
            for (var t = 0; t < 1200 && state.Colonists.Count(c => c is { Job: JobType.Mine, Arrived: true }) < 3; t++) sim.Tick();
            session.SetSpeed(1);
            await Seconds(2.5);
            await Shot("32-mina", 1);
            session.CameraRig.LookAtPoint(World.BuildingsView.Center(post), 15, 1.9f);
            await Shot("32-puesto", 60);

            // Around the base, as the player sees it.
            session.Select(Selection.None);
            foreach (var id in new[] { "laboratory", "factory", "security_center" })
            {
                Put(session, id);
                foreach (var starter in _main.Config.Furniture.Where(f => f.Rooms.Contains(id) && f.Workers > 0))
                    if (Interior.FindSpot(state.Buildings[^1], starter) is { } spot) sim.Furnish(state.Buildings[^1].Id, starter, spot.X, spot.Y, spot.Turn);
            }
            foreach (var role in new[] { Role.Guard, Role.Guard, Role.Medic, Role.Botanist, Role.Technician, Role.Technician }) ArrivalSystem.AddColonist(state, state.Sector.StartX, state.Sector.StartY, role);
            foreach (var type in new[] { ResourceType.Herbs, ResourceType.Water, ResourceType.Energy, ResourceType.Ore, ResourceType.Zirconium, ResourceType.Mycelium }) state.Economy.SetStock(type, 60);
            foreach (var (name, job, role) in new[]
            {
                ("33-midiendo", JobType.Measure, Role.Dosimetrist), ("33-limpiando", JobType.Clean, Role.Decontaminator), ("33-construyendo", JobType.Build, Role.Technician), ("34-cultivando", JobType.Operate, Role.Botanist),
                ("34-maquinas", JobType.Operate, Role.Technician), ("34-laboratorio", JobType.Operate, Role.Medic), ("34-guardias", JobType.Operate, Role.Guard), ("34-comiendo", JobType.Eat, Role.Miner),
            })
            {
                if (name == "34-cultivando") session.ToggleRoofs();
                session.SetSpeed(1);
                var someone = await Find(c => c.Arrived && c.Job == job && (job == JobType.Eat || c.Role == role) && (job != JobType.Build || state.BuildingById(c.Target)!.BuildProgress < 0.4));
                if (someone is null) { GD.Print("MISSING " + name); continue; }
                session.CameraRig.LookAtPoint(World.Space.ToWorld(someone.X, someone.Y), 11, 0.6f);
                await Seconds(1.6);
                GD.Print($"{name}: {someone.Job} {someone.Arrived}");
                await Shot(name, 1);
            }

            async Task<Colonist?> Find(Func<Colonist, bool> suits)
            {
                for (var i = 0; i < 400; i++)
                {
                    if (state.Colonists.Find(c => suits(c)) is { } found) return found;
                    await Play(session, 1);
                }
                return null;
            }
        }

        // Rivers, swamps, bridges, the network, the buried drums and a mine that has run out.
        async Task WaterShots()
        {
            _main.NewGame(1, Difficulty.Easy, seed: 42);
            var session = _main.Session!;
            session.Intro!.Skip();
            var (sim, state) = (session.Sim, session.Sim.State);
            var grid = state.Grid;
            var camp = grid.Index(state.Sector.StartX, state.Sector.StartY);
            await Play(session, 420);
            while (Math.Abs(state.Hour - 11) > 0.15) Advance(sim, 1);
            await Play(session, 0);
            session.SetSpeed(0);
            Array.Fill(grid.Measured, true);
            foreach (var cell in Enumerable.Range(0, grid.Count).Where(grid.IsLand)) grid.Debris[cell] = grid.Debris[cell] && grid.Ground[cell] > 30;
            foreach (var type in Enum.GetValues<ResourceType>()) state.Economy.SetStock(type, 5000);
            session.Terrain.RefreshNow();
            session.CameraRig.LookAtPoint(World.Space.ToWorld(60, 60), 150, 0.2f);
            await Shot("70-mapa", 60);

            var river = Enumerable.Range(0, grid.Count).Where(c => grid.Water[c] == Sim.World.WaterKind.River && BridgeSystem.Find(state, grid.X(c), grid.Y(c), 0, out _) == Refusal.None).MinBy(c => grid.Distance(c, camp));
            var swamp = Enumerable.Range(0, grid.Count).Where(c => grid.Water[c] == Sim.World.WaterKind.Swamp && World.WaterView.IsDeep(grid, grid.X(c), grid.Y(c))).MinBy(c => grid.Distance(c, camp));
            await Look(river, 30, 0.5f, "71-rio");
            await Look(swamp, 30, 0.5f, "71-pantano");
            await Point(river, "bridge", 34, "72-puente-tip");
            Done(sim.Place(state.Config.Building("bridge"), grid.X(river), grid.Y(river)), "bridge");
            foreach (var (i, c) in state.Colonists.Take(3).Index()) (c.X, c.Y, c.Path, c.Job) = (state.Buildings[^1].CenterX, state.Buildings[^1].CenterY + i - 1, [], JobType.None);
            session.Select(new(SelectionKind.Building, state.Buildings[^1].Id));
            await Look(river, 24, 0.7f, "72-puente");

            var intake = state.Config.Building("river_intake");
            var bank = Enumerable.Range(0, grid.Count).Where(c => { grid.Ground[c] = Math.Min(grid.Ground[c], 30); return sim.CanPlace(intake, grid.X(c), grid.Y(c)).Ok; }).MinBy(c => grid.Distance(c, camp));
            await Point(grid.Index(grid.X(bank) + 1, grid.Y(bank) + 1), "river_intake", 34, "73-toma-tip");
            Done(sim.Place(intake, grid.X(bank), grid.Y(bank)), "intake");
            var plant = Near(state.Config.Building("purifier"), bank);
            Done(sim.Place(state.Config.Building("purifier"), grid.X(plant), grid.Y(plant)), "purifier");
            var purifier = state.Buildings[^1];
            for (var i = 0; i < 100; i++) sim.Furnish(purifier.Id, state.Config.FurnitureOf("distiller"), i % 10, i / 10, 0);
            await Look(bank, 34, 0.6f, "73-toma");
            session.CameraRig.LookAtPoint(World.Space.ToWorld(purifier.CenterX, purifier.CenterY), 16, 0.3f);
            session.ToggleRoofs();
            session.Select(new(SelectionKind.Building, purifier.Id));
            await Shot("73-planta", 30);
            session.ToggleRoofs();

            var station = Near(state.Config.Building("distribution_station"), grid.Index(state.Sector.StartX + 16, state.Sector.StartY));
            await Point(grid.Index(grid.X(station) + 1, grid.Y(station) + 1), "distribution_station", 110, "74-estacion-tip");
            Done(sim.Place(state.Config.Building("distribution_station"), grid.X(station), grid.Y(station)), "station");
            session.Select(new(SelectionKind.Building, state.Buildings[^1].Id));
            await Look(station, 24, 0.6f, "74-estacion");

            var drum = grid.Drums.MinBy(d => grid.Distance(d.Cell, camp))!;
            session.Select(new(SelectionKind.Cell, drum.Cell));
            foreach (var (i, c) in state.Colonists.Where(c => c.Role == Role.Decontaminator).Take(2).Index())
                (c.X, c.Y, c.Path, c.Job, c.HasDrum) = (grid.X(drum.Cell) + 1.2 - i * 2.4, grid.Y(drum.Cell) + 1, [], JobType.None, i == 1);
            await Look(drum.Cell, 24, 0.5f, "75-vertedero");
            session.ToggleHeatMap();
            await Look(drum.Cell, 60, 0.5f, "75-vertedero-calor");
            session.ToggleHeatMap();

            var foot = FootOfAMountain(session);
            await Point(grid.Index(grid.X(foot) + 1, grid.Y(foot) + 1), "miner_post", 34, "76-veta-tip");
            Done(sim.Place(state.Config.Building("miner_post"), grid.X(foot), grid.Y(foot)), "miner post");
            foreach (var b in state.Buildings.Where(b => b.Def.Mine)) (b.BuiltSeconds, b.OreLeft) = (b.Def.BuildSeconds, 0);
            state.OnBuildingsChanged();
            for (var t = 0; t < 10; t++) sim.Tick();
            session.Select(new(SelectionKind.Building, state.Buildings.Last(b => b.Def.Mine).Id));
            await Look(foot, 26, 0.4f, "76-agotada");

            async Task Look(int cell, float distance, float yaw, string name)
            {
                session.Tools.Use(Tool.Select);
                session.CameraRig.LookAtPoint(World.Space.ToWorld(grid.X(cell), grid.Y(cell)), distance, yaw);
                await Shot(name, 40);
            }

            // What is about to be placed, with what it says.
            async Task Point(int cell, string id, float distance, string name)
            {
                session.CameraRig.LookAtPoint(World.Space.ToWorld(grid.X(cell), grid.Y(cell)), distance, 0.5f);
                await Frames(40);
                session.Tools.Use(Tool.Build, state.Config.Building(id));
                session.Tools.Pointer = session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(grid.X(cell), grid.Y(cell)));
                await Shot(name, 5);
                session.Tools.Pointer = null;
            }

            int Near(Sim.Config.BuildingDef def, int cell) => Enumerable.Range(0, grid.Count).Where(c => grid.Distance(c, cell) < 30 && sim.CanPlace(def, grid.X(c), grid.Y(c)).Ok).MinBy(c => grid.Distance(c, cell));

            void Done(CommandResult result, string what)
            {
                Check(result.Ok, what + " " + result.Refusal);
                state.Buildings[^1].BuiltSeconds = 1000;
                state.OnBuildingsChanged();
                foreach (var type in Enum.GetValues<ResourceType>()) state.Economy.SetStock(type, 60);
                for (var t = 0; t < 10; t++) sim.Tick();
                foreach (var type in Enum.GetValues<ResourceType>()) state.Economy.SetStock(type, type == ResourceType.Waste ? 20 : 500);
            }
        }

        // Buildings turned every way, their cables and a crew at one site, on clean ground.
        async Task TurnShots()
        {
            _main.NewGame(1, Difficulty.Easy, seed: 42);
            var session = _main.Session!;
            session.Intro!.Skip();
            var (sim, state) = (session.Sim, session.Sim.State);
            var grid = state.Grid;
            var (x, y) = (state.Sector.StartX - 14, state.Sector.StartY + 4);
            foreach (var cell in grid.CellsWithin(grid.Index(x + 14, y + 6), 30)) Flatten(grid, cell);
            grid.Recount();
            grid.Hotspots.Clear();
            Sim.World.RadiationSystem.UpdateDose(state);
            foreach (var type in Enum.GetValues<ResourceType>()) state.Economy.SetStock(type, 5000);
            for (var turn = 0; turn < 4; turn++)
            {
                if (turn != 2) At("infirmary", turn * 7, 0, turn); // The crate is there.
                At("energy_collector", turn * 7, 8, turn);
                At("solar_panel", turn * 7 + 3, 9, turn);
            }
            At("corridor", 5, 1, 0);
            At("corridor", 6, 1, 0);
            // An airlock with panels in front of its door, which is where a post used to get in the way.
            var lockUp = At("airlock", 30, 1, 0);
            foreach (var (dx, dy) in new[] { (27, 5), (33, 6), (35, 1) }) sim.LayCable(lockUp.Id, At("solar_panel", dx, dy, 0).Id);
            foreach (var b in state.Buildings.Where(b => b.Def.Id is "solar_panel" or "energy_collector" && b.X < x + 27).ToList())
                sim.LayCable(b.Id, state.Buildings.Where(o => o.Def.Id == "infirmary").MinBy(o => CableSystem.Gap(o, b))!.Id);
            foreach (var b in state.Buildings) b.BuiltSeconds = b.Def.BuildSeconds;
            state.OnBuildingsChanged();
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x + 13, y + 5), 62, 0);
            session.Select(Selection.None);
            await Shot("40-girados", 40);
            session.ToggleRoofs();
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x + 13, y + 2), 50, 0);
            await Shot("40-girados-dentro", 40);
            session.ToggleRoofs();
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x + 3, y + 6), 28, 0.5f);
            await Shot("41-postes", 40);
            session.Select(Selection.None);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x + 31, y + 4), 26, 0.5f);
            await Shot("41-postes-2", 40);

            // Four at the same solar panel, and two at the same turbine.
            var panel = At("solar_panel", 2, 15, 0);
            var turbine = At("wind_turbine", 9, 15, 0);
            (panel.BuiltSeconds, turbine.BuiltSeconds) = (10, 10);
            await SendToWork(session, [.. state.Colonists.Take(4)], panel);
            await SendToWork(session, [.. state.Colonists.Skip(4).Take(2)], turbine);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x + 6, y + 16), 24, 0.3f);
            await Shot("42-cuadrilla", 1);

            session.Hud.ToggleBuildMenu();
            session.Tools.Use(Tool.Build, _main.Config.Building("infirmary"));
            session.Tools.Rotate();
            await Move(session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(x + 6, y + 12)));
            await Shot("43-girar", 10);

            Building At(string id, int dx, int dy, int turn)
            {
                var def = _main.Config.Building(id);
                var refusal = sim.Place(def, x + dx, y + dy, 0, turn).Refusal;
                if (refusal != Refusal.None) GD.Print($"NOT {id} {dx} {dy}: {refusal}");
                return state.Buildings[^1];
            }
        }

        // The panel of the State, the helicopter with the supplies and the ten advanced buildings, on clean ground.
        async Task StateShots()
        {
            _main.NewGame(1, Difficulty.Easy, seed: 42);
            var session = _main.Session!;
            session.Intro!.Skip();
            var (sim, state) = (session.Sim, session.Sim.State);
            await Play(session, 420);
            state.StatePoints = 260;
            foreach (var id in new[] { "deep_well", "vertical_farm" }) sim.BuyBlueprint(_main.Config.Building(id));
            state.StatePoints = 187;
            session.Hud.AnnounceState(1);
            await Shot("20-aviso", 30);
            session.DismissAnnouncements();
            session.Hud.ShowState(Ui.StateTab.Milestones);
            await Shot("20-hitos", 30);
            (state.OrderSize, state.Order["spares"], state.Order["food"]) = (1, 1, 2);
            session.Hud.ShowState(Ui.StateTab.Supplies);
            await Shot("20-suministros", 30);
            session.Hud.ShowState(Ui.StateTab.Blueprints);
            await Shot("20-recetas", 30);
            session.Hud.ToggleState();
            session.Hud.ToggleBuildMenu();
            await Frames(10);
            await Click(FindButtons(session.Hud).First(b => b.Text == Text.T("CATEGORY_advanced")).GetGlobalRect().GetCenter());
            await Shot("20-menu", 30);
            session.Hud.ToggleBuildMenu();

            var grid = state.Grid;
            (state.SupplyCooldown, state.ArrivalIn) = (0, -1);
            var pad = SupplySystem.Pad(state) ?? Put(session, "landing_pad");
            session.CameraRig.LookAtPoint(World.BuildingsView.Center(pad), 30, 0.4f);
            session.Select(new(SelectionKind.Building, pad.Id));
            state.StatePoints = 100;
            GD.Print("SUPPLIES " + sim.RequestSupplies().Refusal);
            session.SetSpeed(1);
            // From farther away, to see it come in.
            state.SupplyIn = 9.5;
            session.CameraRig.LookAtPoint(World.BuildingsView.Center(pad) + new Vector3(-22, 0, 0), 62, 0.4f);
            await Seconds(1.8);
            await Shot("21-suministros-lejos", 1);
            session.CameraRig.LookAtPoint(World.BuildingsView.Center(pad), 30, 0.4f);
            await Seconds(5.4);
            await Shot("21-suministros-llegan", 1);
            await Seconds(2.6);
            await Shot("21-suministros-sueltan", 1);
            await Seconds(3.5);
            await Shot("21-suministros-en-pista", 1);
            session.Select(Selection.None);
            session.DismissAnnouncements();

            await UntilNoon();
            // A field of its own, with a road to nowhere: only to see them.
            foreach (var b in state.Buildings.Where(b => !b.Def.Mine).ToList()) if (state.Buildings.Contains(b)) state.Buildings.Remove(b);
            Array.Clear(grid.Ground);
            Array.Clear(grid.Debris);
            Array.Clear(grid.Tree);
            Array.Fill(grid.Measured, true);
            grid.Hotspots.Clear();
            foreach (var type in Enum.GetValues<ResourceType>()) if (type != ResourceType.Waste) state.Economy.SetStock(type, 100000);
            state.OnBuildingsChanged();
            Sim.World.RadiationSystem.UpdateDose(state);
            sim.Tick();
            session.Hud.Visible = false;
            var shown = new List<Building>();
            foreach (var def in _main.Config.Buildings.Where(b => b.Blueprint > 0))
            {
                state.Blueprints.Add(def.Id);
                foreach (var type in sim.CostOf(def).Keys) state.Economy.SetStock(type, 100000);
                shown.Add(Put(session, def.Id));
            }
            var before = Put(session, "housing");
            Put(session, "solar_panel");
            foreach (var type in new[] { ResourceType.Energy, ResourceType.Water, ResourceType.Food }) state.Economy.SetStock(type, 100000);
            for (var t = 0; t < 30; t++) sim.Tick();
            session.SetSpeed(1);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(state.Sector.StartX, state.Sector.StartY), 95, 0.6f);
            await Shot("22-avanzados", 60);
            foreach (var building in shown)
            {
                session.DismissAnnouncements();
                session.CameraRig.LookAtPoint(World.BuildingsView.Center(building), 6 + building.Width * 3.6f, 0.6f);
                await Shot("22-" + building.Def.Id, 30);
                if (!World.BuildingMeshes.IsRoom(building.Def)) continue;
                session.ToggleRoofs();
                await Shot($"22-{building.Def.Id}-dentro", 20);
                session.ToggleRoofs();
            }

            async Task UntilNoon()
            {
                while (Math.Abs(state.Hour - 12) > 0.15) Advance(sim, 1);
                await Play(session, 0);
            }
        }

        async Task Colony()
        {
            await UntilHour(12);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 50, 0.5f);
            await Shot("4-colonia", 90);
            session.ToggleRoofs();
            await Shot("5-interiores", 60);
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 20, 0.5f);
            session.Select(new(SelectionKind.Building, state.Buildings.First(b => b.Def.Id == "workshop").Id));
            await Shot("6-taller", 60);
            foreach (var id in new[] { "airlock", "oxygen_pump", "security_center", "laboratory", "factory", "landing_pad", "canteen", "housing", "greenhouse", "infirmary", "wind_turbine", "energy_collector" })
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
        if (state.Buildings.Where(b => b.Def.Mine).MinBy(b => state.Grid.Distance(state.Grid.Index(b.X, b.Y), state.Grid.Index(x, y))) is { } mine)
        {
            session.CameraRig.LookAtPoint(World.Space.ToWorld(mine.CenterX, mine.CenterY), 34, 0.5f);
            await Shot("8-mina", 60);
        }
        while (!state.Rain.Active) await Play(session, 5);
        session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 34, 0.9f);
        await Shot("9-lluvia", 150);
        session.Hud.ToggleObjectives();
        session.GiveAlarm(AlarmLevel.Yellow);
        await Play(session, 6);
        session.GiveAlarm(state.Alarm == AlarmLevel.Yellow ? AlarmLevel.Orange : AlarmLevel.Yellow);
        await Shot("19-alerta", 50);
        session.Hud.ToggleObjectives();
        session.Hud.AnnounceAlarm();
        await Shot("19-aviso-alerta", 20);
        session.Hud.AnnounceMissions();
        await Shot("19-aviso-misiones", 20);
        session.Hud.CloseModal();
        }

        async Task Advanced()
        {
            session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 120, 0.5f);
            await Shot("10-avanzado", 90);
            foreach (var (hour, name) in new[] { (20.0, "tarde"), (23.5, "noche"), (6.8, "amanecer") })
        {
                await UntilHour(hour);
                session.CameraRig.LookAtPoint(World.Space.ToWorld(x, y), 55, 0.5f);
                await Shot("18-" + name, 60);
        }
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
        }

        async Task UntilHour(double hour)
        {
            while (Math.Abs(session.Sim.State.Hour - hour) > 0.15) Advance(session.Sim, 1);
            await Play(session, 0);
        }

        // A few buildings put by hand: doors, corridors with every kind of turn, cables and the inside of a room.
        async Task StageShots(GameSession session)
        {
            var (sim, state) = (session.Sim, session.Sim.State);
            var grid = state.Grid;
            var (cx, cy) = (state.Sector.StartX, state.Sector.StartY + 24);
            foreach (var cell in grid.CellsWithin(grid.Index(cx, cy), 22))
                Flatten(grid, cell);
            grid.Recount();
            grid.Hotspots.RemoveAll(h => grid.Distance(h.Cell, grid.Index(cx, cy)) < 40);
            for (var t = 0; t < 60; t++) sim.Tick();
            var first = state.Buildings.Count;
            Put("canteen", -9, -3, 1);
            Put("housing", 5, -3);
            Put("airlock", -1, 4);
            for (var i = -2; i < 5; i++) Put("corridor", i, -1);
            for (var i = 0; i < 4; i++) Put("corridor", 0, i);
            for (var i = -5; i < -1; i++) Put("corridor", 2, i);
            Put("corridor", 3, -5);
            Put("corridor", 4, -5);
            Put("solar_panel", -8, 7);
            Put("wind_turbine", 9, 6);
            Put("energy_collector", 5, 6);
            Put("well", 13, 1);
            state.OnBuildingsChanged();
            for (var t = 0; t < 40; t++) sim.Tick();
            var center = World.Space.ToWorld(cx, cy);
            session.CameraRig.LookAtPoint(center, 30, 0.5f);
            await Shot("16-pasillos", 60);
            session.ToggleRoofs();
            await Shot("16-pasillos-abiertos", 40);
            session.ToggleRoofs();
            var airlock = state.Buildings.FindLast(b => b.Def.Id == "airlock")!;
            session.CameraRig.LookAtPoint(World.BuildingsView.Center(airlock), 14, 0.5f);
            session.Select(new(SelectionKind.Building, airlock.Id));
            await Shot("16-exclusa", 40);
            session.ToggleRoofs();
            await Shot("16-exclusa-abierta", 40);
            session.ToggleRoofs();
            session.Tools.Use(Tool.Build, _main.Config.Building("solar_panel"));
            session.CameraRig.LookAtPoint(center, 34, 0.2f);
            await Frames(10);
            await Move(session.CameraRig.Camera.UnprojectPosition(World.Space.ToWorld(cx - 3, cy + 11)));
            await Shot("16-cable", 30);
            session.Tools.Use(Tool.Select);
            session.Furnish(state.Buildings[first].Id);
            await Seconds(2);
            session.Tools.Hold(_main.Config.FurnitureOf("television"));
            await Move(session.CameraRig.Camera.UnprojectPosition(World.FurnitureView.PointOf(state.Buildings[first], 7, 6)));
            await Shot("16-amueblar", 30);
            session.Tools.Use(Tool.Select);
            session.Hud.ToggleObjectives();
            session.Select(new(SelectionKind.Cell, grid.Index(cx - 3, cy + 5)));
            session.CameraRig.LookAtPoint(center, 40, 0.5f);
            await Shot("16-objetivos", 40);
            session.Hud.ToggleObjectives();
            session.Select(Selection.None);
            // The rest of the game goes on without them.
            foreach (var b in state.Buildings.Skip(first).ToList()) sim.Demolish(b.Id);

            void Put(string id, int dx, int dy, int size = 0)
            {
                var def = _main.Config.Building(id);
                foreach (var type in sim.CostOf(def, size).Keys) state.Economy.SetStock(type, 1000);
                var placed = sim.Place(def, cx + dx, cy + dy, size);
                if (placed.Ok) state.Buildings[^1].BuiltSeconds = def.BuildSeconds;
                else GD.Print($"NOT PLACED {id}: {placed.Refusal}");
            }
        }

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
        string[] ids = ["housing", "well", "workshop", "depot", "scrapyard", "solar_panel", "greenhouse", "canteen", "factory", "airlock", "oxygen_pump", "security_center", "laboratory", "landing_pad", "wind_turbine", "energy_collector"];
        for (var i = 0; state.Buildings.Count < 200 && i < state.Grid.Count; i++)
            if (state.Grid.X(i) % 5 == 0 && state.Grid.Y(i) % 5 == 0 && state.Grid.Distance(i, state.Grid.Index(state.Sector.StartX, state.Sector.StartY)) < 70)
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
