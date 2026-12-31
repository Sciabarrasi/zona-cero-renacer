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
            name == "buildings.json" ? TestGame.ReadData(name).Replace("\"costGrowth\": 1.12", "\"costGrowth\": 1.5") : TestGame.ReadData(name)));
        Assert.Contains("factory", error.Message);
    }

    [Fact]
    public void Starting_ground_has_to_be_cleaned_but_does_not_hurt_at_once()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = Simulation.NewGame(TestGame.Config, seed, Difficulty.Easy);
            var grid = sim.State.Grid;
            var around = grid.CellsWithin(sim.StartCell(), 5).ToList();
            Assert.True(around.Count(c => grid.Dose[c] >= 2) > around.Count / 2);
            Assert.All(around, c => Assert.True(grid.Dose[c] < 8));
            Assert.InRange(grid.ReclaimedPercent, 0, 1);
            Assert.InRange(Enumerable.Range(0, grid.Count).Where(c => !grid.Rock[c]).Average(c => grid.Ground[c]), 9, 22);
        }
    }
}
