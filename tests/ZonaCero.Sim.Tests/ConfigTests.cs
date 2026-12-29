using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Tests;

public class ConfigTests
{
    [Fact]
    public void A_typo_in_a_data_file_is_rejected()
    {
        var error = Assert.Throws<InvalidDataException>(() => GameConfigLoader.Load(name =>
            name == "buildings.json" ? TestGame.ReadData(name).Replace("\"beds\"", "\"bedz\"") : TestGame.ReadData(name)));
        Assert.Contains("buildings.json", error.Message);
    }

    [Fact]
    public void Growth_outside_the_agreed_range_is_rejected()
    {
        var error = Assert.Throws<InvalidDataException>(() => GameConfigLoader.Load(name =>
            name == "buildings.json" ? TestGame.ReadData(name).Replace("\"costGrowth\": 1.16", "\"costGrowth\": 1.5") : TestGame.ReadData(name)));
        Assert.Contains("workshop", error.Message);
    }

    [Fact]
    public void The_shelter_comes_first_because_connections_start_there() =>
        Assert.All(TestGame.Config.Sectors, s => Assert.Equal("shelter", s.StartBuildings[0].Id));

    [Fact]
    public void Starting_ground_is_habitable_but_surrounded_by_contamination()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = TestGame.New(seed);
            var grid = sim.State.Grid;
            Assert.All(grid.CellsWithin(sim.StartCell(), 2), c => Assert.True(grid.Dose[c] < 2));
            Assert.InRange(grid.ReclaimedPercent, 0.5, 3);
            Assert.InRange(grid.Ground.Average(), 8, 20);
        }
    }
}
