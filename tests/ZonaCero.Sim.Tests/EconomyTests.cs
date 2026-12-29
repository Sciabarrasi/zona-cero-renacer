using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

public class EconomyTests
{
    [Theory]
    [InlineData(0, 30, 5)]
    [InlineData(1, 34, 6)]     // 33.6 and 5.6
    [InlineData(10, 94, 16)]   // 93.2 and 15.5
    public void Cost_is_base_times_growth_to_the_owned_amount(int owned, double scrap, double materials)
    {
        var cost = Economy.CostOf(TestGame.Config.Building("waste_store"), owned);
        Assert.Equal(scrap, cost[ResourceType.Scrap]);
        Assert.Equal(materials, cost[ResourceType.Materials]);
    }

    [Fact]
    public void Each_building_makes_the_next_one_more_expensive_and_demolishing_undoes_it()
    {
        var sim = TestGame.Clean();
        var well = TestGame.Config.Building("well");
        var first = sim.CostOf(well)[ResourceType.Scrap];
        var built = sim.Finished("well", 4, 0);
        Assert.True(sim.CostOf(well)[ResourceType.Scrap] > first);
        sim.Demolish(built.Id);
        Assert.Equal(first, sim.CostOf(well)[ResourceType.Scrap]);
    }

    [Fact]
    public void Stock_never_exceeds_the_capacity()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Water, 44);
        Assert.Equal(1, sim.State.Economy.Add(ResourceType.Water, 10, "test"), 9);
        Assert.Equal(45, sim.State.Economy.Stock(ResourceType.Water), 9);
    }

    [Fact]
    public void A_staffed_well_gives_its_nominal_production()
    {
        var sim = TestGame.Clean();
        var well = sim.Finished("well", 2, 1);
        sim.Run(15);
        Assert.Equal(BuildingStatus.Working, well.Status);
        Assert.Equal(1, well.Efficiency, 6);
        var flows = sim.State.Economy.Flows.Breakdown(ResourceType.Water);
        Assert.Equal(6, flows.Single(f => f.Source == "well").PerMinute, 0.1);
        Assert.Equal(-3.5, flows.Single(f => f.Source == "colonists").PerMinute, 0.1);
        Assert.Equal(2.5, sim.State.Economy.Flows.PerMinute(ResourceType.Water), 0.1);
    }

    [Fact]
    public void Lack_of_power_slows_everything_down_instead_of_stopping_it()
    {
        var sim = TestGame.Clean();
        var yards = new[]
        {
            sim.Finished("scrapyard", -3, -1), sim.Finished("scrapyard", -3, 1), sim.Finished("scrapyard", -1, 2),
            sim.Finished("scrapyard", 1, 2), sim.Finished("scrapyard", -1, -3),
        };
        sim.State.Economy.SetStock(ResourceType.Scrap, 0);
        sim.State.Economy.SetStock(ResourceType.Energy, 0);
        sim.Run(15);
        // 12 available out of 15 requested.
        Assert.All(yards, y => Assert.Equal(BuildingStatus.LowPower, y.Status));
        Assert.All(yards, y => Assert.Equal(0.8, y.Efficiency, 2));
    }

    [Fact]
    public void Buildings_work_only_when_linked_to_the_shelter()
    {
        var sim = TestGame.Clean();
        var well = sim.Finished("well", 6, -1);
        sim.Run(1);
        Assert.Equal(BuildingStatus.Disconnected, well.Status);

        foreach (var dx in new[] { 2, 3, 4, 5 }) sim.Finished("corridor", dx, -1);
        sim.Run(1);
        Assert.NotEqual(BuildingStatus.Disconnected, well.Status);
    }

    [Fact]
    public void Overflowing_waste_contaminates_the_surroundings_of_its_store()
    {
        var sim = TestGame.Clean();
        sim.Finished("waste_store", 10, 0);
        var economy = sim.State.Economy;
        economy.SetStock(ResourceType.Waste, economy.Capacity(ResourceType.Waste) + 10);
        sim.Run(30);
        Assert.True(sim.State.Grid.Ground[sim.StartCell(12)] > 0.5);
        Assert.True(economy.Stock(ResourceType.Waste) < economy.Capacity(ResourceType.Waste) + 10);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.WasteOverflow);
    }

    [Fact]
    public void Unfinished_buildings_give_everything_back_and_finished_ones_half()
    {
        var sim = TestGame.Clean();
        var economy = sim.State.Economy;
        var before = economy.Stock(ResourceType.Scrap);
        sim.Place(TestGame.Config.Building("well"), sim.State.Sector.StartX + 3, sim.State.Sector.StartY);
        sim.Demolish(sim.State.Buildings[^1].Id);
        Assert.Equal(before, economy.Stock(ResourceType.Scrap));

        sim.Demolish(sim.Finished("well", 3, 0).Id);
        Assert.Equal(before - 12.5, economy.Stock(ResourceType.Scrap));
    }

    [Fact]
    public void The_game_cannot_get_stuck_without_materials()
    {
        // The workshop, the scrapyard and cleaning are enough to start again from zero.
        Assert.DoesNotContain(ResourceType.Materials, TestGame.Config.Building("workshop").Cost.Keys);
        Assert.DoesNotContain(ResourceType.Materials, TestGame.Config.Building("scrapyard").Cost.Keys);
        Assert.DoesNotContain(ResourceType.Materials, TestGame.Config.Building("corridor").Cost.Keys);
        Assert.False(TestGame.Config.Building("generator").Demolishable);
    }
}
