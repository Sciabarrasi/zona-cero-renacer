using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Saving;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Miners' posts, the mines that they open in the mountains and the ore that comes out of them, one unit after another.</summary>
public class MiningTests
{
    private static CommandResult Try(Simulation sim, int x, int y) => sim.CanPlace(sim.State.Config.Building("miner_post"), x, y);

    [Fact]
    public void A_post_goes_only_a_few_cells_away_from_a_mountain()
    {
        var sim = TestGame.Clean();
        Assert.Equal(Refusal.NoMountainNear, Try(sim, sim.State.Sector.StartX + 6, sim.State.Sector.StartY).Refusal);
        // Its rock goes from x - 4 to x + 4, and a post is 3 x 2 cells.
        var (x, y) = sim.Mountain();
        Assert.Equal(Refusal.None, Try(sim, x - 4 - 3 - 4, y).Refusal);
        Assert.Equal(Refusal.NoMountainNear, Try(sim, x - 4 - 3 - 5, y).Refusal);
        Assert.Equal(Refusal.Rock, Try(sim, x - 5, y).Refusal);
    }

    [Fact]
    public void The_post_chooses_a_stretch_of_mountain_that_looks_at_it()
    {
        var sim = TestGame.Clean();
        var (x, y) = sim.Mountain();
        sim.Place(sim.State.Config.Building("miner_post"), x - 9, y);
        var (post, mine) = (sim.State.Buildings[^1], sim.State.Buildings.Single(b => b.Def.Mine));
        Assert.Same(mine, MiningSystem.MineOf(sim.State, post));
        Assert.Same(post, MiningSystem.PostOf(sim.State, mine));
        // On the west side, with its mouth to the west.
        Assert.Equal((x - 4, 1), (mine.X, mine.Turn));
        Assert.InRange(mine.Y, y - 2, y + 1);
        // Still a mountain: nobody has touched it.
        Assert.True(MiningSystem.IsClosed(sim.State, mine));
        sim.Demolish(post.Id);
        Assert.DoesNotContain(sim.State.Buildings, b => b.Def.Mine || b.Def.MinerPost);
        Assert.Equal(81, sim.State.Grid.Rock.Count(r => r));
    }

    [Fact]
    public void Two_mines_do_not_go_side_by_side()
    {
        var sim = TestGame.Clean();
        var (x, y) = sim.Mountain();
        sim.Place(sim.State.Config.Building("miner_post"), x - 9, y);
        Assert.Equal(Refusal.MineTooClose, Try(sim, x - 9, y + 3).Refusal);
        // Another mountain has room for its own.
        sim.WithMine(1);
        Assert.Equal(2, sim.State.CountOf("miner_post"));
        Assert.Equal(2, sim.State.CountOf("mine"));
        Assert.Equal(1, sim.State.MinesOpened);
    }

