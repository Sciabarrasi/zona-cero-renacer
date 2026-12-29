using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Tests;

/// <summary>Shortcuts to set up games with the real data.</summary>
internal static class TestGame
{
    public static readonly GameConfig Config = GameConfigLoader.Load(ReadData);

    public static string ReadData(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "data", name));

    public static Simulation New(ulong seed = 42) => Simulation.NewGame(Config, seed);

    /// <summary>A map without contamination, sources or debris, fully measured and with resources to spare.</summary>
    public static Simulation Clean(ulong seed = 42)
    {
        var sim = New(seed);
        var grid = sim.State.Grid;
        Array.Clear(grid.Ground);
        Array.Clear(grid.Debris);
        Array.Fill(grid.Measured, true);
        grid.Hotspots.Clear();
        World.RadiationSystem.UpdateDose(sim.State);
        sim.State.Economy.SetStock(ResourceType.Scrap, 5000);
        sim.State.Economy.SetStock(ResourceType.Materials, 5000);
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

    public static int StartCell(this Simulation sim, int dx = 0, int dy = 0) =>
        sim.State.Grid.Index(sim.State.Sector.StartX + dx, sim.State.Sector.StartY + dy);
}
