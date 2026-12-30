namespace ZonaCero.Sim.Tests;

public class PlacementTests
{
    private static CommandResult Check(Simulation sim, string id, int dx, int dy) =>
        sim.CanPlace(TestGame.Config.Building(id), sim.State.Sector.StartX + dx, sim.State.Sector.StartY + dy);

    [Fact]
    public void Every_refusal_says_why()
    {
        var sim = TestGame.Clean();
        var grid = sim.State.Grid;
        Assert.Equal(Refusal.None, Check(sim, "well", 5, 0).Refusal);
        Assert.Equal(Refusal.Occupied, Check(sim, "well", 0, 0).Refusal);
        Assert.Equal(Refusal.OutOfMap, Check(sim, "well", 61, 0).Refusal);

        grid.Measured[sim.StartCell(5)] = false;
        Assert.Equal(Refusal.NotMeasured, Check(sim, "well", 5, 0).Refusal);
        grid.Measured[sim.StartCell(5)] = true;

        grid.Debris[sim.StartCell(6, 1)] = true;
        Assert.Equal(Refusal.Debris, Check(sim, "well", 5, 0).Refusal);
        grid.Debris[sim.StartCell(6, 1)] = false;

        grid.Rock[sim.StartCell(6, 1)] = true;
        Assert.Equal(Refusal.Rock, Check(sim, "well", 5, 0).Refusal);
        grid.Rock[sim.StartCell(6, 1)] = false;

        sim.State.Economy.SetStock(ResourceType.Zirconium, 0);
        var poor = Check(sim, "well", 5, 0);
        Assert.Equal((Refusal.MissingResource, ResourceType.Zirconium), (poor.Refusal, poor.Missing));
    }

    [Theory]
    [InlineData(1, true, true, true)]
    [InlineData(5, false, true, true)]
    [InlineData(20, false, false, true)]
    [InlineData(60, false, false, false)]
    public void Radiation_limits_what_can_be_built(double dose, bool housing, bool well, bool corridor)
    {
        var sim = TestGame.Clean();
        foreach (var cell in sim.State.Grid.CellsWithin(sim.StartCell(8), 6)) sim.State.Grid.Ground[cell] = dose;
        World.RadiationSystem.UpdateDose(sim.State);
        Assert.Equal(housing, Check(sim, "housing", 8, 0).Ok);
        Assert.Equal(well, Check(sim, "well", 8, 0).Ok);
        Assert.Equal(corridor, Check(sim, "corridor", 8, 0).Ok);
    }

    [Fact]
    public void Nothing_can_be_marked_before_measuring_it()
    {
        var sim = TestGame.New();
        int x = sim.State.Sector.StartX + 16, y = sim.State.Sector.StartY, cell = sim.StartCell(16);
        sim.State.Grid.Ground[cell] = 5;
        Assert.Equal(0, sim.MarkForCleaning(x, y, x, y, true));
        sim.State.Grid.Measured[cell] = true;
        Assert.Equal(1, sim.MarkForCleaning(x, y, x, y, true));
    }
}
