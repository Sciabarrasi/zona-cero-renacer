using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>The supply crate, the stability, the landing pad, the factory machines and the looters.</summary>
public class ExpeditionTests
{
    /// <summary>A colony that deserves reinforcements.</summary>
    private static Simulation Stable()
    {
        var sim = TestGame.Clean();
        sim.Finished("landing_pad", 4, 3);
        sim.Finished("corridor", 3, 3);
        sim.Finished("corridor", 3, 2);
        sim.Finished("housing", -7, -1);
        sim.State.Economy.SetStock(ResourceType.Water, 1e4);
        sim.State.Economy.SetStock(ResourceType.Food, 1e4);
        sim.State.Stability = 80;
        return sim;
    }

    [Fact]
    public void The_crate_gives_its_contents_once_and_is_then_worth_some_scrap()
    {
        var sim = Simulation.NewGame(TestGame.Settled, 42, Difficulty.Easy, tutorial: true);
        var economy = sim.State.Economy;
        var crate = sim.State.Buildings.Single(b => b.Def.Crate);
        Assert.Equal("open_crate", ObjectiveSystem.Active(sim.State).First().Id);
        Assert.Equal(0, economy.Stock(ResourceType.Scrap));
        Assert.Equal(Refusal.NotDemolishable, sim.Demolish(crate.Id).Refusal);

        Assert.True(sim.OpenCrate(crate.Id).Ok);
        foreach (var (type, amount) in TestGame.Config.Balance.Start.Crate) Assert.True(economy.Stock(type) >= amount);
        Assert.Equal(Refusal.AlreadyOpened, sim.OpenCrate(crate.Id).Refusal);
        var scrap = economy.Stock(ResourceType.Scrap);
        Assert.Equal(Refusal.None, sim.Demolish(crate.Id).Refusal);
        Assert.Equal(scrap + 20, economy.Stock(ResourceType.Scrap));
    }

    [Fact]
    public void The_crate_pays_for_everything_essential_and_little_more()
    {
        var crate = TestGame.Config.Balance.Start.Crate;
        double Cost(ResourceType type) => new[] { "solar_panel", "well", "oxygen_pump", "greenhouse", "housing", "workshop", "landing_pad" }.Sum(id => TestGame.Config.Building(id).Cost.GetValueOrDefault(type));
        foreach (var type in new[] { ResourceType.Scrap, ResourceType.Zirconium })
            Assert.InRange(crate[type], Cost(type), Cost(type) * 2.5);
        Assert.All(crate, c => Assert.True(c.Value <= TestGame.Config.Building("supply_crate").StorageOf(c.Key)));
    }

    [Fact]
    public void Reinforcements_come_by_helicopter_with_the_people_requested()
    {
        var sim = Stable();
        foreach (var role in Enum.GetValues<Role>()) sim.SetRequest(role, 0);
        Assert.Equal(Refusal.EmptyRequest, sim.RequestReinforcements().Refusal);
        sim.SetRequest(Role.Medic, 1);
        sim.SetRequest(Role.Guard, 9);
        Assert.Equal(3, sim.State.Request[Role.Guard]); // Four seats.
        Assert.True(sim.RequestReinforcements().Ok);
        Assert.Equal(Refusal.FlightComing, sim.RequestReinforcements().Refusal);
        sim.Run(sim.State.Config.Balance.Arrivals.FlightSeconds + 1);
        Assert.Equal(14, sim.State.Colonists.Count);
        Assert.Equal(3, sim.State.Colonists.Count(c => c.Role == Role.Guard));
        Assert.Equal(2, sim.State.Colonists.Count(c => c.Role == Role.Medic));
        Assert.Equal(Refusal.FlightCooldown, sim.RequestReinforcements().Refusal);
    }

