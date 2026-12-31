using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Tests;

/// <summary>Shortcuts to set up games with the real data.</summary>
internal static class TestGame
{
    public static readonly GameConfig Config = GameConfigLoader.Load(ReadData);

    /// <summary>
    /// With a shelter and a generator already standing on clean ground, as in the games from before 0.4: most tests need a
    /// colony that works, not its first minutes.
    /// </summary>
    public static readonly GameConfig Settled = GameConfigLoader.Load(name => name != "sectors.json" ? ReadData(name) : ReadData(name)
        .Replace("\"safeRadius\": 0", "\"safeRadius\": 9").Replace("\"initialMeasuredRadius\": 10", "\"initialMeasuredRadius\": 13")
        .Replace("{ \"id\": \"supply_crate\"", "{ \"id\": \"shelter\", \"dx\": -2, \"dy\": -2 }, { \"id\": \"generator\", \"dx\": 3, \"dy\": -1 }, { \"id\": \"supply_crate\""));

    public static string ReadData(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", name));

    /// <summary>A settled colony, with the supplies already unpacked and the crate out of the way.</summary>
    public static Simulation New(ulong seed = 42)
    {
        var sim = Simulation.NewGame(Settled, seed, Difficulty.Easy);
        var crate = sim.State.Buildings.Single(b => b.Def.Crate);
        sim.OpenCrate(crate.Id);
        sim.State.Buildings.Remove(crate);
        sim.State.OnBuildingsChanged();
        sim.DrainEvents();
        return sim;
    }

    /// <summary>A map without contamination, sources or debris, fully measured and with resources to spare.</summary>
    public static Simulation Clean(ulong seed = 42)
    {
        var sim = New(seed);
        var grid = sim.State.Grid;
        Array.Clear(grid.Ground);
        Array.Clear(grid.Debris);
        Array.Clear(grid.Rock);
        Array.Clear(grid.Water);
        foreach (var drum in grid.Drums.ToList()) grid.Unearth(drum);
        Array.Fill(grid.Measured, true);
        grid.Recount();
        // Nothing falls from the sky unless the test wants it to.
        sim.State.Rain.NextIn = 1e9;
        sim.State.Raid.NextIn = 1e9;
        grid.Hotspots.Clear();
        World.RadiationSystem.UpdateDose(sim.State);
        sim.State.Economy.SetStock(ResourceType.Scrap, 5000);
        sim.State.Economy.SetStock(ResourceType.Zirconium, 5000);
        sim.State.Economy.SetStock(ResourceType.Mycelium, 5000);
        return sim;
    }

    public static void Run(this Simulation sim, double seconds)
    {
        for (var i = 0; i < seconds * sim.State.Config.Balance.TicksPerSecond; i++) sim.Tick();
    }

    /// <summary>Places a building and finishes it on the spot.</summary>
    public static Building Finished(this Simulation sim, string id, int dx, int dy)
    {
        var sector = sim.State.Sector;
        var result = sim.Place(sim.State.Config.Building(id), sector.StartX + dx, sector.StartY + dy);
        Assert.Equal(Refusal.None, result.Refusal);
        var building = sim.State.Buildings[^1];
        building.BuiltSeconds = building.Def.BuildSeconds;
        sim.State.OnBuildingsChanged();
        return building;
    }

    /// <summary>Raises a small mountain, nine cells across, on one of the four sides of the camp.</summary>
    /// <returns>Its middle cell.</returns>
    public static (int X, int Y) Mountain(this Simulation sim, int side = 0)
    {
        var (dx, dy) = new[] { (26, 0), (-26, 0), (0, -26), (0, 26) }[side];
        var (x, y, grid) = (sim.State.Sector.StartX + dx, sim.State.Sector.StartY + dy, sim.State.Grid);
        for (var cy = y - 4; cy <= y + 4; cy++)
            for (var cx = x - 4; cx <= x + 4; cx++) (grid.Rock[grid.Index(cx, cy)], grid.Tree[grid.Index(cx, cy)]) = (true, false);
        grid.Recount();
        return (x, y);
    }

    /// <summary>A finished miners' post, as close as possible to the camp.</summary>
    public static Building WithPost(this Simulation sim)
    {
        var (def, grid) = (sim.State.Config.Building("miner_post"), sim.State.Grid);
        foreach (var cell in Enumerable.Range(0, grid.Count).OrderBy(c => grid.Distance(c, sim.StartCell())))
        {
            if (!sim.Place(def, grid.X(cell), grid.Y(cell)).Ok) continue;
            var post = sim.State.Buildings[^1];
            post.BuiltSeconds = def.BuildSeconds;
            sim.State.OnBuildingsChanged();
            return post;
        }
        throw new InvalidOperationException("There is no room for a post.");
    }

    /// <summary>An open mine in a mountain of its own, with its post.</summary>
    public static Building WithMine(this Simulation sim, int side = 0)
    {
        sim.Mountain(side);
        var mine = MiningSystem.MineOf(sim.State, sim.WithPost())!;
        mine.BuiltSeconds = mine.Def.BuildSeconds;
        return mine;
    }

    /// <summary>Places a piece wherever it fits.</summary>
    public static Furniture Furnished(this Simulation sim, Building building, string id)
    {
        var def = sim.State.Config.FurnitureOf(id);
        var (x, y, turn) = Interior.FindSpot(building, def)!.Value;
        Assert.Equal(Refusal.None, sim.Furnish(building.Id, def, x, y, turn).Refusal);
        return building.Furniture[^1];
    }

    /// <summary>Jumps to an hour of the first day, or of the second one when it is before eight.</summary>
    public static void AtHour(this Simulation sim, double hour) => sim.State.Tick =
        (long)Math.Round((hour - 8 + (hour < 8 ? 24 : 0)) * sim.State.Config.Balance.HourSeconds * sim.State.Config.Balance.TicksPerSecond);

    /// <summary>Puts someone in bed in the shelter or anywhere else, without waiting for them to walk.</summary>
    public static void PlaceAt(this Simulation sim, Colonist c, int dx, int dy)
    {
        (c.X, c.Y) = (sim.State.Sector.StartX + dx, sim.State.Sector.StartY + dy);
        (c.Job, c.Path, c.PathStep) = (JobType.None, [], 0);
    }

    public static Colonist Of(this Simulation sim, Role role) => sim.State.Colonists.First(c => c.Role == role);

    public static int StartCell(this Simulation sim, int dx = 0, int dy = 0) =>
        sim.State.Grid.Index(sim.State.Sector.StartX + dx, sim.State.Sector.StartY + dy);
}
