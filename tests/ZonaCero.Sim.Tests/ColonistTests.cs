using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

public class ColonistTests
{
    [Fact]
    public void Supplies_last_long_enough_to_get_organised()
    {
        var sim = TestGame.New();
        sim.Run(6 * 60);
        Assert.True(sim.State.Economy.Stock(ResourceType.Water) > 5);
        Assert.True(sim.State.Economy.Stock(ResourceType.Food) > 5);
        sim.Run(10 * 60);
        Assert.Equal(0, sim.State.Economy.Stock(ResourceType.Water), 3);
        Assert.True(sim.State.Economy.Stock(ResourceType.Food) < 1);
    }

    [Fact]
    public void Doing_nothing_ends_in_defeat_but_not_right_away()
    {
        var sim = TestGame.New();
        sim.Run(9 * 60);
        Assert.Equal(10, sim.State.Colonists.Count);
        sim.Run(25 * 60);
        Assert.True(sim.State.GameOver);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.GameLost);
    }

    [Fact]
    public void Shifts_in_a_dangerous_area_are_cut_short_and_do_not_kill()
    {
        var sim = TestGame.New();
        var grid = sim.State.Grid;
        Array.Fill(grid.Measured, true);
        foreach (var c in sim.State.Colonists) c.Role = Role.Decontaminator;
        // Dangerous everywhere except around the camp.
        for (var cell = 0; cell < grid.Count; cell++)
            grid.Ground[cell] = grid.Distance(cell, sim.StartCell()) < 9 ? 0 : 30;
        sim.MarkForCleaning(0, 0, grid.Width - 1, grid.Height - 1, true);
        var rested = false;
        for (var i = 0; i < 8 * 60; i++)
        {
            sim.State.Economy.SetStock(ResourceType.Waste, 0); // Otherwise they stop when the stores fill up.
            sim.Run(1);
            rested |= sim.State.Colonists.Any(c => c.OutOfOxygen && c.Job == JobType.Rest);
        }
        Assert.True(rested);
        Assert.Equal(10, sim.State.Colonists.Count);
        // It leaves a mark that grows shift after shift.
        Assert.InRange(sim.State.Colonists.Max(c => c.Radiation), 0.15, 1);
    }

    [Fact]
    public void They_build_what_is_placed_and_the_right_specialist_works_in_it()
    {
        var sim = TestGame.Clean();
        sim.Place(TestGame.Config.Building("greenhouse"), sim.State.Sector.StartX + 3, sim.State.Sector.StartY + 1);
        sim.Run(80);
        var greenhouse = sim.State.Buildings[^1];
        Assert.True(greenhouse.Completed);
        Assert.Equal(BuildingStatus.Working, greenhouse.Status);
        Assert.Equal(Role.Botanist, Assert.Single(sim.State.Colonists, c => c.Job == JobType.Operate).Role);
    }

    [Fact]
    public void Technicians_obey_the_priorities()
    {
        var sim = TestGame.Clean();
        sim.SetPriority(JobType.Operate, 0);
        var yard = sim.Finished("scrapyard", 3, 1);
        sim.State.Economy.SetStock(ResourceType.Scrap, 0);
        sim.Run(20);
        Assert.Equal(BuildingStatus.NoWorkers, yard.Status);
        sim.SetPriority(JobType.Operate, 1);
        sim.Run(20);
        Assert.Equal(BuildingStatus.Working, yard.Status);
    }

    [Fact]
    public void Only_decontaminators_clean_and_only_what_is_marked()
    {
        var sim = TestGame.New();
        var grid = sim.State.Grid;
        int marked = sim.StartCell(7), other = sim.StartCell(-7);
        grid.Ground[marked] = grid.Ground[other] = 8;
        sim.MarkForCleaning(grid.X(marked), grid.Y(marked), grid.X(marked), grid.Y(marked), true);
        sim.Run(3);
        Assert.All(sim.State.Colonists.Where(c => c.Job == JobType.Clean), c => Assert.Equal(Role.Decontaminator, c.Role));
        Assert.Contains(sim.State.Colonists, c => c.Job == JobType.Clean);
        sim.Run(27);
        Assert.True(grid.Reclaimed[marked]);
        Assert.False(grid.Marked[marked]);
        Assert.True(grid.Ground[other] > 7);
    }

    [Fact]
    public void Everyone_ends_up_sleeping()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Water, 1e6);
        sim.State.Economy.SetStock(ResourceType.Food, 1e6);
        var c = sim.State.Colonists[0];
        c.Rest = 0.16;
        sim.Run(30);
        Assert.True(c is { Tired: true, Job: JobType.Rest });
        sim.Run(80);
        Assert.False(c.Tired);
    }
}