    [Fact]
    public void Nobody_comes_on_their_own_or_to_an_unstable_colony()
    {
        var sim = Stable();
        sim.Run(300);
        Assert.Equal(10, sim.State.Colonists.Count);
        sim.State.Stability = 40;
        Assert.Equal(Refusal.LowStability, ArrivalSystem.Blocker(sim.State));
        sim.State.Stability = 80;
        sim.State.Economy.SetStock(ResourceType.Water, 5);
        Assert.Equal(Refusal.LowWater, ArrivalSystem.Blocker(sim.State));
        sim.Demolish(sim.State.Buildings.Find(b => b.Def.LandingPad)!.Id);
        Assert.Equal(Refusal.NoLandingPad, ArrivalSystem.Blocker(sim.State));
    }

    [Fact]
    public void Stability_climbs_from_bad_to_excellent_in_steps()
    {
        var sim = Stable();
        sim.State.Stability = 0;
        var seen = new List<StabilityLevel>();
        for (var i = 0; i < 9 * 60; i++)
        {
            var level = StabilitySystem.LevelOf(sim.State);
            if (seen.LastOrDefault((StabilityLevel)(-1)) != level) seen.Add(level);
            sim.State.Economy.SetStock(ResourceType.Water, 1e4);
            sim.Run(1);
        }
        Assert.Equal(Enum.GetValues<StabilityLevel>(), seen);
        Assert.Equal(6, ArrivalSystem.Seats(sim.State));

        sim.State.Economy.SetStock(ResourceType.Water, 0);
        sim.State.Economy.SetStock(ResourceType.Food, 0);
        sim.Run(300);
        Assert.True(StabilitySystem.LevelOf(sim.State) < StabilityLevel.Good);
    }

    [Fact]
    public void The_factory_has_a_machine_for_spares_and_another_for_weapons()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        var factory = sim.Finished("factory", 3, 1);
        sim.Run(30);
        Assert.True(sim.State.Economy.Stock(ResourceType.Spares) > 4);
        Assert.Equal(0, sim.State.Economy.Stock(ResourceType.Weapons));
        sim.Furnished(factory, "weapons_machine");
        sim.SetFurnitureEnabled(factory.Id, 0, false);
        sim.Run(60);
        Assert.True(sim.State.Economy.Stock(ResourceType.Weapons) > 0.5);
    }

    [Theory]
    [InlineData(0, false)] // Guards without weapons are of no use.
    [InlineData(4, true)]
    public void Looters_are_turned_back_only_by_armed_guards(double weapons, bool repelled)
    {
        var sim = Stable();
        sim.Finished("security_center", -2, 3);
        foreach (var c in sim.State.Colonists.Take(2)) (c.Role, c.Rest) = (Role.Guard, 1);
        sim.State.Economy.SetStock(ResourceType.Weapons, weapons);
        sim.State.Economy.SetStock(ResourceType.Scrap, 100);
        sim.State.Raid.NextIn = 20;
        sim.Run(21);
        Assert.True(sim.State.Raid.Active);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.Raid);
        sim.Run(100);
        Assert.Equal(repelled ? 1 : 0, sim.State.Stats.RaidsRepelled);
        Assert.Equal(repelled ? 0 : 1, sim.State.Stats.Robberies);
        Assert.Equal(repelled, sim.State.Economy.Stock(ResourceType.Scrap) >= 100);
        Assert.Equal(10, sim.State.Colonists.Count);
        sim.Run(100);
        Assert.False(sim.State.Raid.Active);
    }

    [Fact]
    public void What_gives_energy_never_stops_completely()
    {
        var sim = TestGame.Clean();
        sim.AtHour(13.5);
        var generator = sim.Finished("solar_panel", 3, 1);
        sim.State.Economy.SetStock(ResourceType.Spares, 0);
        generator.Condition = 0;
        sim.Run(1);
        Assert.Equal(BuildingStatus.Working, generator.Status);
        Assert.Equal(0.4, generator.Efficiency, 6);
    }
}
