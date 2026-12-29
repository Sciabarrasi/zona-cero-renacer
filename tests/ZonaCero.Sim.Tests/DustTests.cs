using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

public class DustTests
{
    private static double Total(WorldGrid g) => g.Ground.Sum() + g.Dust.Sum();

    [Fact]
    public void Wind_moves_contamination_without_creating_or_destroying_it()
    {
        var sim = TestGame.New();
        var before = Total(sim.State.Grid);
        var lost = 0.0;
        for (var i = 0; i < 600; i++)
        {
            sim.State.Wind.Step(sim.State.Config.Balance.Wind, sim.State.Rng, 1);
            lost += DustSystem.Step(sim.State, 1);
        }
        Assert.True(lost > 0);
        Assert.Equal(before, Total(sim.State.Grid) + lost, 6);
    }

    [Fact]
    public void Dust_falls_downwind()
    {
        var sim = TestGame.Clean();
        var grid = sim.State.Grid;
        var origin = sim.StartCell(0, -12);
        grid.Ground[origin] = 1000;
        sim.State.Wind.Angle = 0;
        sim.State.Wind.Speed = 1;
        for (var i = 0; i < 60; i++) DustSystem.Step(sim.State, 1);

        Assert.True(grid.Ground[origin + 3] > 0.01);
        Assert.Equal(0, grid.Ground[origin - 3]);
    }

    [Fact]
    public void Plants_hold_the_dust_down()
    {
        static double Lifted(bool pines)
        {
            var sim = TestGame.Clean();
            if (pines) sim.Finished("pine", 0, -12);
            var origin = sim.StartCell(0, -12);
            sim.State.Grid.Ground[origin] = 1000;
            sim.State.Wind.Speed = 1;
            for (var i = 0; i < 60; i++) DustSystem.Step(sim.State, 1);
            return 1000 - sim.State.Grid.Ground[origin];
        }

        Assert.True(Lifted(pines: true) < Lifted(pines: false) * 0.4);
    }

    [Fact]
    public void Clean_ground_next_to_dirty_ground_stays_usable_for_a_good_while()
    {
        // Without storms, dust must be background pressure and not undo the player's work in minutes.
        var sim = TestGame.New();
        var cells = sim.State.Grid.CellsWithin(sim.StartCell(), 7).ToList();
        foreach (var cell in cells) Decontamination.Clean(sim.State, cell, 1000, false);
        for (var i = 0; i < 20 * 60; i++)
        {
            sim.State.Wind.Step(sim.State.Config.Balance.Wind, sim.State.Rng, 1);
            DustSystem.Step(sim.State, 1);
            TerrainSystem.Step(sim.State, 1);
        }
        Assert.All(cells, c => Assert.True(sim.State.Grid.Reclaimed[c]));
        Assert.Contains(cells, c => sim.State.Grid.Ground[c] > 0.001);
    }

    [Fact]
    public void Clean_ground_turns_green_and_dirty_ground_withers()
    {
        var sim = TestGame.Clean();
        int green = sim.StartCell(8), dirty = sim.StartCell(12);
        sim.State.Grid.Vegetation[dirty] = 1;
        sim.State.Grid.Ground[dirty] = 20;
        for (var i = 0; i < 160; i++) TerrainSystem.Step(sim.State, 1);
        Assert.Equal(1, sim.State.Grid.Vegetation[green]);
        Assert.Equal(0, sim.State.Grid.Vegetation[dirty]);
    }
}
