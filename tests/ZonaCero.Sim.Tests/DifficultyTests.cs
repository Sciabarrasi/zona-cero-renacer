using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>The size of the expedition, and its first hours without a single building.</summary>
public class DifficultyTests
{
    private static Simulation Landed(Difficulty difficulty = Difficulty.Normal, ulong seed = 42)
    {
        var sim = Simulation.NewGame(TestGame.Config, seed, difficulty);
        sim.OpenCrate(sim.State.Buildings.Single(b => b.Def.Crate).Id);
        return sim;
    }

    /// <summary>Ground ready to build on.</summary>
    private static void Clear(Simulation sim)
    {
        var grid = sim.State.Grid;
        Array.Clear(grid.Ground);
        Array.Clear(grid.Debris);
        Array.Clear(grid.Rock);
        Array.Clear(grid.Water);
        Array.Fill(grid.Measured, true);
        grid.Hotspots.Clear();
        World.RadiationSystem.UpdateDose(sim.State);
    }

    [Fact]
    public void Easy_brings_ten_people_and_hard_one_of_each_essential_speciality()
    {
        Dictionary<Role, int> People(Difficulty d) => Landed(d).State.Colonists.GroupBy(c => c.Role).ToDictionary(g => g.Key, g => g.Count());
        Assert.Equal(new Dictionary<Role, int>
        {
            [Role.Technician] = 3, [Role.Dosimetrist] = 2, [Role.Decontaminator] = 2, [Role.Botanist] = 1, [Role.Miner] = 1, [Role.Medic] = 1,
        }, People(Difficulty.Easy));
        Assert.Equal(Enum.GetValues<Role>().Where(r => r != Role.Guard).ToDictionary(r => r, _ => 1), People(Difficulty.Hard));
        var normal = People(Difficulty.Normal);
        Assert.InRange(normal.Values.Sum(), 7, 9);
        Assert.Equal(6, normal.Count);
    }

    [Theory]
    [InlineData(Difficulty.Easy)]
    [InlineData(Difficulty.Hard)]
    public void The_game_starts_with_nothing_but_the_crate(Difficulty difficulty)
    {
        var sim = Simulation.NewGame(TestGame.Config, 7, difficulty);
        Assert.All(sim.State.Buildings, b => Assert.True(b.Def.Crate));
        Assert.Equal(0, sim.State.Beds);
    }

    [Fact]
    public void Without_a_base_they_sleep_eat_and_refill_their_suits_next_to_the_crate()
    {
        var sim = Landed();
        Array.Clear(sim.State.Grid.Ground);
        sim.State.Rain.NextIn = 1e9;
        var c = sim.Of(Role.Medic);
        (c.Rest, c.Tired, c.Nutrition, c.Job) = (0.05, true, 0.9, JobType.None);
        sim.Run(20);
        Assert.True(ColonistSystem.IsCamping(c));
        Assert.True(sim.State.Grid.Distance(ColonistSystem.CellOf(sim.State, c), sim.State.CampCell) < 6);
        sim.Run(sim.State.Config.Balance.Colonists.SleepSeconds);
        Assert.InRange(c.Rest, 0.3, 0.8); // In a bed the night would be over.
        sim.Run(sim.State.Config.Balance.Colonists.SleepSeconds * 1.5);
        Assert.False(c.Tired);

        var food = sim.State.Economy.Stock(ResourceType.Food);
        c.Nutrition = 0.1;
        (c.Job, c.DecisionTimer) = (JobType.None, 0);
        sim.Run(40);
        Assert.True(c.Nutrition > 0.5);
        Assert.True(sim.State.Economy.Stock(ResourceType.Food) < food);

        c.Oxygen = 0;
        sim.Run(120);
        Assert.False(c.OutOfOxygen);
    }

    [Fact]
    public void Nobody_dies_in_the_first_minutes_even_if_the_player_does_nothing()
    {
        for (ulong seed = 1; seed <= 6; seed++)
            foreach (var difficulty in Enum.GetValues<Difficulty>())
            {
                var sim = Landed(difficulty, seed);
                sim.Run(8 * 60);
                Assert.Equal(0, sim.State.Stats.Deaths);
            }
    }

    [Fact]
    public void The_first_building_is_the_base_and_the_rest_join_it()
    {
        var sim = Landed();
        Clear(sim);
        foreach (var type in new[] { ResourceType.Scrap, ResourceType.Zirconium, ResourceType.Mycelium }) sim.State.Economy.SetStock(type, 5000);
        var panel = sim.Finished("solar_panel", -2, -2);
        Assert.True(panel.Connected);
        var far = sim.Finished("airlock", 4, -2);
        Assert.False(far.Connected);
        for (var x = 1; x < 4; x++) sim.Finished("corridor", x, -1);
        Assert.True(far.Connected);

        // The larger group wins, and what is lost stops working.
        sim.Finished("housing", 6, -2);
        sim.Demolish(sim.State.Buildings.Find(b => b.Def.Corridor)!.Id);
        Assert.False(panel.Connected);
        Assert.True(far.Connected);
    }

    [Fact]
    public void They_move_to_the_dormitory_as_soon_as_there_is_one()
    {
        var sim = Landed(Difficulty.Hard);
        Clear(sim);
        sim.State.Rain.NextIn = 1e9;
        foreach (var c in sim.State.Colonists) (c.Rest, c.Tired, c.Job, c.Nutrition) = (0.05, true, JobType.None, 1);
        sim.Run(15);
        Assert.All(sim.State.Colonists, c => Assert.True(ColonistSystem.IsCamping(c)));
        Assert.Contains(sim.Alerts, a => a is { Type: AlertType.NoBeds, Count: 6 });
        var housing = sim.Finished("housing", -2, -2);
        sim.Run(20);
        Assert.All(sim.State.Colonists, c => Assert.Equal((JobType.Rest, housing.Id), (c.Job, c.Target)));
        Assert.DoesNotContain(sim.Alerts, a => a.Type == AlertType.NoBeds);
    }

    [Fact]
    public void The_crate_cannot_be_recycled_while_it_is_the_only_store()
    {
        var sim = Landed();
        Clear(sim);
        var crate = sim.State.Buildings.Single(b => b.Def.Crate);
        Assert.Equal(Refusal.StillNeeded, sim.Demolish(crate.Id).Refusal);
        foreach (var type in new[] { ResourceType.Scrap, ResourceType.Zirconium, ResourceType.Mycelium }) sim.State.Economy.SetStock(type, 5000);
        sim.Finished("depot", -2, -2);
        sim.Finished("water_tank", 3, -2);
        sim.Finished("waste_store", -6, -2);
        Assert.True(sim.Demolish(crate.Id).Ok);
    }
}
