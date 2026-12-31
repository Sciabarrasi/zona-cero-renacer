using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>The dumps that nobody knew about: found by measuring, dug up into a shielded container and taken to the waste store.</summary>
public class DrumTests
{
    private static Drum Bury(Simulation sim, int dx, int dy)
    {
        var drum = new Drum { Cell = sim.StartCell(dx, dy), Strength = 7 };
        sim.State.Grid.Tree[drum.Cell] = false;
        sim.State.Grid.Bury(drum);
        RadiationSystem.UpdateDose(sim.State);
        return drum;
    }

    [Fact]
    public void A_dump_is_announced_when_a_dosimetrist_measures_it()
    {
        var sim = TestGame.Clean();
        var drum = Bury(sim, 10, 8);
        var grid = sim.State.Grid;
        foreach (var cell in grid.CellsWithin(drum.Cell, 4)) grid.Measured[cell] = false;
        grid.Recount();
        // Nothing gives it away before that.
        Assert.Equal(Refusal.NotMeasured, sim.CanPlace(sim.State.Config.Building("well"), grid.X(drum.Cell) - 1, grid.Y(drum.Cell) - 1).Refusal);
        sim.OrderSurvey(grid.X(drum.Cell) - 4, grid.Y(drum.Cell) - 4, grid.X(drum.Cell) + 4, grid.Y(drum.Cell) + 4, true);
        var found = 0;
        for (var i = 0; i < 90; i++)
        {
            sim.Run(1);
            found += sim.DrainEvents().Count(e => e.Type == SimEventType.DumpFound);
        }
        Assert.Equal(1, found);
        Assert.Equal(Refusal.Drum, sim.CanPlace(sim.State.Config.Building("well"), grid.X(drum.Cell) - 1, grid.Y(drum.Cell) - 1).Refusal);
        Assert.Contains(RadiationSystem.Explain(sim.State, drum.Cell).Items, i => i.Source == DoseSource.Drum);
    }

    [Fact]
    public void A_drum_needs_a_container_and_ends_in_the_waste_store()
    {
        var sim = TestGame.Clean();
        var drum = Bury(sim, 9, 7);
        var (grid, economy) = (sim.State.Grid, sim.State.Economy);
        sim.Finished("waste_store", 4, 6);
        economy.SetStock(ResourceType.Container, 0);
        economy.SetStock(ResourceType.Waste, 0);
        var dose = grid.Dose[drum.Cell];
        sim.MarkForCleaning(grid.X(drum.Cell), grid.Y(drum.Cell), grid.X(drum.Cell), grid.Y(drum.Cell), true);
        sim.Run(40);
        Assert.Contains(drum, grid.Drums);
        Assert.Contains(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.NoContainers);

        economy.SetStock(ResourceType.Container, 1);
        var carried = false;
        for (var i = 0; i < 120 && economy.Stock(ResourceType.Waste) < 1; i++)
        {
            sim.Run(1);
            carried |= sim.State.Colonists.Any(c => c is { HasDrum: true, Role: Role.Decontaminator });
        }
        Assert.True(carried);
        Assert.Empty(grid.Drums);
        Assert.False(grid.Marked[drum.Cell]);
        Assert.Equal(1, sim.State.Stats.DrumsRemoved);
        Assert.Equal(0, economy.Stock(ResourceType.Container), 6);
        Assert.InRange(economy.Stock(ResourceType.Waste), sim.State.Config.Balance.Drums.Waste * 0.9, sim.State.Config.Balance.Drums.Waste + 1);
        sim.Run(1);
        Assert.True(grid.Dose[drum.Cell] < dose - 5);
        Assert.Equal(Refusal.None, sim.CanPlace(sim.State.Config.Building("well"), grid.X(drum.Cell) - 1, grid.Y(drum.Cell) - 1).Refusal);
    }

    [Fact]
    public void Rain_spreads_what_is_still_buried()
    {
        double GroundAfterRain(bool buried)
        {
            var sim = TestGame.Clean();
            var cell = buried ? Bury(sim, 30, 20).Cell : sim.StartCell(30, 20);
            sim.State.Rain.NextIn = 0.1;
            sim.Run(60);
            return sim.State.Grid.Ground[cell];
        }

        Assert.True(GroundAfterRain(true) > GroundAfterRain(false) + 0.2);
    }

    [Fact]
    public void A_factory_makes_the_containers()
    {
        var sim = TestGame.Clean();
        var factory = sim.Finished("factory", 6, 4);
        foreach (var piece in factory.Furniture.ToList()) sim.RemoveFurniture(factory.Id, piece.Id);
        sim.Furnished(factory, "container_press");
        var before = sim.State.Economy.Stock(ResourceType.Container);
        for (var i = 0; i < 12; i++)
        {
            sim.State.Economy.SetStock(ResourceType.Energy, 100);
            sim.Run(10);
        }
        Assert.True(sim.State.Economy.Stock(ResourceType.Container) > before + 0.5);
    }
}
