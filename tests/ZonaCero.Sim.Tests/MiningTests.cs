using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Saving;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Miners' posts and the ore that comes out of the mines, one unit after another.</summary>
public class MiningTests
{
    private static CommandResult Try(Simulation sim, int x, int y) => sim.CanPlace(sim.State.Config.Building("miner_post"), x, y);

    [Fact]
    public void A_post_goes_only_a_few_cells_away_from_a_mine_that_has_been_found()
    {
        var sim = TestGame.Clean();
        var mine = sim.Mine();
        // Beside the mine, on whichever side is free: 3 x 2 cells.
        Assert.Equal(Refusal.None, Try(sim, mine.X, mine.Y + mine.Height + 4).Refusal);
        Assert.Equal(Refusal.NoMineNear, Try(sim, mine.X, mine.Y + mine.Height + 5).Refusal);
        Assert.Equal(Refusal.NoMineNear, Try(sim, sim.State.Sector.StartX + 6, sim.State.Sector.StartY).Refusal);

        // The place may be measured, but not the mine: it is not given away.
        sim.State.Grid.Measured[sim.State.Grid.Index((int)mine.CenterX, (int)mine.CenterY)] = false;
        Assert.Equal(Refusal.NoMineNear, Try(sim, mine.X, mine.Y + mine.Height).Refusal);
    }

    [Fact]
    public void Each_mine_has_a_single_post()
    {
        var sim = TestGame.Clean();
        var post = sim.WithPost(sim.Mine());
        Assert.Same(sim.Mine(), MiningSystem.MineOf(sim.State, post));
        Assert.Equal(Refusal.MineHasPost, Try(sim, sim.Mine().X, sim.Mine().Y + sim.Mine().Height + 3).Refusal);
        sim.WithPost(sim.Mine(1));
        Assert.Equal(2, sim.State.CountOf("miner_post"));
    }

    [Fact]
    public void Nobody_enters_a_mine_without_a_finished_post()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Ore, 0);
        sim.Run(60);
        Assert.Equal(BuildingStatus.NoPost, sim.Mine().Status);
        Assert.Contains(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.NoMinerPost);
        Assert.DoesNotContain(sim.State.Colonists, c => c.Job == JobType.Mine);

        var post = sim.WithPost(sim.Mine());
        post.BuiltSeconds = 0;
        sim.State.OnBuildingsChanged();
        Assert.False(MiningSystem.CanBeWorked(sim.State, sim.Mine()));
        Assert.DoesNotContain(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.NoMinerPost);
        // They build it themselves and then go in.
        sim.Run(120);
        Assert.True(post.Completed);
        Assert.Contains(sim.State.Colonists, c => c is { Role: Role.Miner, Job: JobType.Mine or JobType.Haul });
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
        sim.WithPost(sim.Mine());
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
        Assert.NotNull(MiningSystem.PostOf(restored.State, restored.Mine()));
        sim.Run(30);
        restored.Run(30);
        Assert.Equal(sim.State.Stats.OreDelivered, restored.State.Stats.OreDelivered);
        Assert.Equal(miner.Load, same.Load, 9);
    }

    /// <summary>In every map there is room for a post at every mine, once the ground is clean.</summary>
    [Fact]
    public void Every_mine_of_every_map_has_room_for_its_post()
    {
        for (ulong seed = 1; seed <= 25; seed++)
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
            for (var i = 0; i < 4; i++)
            {
                var post = sim.WithPost(sim.Mine(i));
                Assert.NotEmpty(new Pathfinder().Find(sim.State, sim.StartCell(), grid.Index((int)post.CenterX, (int)post.CenterY)));
            }
        }
    }

    private static (Simulation Sim, Colonist Miner) Digging()
    {
        var sim = TestGame.Clean();
        sim.WithPost(sim.Mine());
        var miner = sim.Of(Role.Miner);
        for (var i = 0; i < 2000 && miner is not { Job: JobType.Mine, Arrived: true }; i++) sim.Tick();
        Assert.True(miner is { Job: JobType.Mine, Arrived: true });
        return (sim, miner);
    }
}
