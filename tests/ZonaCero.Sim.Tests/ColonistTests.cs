using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

public class ColonistTests
{
    [Fact]
    public void Supplies_last_about_ten_minutes()
    {
        var sim = TestGame.New();
        sim.Run(9 * 60);
        Assert.True(sim.State.Economy.Stock(ResourceType.Water) > 0);
        Assert.True(sim.State.Economy.Stock(ResourceType.Food) > 0);
        sim.Run(2 * 60);
        Assert.Equal(0, sim.State.Economy.Stock(ResourceType.Water), 3);
        Assert.Equal(0, sim.State.Economy.Stock(ResourceType.Food), 3);
    }

    [Fact]
    public void Doing_nothing_ends_in_defeat_but_not_right_away()
    {
        var sim = TestGame.New();
        sim.Run(13 * 60);
        Assert.Equal(5, sim.State.Colonists.Count);
        sim.Run(12 * 60);
        Assert.True(sim.State.GameOver);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.GameLost);
    }

    [Fact]
    public void Dose_accumulates_outside_and_goes_down_in_a_safe_place()
    {
        var sim = TestGame.Clean();
        var c = sim.State.Colonists[0];
        c.Dose = 50;
        sim.Run(60);
        Assert.Equal(45, c.Dose, 0);

        Array.Fill(sim.State.Grid.Ground, 30);
        c.Dose = 0;
        (c.X, c.Y) = (5, 5);
        sim.Run(5);
        Assert.InRange(c.Dose, 2.5, 5);
    }

    [Fact]
    public void Radiation_lowers_performance()
    {
        var sim = TestGame.Clean();
        var c = sim.State.Colonists[0];
        Assert.Equal(1, ColonistSystem.Efficiency(sim.State, c), 6);
        c.Dose = 350;
        Assert.Equal(0.5, ColonistSystem.Efficiency(sim.State, c), 6);
        c.Dose = 599;
        Assert.Equal(0.4, ColonistSystem.Efficiency(sim.State, c), 6);
    }

    [Fact]
    public void Shifts_in_a_dangerous_area_are_cut_short_and_do_not_kill()
    {
        var sim = TestGame.New();
        var grid = sim.State.Grid;
        Array.Fill(grid.Measured, true);
        // Dangerous everywhere except around the camp.
        for (var cell = 0; cell < grid.Count; cell++)
            grid.Ground[cell] = grid.Distance(cell, sim.StartCell()) < 4 ? 0 : 30;
        sim.MarkForCleaning(0, 0, grid.Width - 1, grid.Height - 1, true);
        var rested = false;
        for (var i = 0; i < 8 * 60; i++)
        {
            sim.State.Economy.SetStock(ResourceType.Waste, 0); // Otherwise they stop when the stores fill up.
            sim.Run(1);
            rested |= sim.State.Colonists.Any(c => c.ShiftOver && c.Job == JobType.Rest);
        }
        Assert.True(rested);
        Assert.Equal(5, sim.State.Colonists.Count);
        // It is a health problem, which rest contains, and not a death sentence.
        Assert.InRange(sim.State.Colonists.Max(c => c.Dose), 100, 400);
    }

    [Fact]
    public void Too_much_dose_kills()
    {
        var sim = TestGame.Clean();
        sim.State.Colonists[0].Dose = 700;
        sim.Tick();
        Assert.Equal(4, sim.State.Colonists.Count);
        Assert.Equal("radiation", sim.DrainEvents().Single(e => e.Type == SimEventType.ColonistDied).Detail);
    }

    [Fact]
    public void They_build_what_is_placed_and_then_work_in_it()
    {
        var sim = TestGame.Clean();
        sim.Place(TestGame.Config.Building("well"), sim.State.Sector.StartX + 2, sim.State.Sector.StartY + 1);
        sim.Run(60);
        var well = sim.State.Buildings[^1];
        Assert.True(well.Completed);
        Assert.Equal(BuildingStatus.Working, well.Status);
        Assert.Single(sim.State.Colonists, c => c.Job == JobType.Operate);
    }

    [Fact]
    public void They_obey_the_priorities()
    {
        var sim = TestGame.Clean();
        sim.SetPriority(JobType.Operate, 0);
        var well = sim.Finished("well", 2, 1);
        sim.Run(20);
        Assert.Equal(BuildingStatus.NoWorkers, well.Status);
        sim.SetPriority(JobType.Operate, 1);
        sim.Run(20);
        Assert.Equal(BuildingStatus.Working, well.Status);
    }

    [Fact]
    public void They_clean_only_what_is_marked()
    {
        var sim = TestGame.New();
        var grid = sim.State.Grid;
        int marked = sim.StartCell(5), other = sim.StartCell(-5);
        grid.Ground[marked] = grid.Ground[other] = 8;
        sim.MarkForCleaning(grid.X(marked), grid.Y(marked), grid.X(marked), grid.Y(marked), true);
        sim.Run(30);
        Assert.True(grid.Reclaimed[marked]);
        Assert.False(grid.Marked[marked]);
        Assert.True(grid.Ground[other] > 7);
    }

    [Fact]
    public void A_group_arrives_once_there_are_beds_and_supplies()
    {
        var sim = TestGame.Clean();
        sim.Run(60);
        Assert.Equal(ArrivalBlocker.Beds, ArrivalSystem.Blocker(sim.State));
        Assert.Equal(5, sim.State.Colonists.Count);
        sim.Finished("housing", 3, 1);
        sim.Run(50);
        Assert.Equal(8, sim.State.Colonists.Count);
        // One bed left: the next group is limited to it, after the cooldown.
        sim.Run(100);
        Assert.Equal(8, sim.State.Colonists.Count);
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

    [Fact]
    public void Groups_wait_until_there_is_a_reserve_for_everyone()
    {
        var sim = TestGame.Clean();
        sim.Finished("housing", 2, 1);
        sim.State.Economy.SetStock(ResourceType.Food, 40);
        var needed = ArrivalSystem.Reserve(sim.State, ResourceType.Water);

        sim.State.Economy.SetStock(ResourceType.Water, needed - 1);
        Assert.Equal(ArrivalBlocker.Water, ArrivalSystem.Blocker(sim.State));
        sim.State.Economy.SetStock(ResourceType.Water, needed);
        Assert.Equal(ArrivalBlocker.None, ArrivalSystem.Blocker(sim.State));

        ArrivalSystem.AddColonist(sim.State, 5, 5);
        Assert.True(ArrivalSystem.Reserve(sim.State, ResourceType.Water) >= needed);
    }
}