    [Fact]
    public void The_post_comes_first_then_the_miners_open_the_entrance_and_then_the_ore()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Ore, 0);
        sim.Finished("workshop", 3, 1);
        Assert.Contains(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.NoMinerPost);
        sim.Mountain();
        var post = sim.WithPost();
        Assert.DoesNotContain(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.NoMinerPost);
        var mine = MiningSystem.MineOf(sim.State, post)!;
        // The rock gives way as soon as the post stands, and the inside counts as clean ground.
        Assert.False(MiningSystem.IsClosed(sim.State, mine));
        Assert.Equal(72, sim.State.Grid.Rock.Count(r => r));
        Assert.Equal(sim.State.Grid.Count - 72, sim.State.Grid.OpenCount);
        sim.Run(1);
        Assert.Equal(BuildingStatus.OpeningMine, mine.Status);
        Assert.Equal(0, sim.State.MinesOpened);
        while (!mine.Completed && sim.State.Seconds < 400)
        {
            sim.Tick();
            Assert.All(sim.State.Colonists.Where(c => c.Job == JobType.Build && c.Target == mine.Id), c => Assert.Equal(Role.Miner, c.Role));
            Assert.DoesNotContain(sim.State.Colonists, c => c.Job == JobType.Mine);
        }
        Assert.True(mine.Completed);
        Assert.Equal(1, sim.State.MinesOpened);
        sim.Run(120);
        Assert.True(sim.State.Stats.OreDelivered > 0);
    }

    [Fact]
    public void A_vein_has_as_much_ore_as_mountain_around_it()
    {
        var sim = TestGame.Clean();
        var small = sim.WithMine();
        var config = sim.State.Config.Balance.Mining;
        Assert.Equal(small.OreTotal, small.OreLeft);
        Assert.InRange(small.OreTotal, config.MinOre, 81 * config.OrePerCell);
        // Twice the rock, more ore.
        var (x, y) = sim.Mountain(3);
        for (var dy = -4; dy <= 4; dy++)
            for (var dx = 5; dx <= 9; dx++) sim.State.Grid.Rock[sim.State.Grid.Index(x + dx, y + dy)] = true;
        sim.State.Grid.Recount();
        Assert.True(MiningSystem.OreAround(sim.State, sim.State.Grid.Index(x + 3, y)) > small.OreTotal);
    }

    [Fact]
    public void A_mine_warns_before_it_runs_out_closes_and_gives_its_post_back()
    {
        var sim = TestGame.Clean();
        var mine = sim.WithMine();
        var post = MiningSystem.PostOf(sim.State, mine)!;
        mine.OreLeft = mine.OreTotal * 0.15;
        sim.Run(1);
        Assert.Contains(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.MineRunningOut);
        mine.OreLeft = 3;
        sim.DrainEvents();
        var exhausted = 0;
        for (var i = 0; i < 200 && mine.OreLeft > 0; i++)
        {
            sim.Run(1);
            exhausted += sim.DrainEvents().Count(e => e.Type == SimEventType.MineExhausted);
        }
        sim.Run(40);
        Assert.Equal(1, exhausted);
        Assert.Equal(BuildingStatus.Exhausted, mine.Status);
        // What they had already dug gets to the workshop, and not one more.
        Assert.Equal(3, sim.State.Stats.OreDelivered, 6);
        Assert.DoesNotContain(sim.State.Colonists, c => c.Job == JobType.Mine);
        Assert.Contains(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.MineExhausted);

        var scrap = sim.State.Economy.Stock(ResourceType.Scrap);
        sim.State.Economy.SetStock(ResourceType.Scrap, 0);
        Assert.True(sim.Demolish(post.Id).Ok);
        Assert.Equal(sim.State.Config.Building("miner_post").Cost[ResourceType.Scrap], sim.State.Economy.Stock(ResourceType.Scrap), 6);
        sim.State.Economy.SetStock(ResourceType.Scrap, scrap);
        // Another mine in what is left of the same mountain would get next to nothing.
        Assert.Equal(sim.State.Config.Balance.Mining.MinOre, MiningSystem.OreAround(sim.State, sim.State.Grid.Index((int)mine.CenterX, (int)mine.CenterY + 3)));
        Assert.DoesNotContain(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.MineExhausted);
    }

    [Fact]
    public void An_open_mine_without_a_post_waits_for_another_one()
    {
        var sim = TestGame.Clean();
        var mine = sim.WithMine();
        sim.Demolish(MiningSystem.PostOf(sim.State, mine)!.Id);
        sim.Run(1);
        Assert.Equal(BuildingStatus.NoPost, mine.Status);
        Assert.False(MiningSystem.CanBeWorked(sim.State, mine));
        Assert.Same(mine, MiningSystem.MineOf(sim.State, sim.WithPost()));
        Assert.Equal(1, sim.State.CountOf("mine"));
        Assert.True(MiningSystem.CanBeWorked(sim.State, mine));
    }

    [Fact]
    public void Demolishing_the_post_sends_the_miners_home_with_what_they_had()
    {
        var (sim, miner) = Digging();
        while (MiningSystem.Carried(miner) < 2) sim.Tick();
        sim.Demolish(sim.State.Buildings.Single(b => b.Def.MinerPost).Id);
        sim.Run(2);
        Assert.Equal(JobType.Haul, miner.Job);
        sim.Run(60);
        Assert.Equal(2, sim.State.Stats.OreDelivered);
        Assert.NotEqual(JobType.Mine, miner.Job);
    }

    [Fact]
    public void The_progress_goes_from_nothing_to_one_unit_and_starts_again()
    {
        var (sim, miner) = Digging();
        var units = 0;
        var last = 0.0;
        var size = sim.State.Config.Balance.Mining.LoadSize;
        while (miner.Job == JobType.Mine)
        {
            sim.Tick();
            var (carried, progress) = (MiningSystem.Carried(miner), MiningSystem.Progress(miner));
            Assert.InRange(progress, 0, 1);
            if (carried == units) Assert.True(progress >= last);
            else Assert.Equal(++units, carried);
            last = progress;
        }
        Assert.Equal(size, units);
        Assert.Equal(JobType.Haul, miner.Job);
    }

    [Fact]
    public void A_unit_takes_the_time_of_the_configuration_and_only_whole_ones_reach_the_base()
    {
        var (sim, miner) = Digging();
        var start = sim.State.Seconds;
        while (MiningSystem.Carried(miner) < 1) sim.Tick();
        Assert.InRange(sim.State.Seconds - start, sim.State.Config.Balance.Mining.SecondsPerUnit * 0.9, sim.State.Config.Balance.Mining.SecondsPerUnit * 2);

        // Called away in the middle of the third unit: two are delivered and the rest waits.
        miner.Load = 2.6;
        (miner.Hungry, miner.Nutrition) = (true, 0.3);
        sim.Run(90);
        Assert.Equal(0, sim.State.Stats.OreDelivered % 1, 9);
        Assert.True(sim.State.Stats.OreDelivered >= 2);
    }

    [Fact]
    public void Miners_go_first_and_technicians_only_step_in_when_there_are_none()
    {
        var sim = TestGame.Clean();
        sim.WithMine();
        sim.Run(40);
        Assert.All(sim.State.Colonists.Where(c => c.Job == JobType.Mine), c => Assert.Equal(Role.Miner, c.Role));
        sim.State.Colonists.RemoveAll(c => c.Role == Role.Miner);
        sim.Run(40);
        Assert.Contains(sim.State.Colonists, c => c is { Role: Role.Technician, Job: JobType.Mine });
    }

    [Fact]
    public void The_unit_that_is_being_dug_is_saved()
    {
        var (sim, miner) = Digging();
        sim.Run(10);
        var restored = SaveSerializer.Deserialize(SaveSerializer.Serialize(SaveData.Capture(sim.State, DateTime.UnixEpoch))).Restore(TestGame.Settled);
        var same = restored.State.ColonistById(miner.Id)!;
        Assert.Equal(MiningSystem.Progress(miner), MiningSystem.Progress(same), 12);
        Assert.NotNull(MiningSystem.PostOf(restored.State, restored.State.Buildings.Single(b => b.Def.Mine)));
        sim.Run(30);
        restored.Run(30);
        Assert.Equal(sim.State.Stats.OreDelivered, restored.State.Stats.OreDelivered);
        Assert.Equal(miner.Load, same.Load, 9);
    }

    /// <summary>In every map there is somewhere to mine, and nobody has to go very far for the first ones.</summary>
    [Fact]
    public void Every_map_has_room_for_plenty_of_mines()
    {
        for (ulong seed = 1; seed <= 15; seed++)
        {
            var sim = TestGame.New(seed);
            var grid = sim.State.Grid;
            Array.Clear(grid.Ground);
            Array.Clear(grid.Debris);
            Array.Fill(grid.Measured, true);
            grid.Hotspots.Clear();
            grid.Recount();
            RadiationSystem.UpdateDose(sim.State);
            sim.State.Economy.SetStock(ResourceType.Scrap, 1000);
            for (var i = 0; i < 6; i++)
            {
                var mine = MiningSystem.MineOf(sim.State, sim.WithPost())!;
                var cell = grid.Index((int)mine.CenterX, (int)mine.CenterY);
                Assert.NotEmpty(new Pathfinder().Find(sim.State, sim.StartCell(), cell));
                Assert.InRange(grid.Distance(cell, sim.StartCell()), 9, 45);
            }
        }
    }

    private static (Simulation Sim, Colonist Miner) Digging()
    {
        var sim = TestGame.Clean();
        sim.WithMine();
        var miner = sim.Of(Role.Miner);
        for (var i = 0; i < 2000 && miner is not { Job: JobType.Mine, Arrived: true }; i++) sim.Tick();
        Assert.True(miner is { Job: JobType.Mine, Arrived: true });
        return (sim, miner);
    }
}
