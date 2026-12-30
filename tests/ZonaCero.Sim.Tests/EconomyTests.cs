using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

public class EconomyTests
{
    [Theory]
    [InlineData(0, 18, 3)]
    [InlineData(1, 20, 4)]     // 19.8 and 3.3
    [InlineData(10, 47, 8)]    // 46.7 and 7.8
    public void Cost_is_base_times_growth_to_the_owned_amount(int owned, double scrap, double zirconium)
    {
        var cost = Economy.CostOf(TestGame.Config.Building("waste_store"), owned);
        Assert.Equal(scrap, cost[ResourceType.Scrap]);
        Assert.Equal(zirconium, cost[ResourceType.Zirconium]);
    }

    [Fact]
    public void Each_building_makes_the_next_one_more_expensive_and_demolishing_undoes_it()
    {
        var sim = TestGame.Clean();
        var well = TestGame.Config.Building("well");
        var first = sim.CostOf(well)[ResourceType.Scrap];
        var built = sim.Finished("well", 5, 0);
        Assert.True(sim.CostOf(well)[ResourceType.Scrap] > first);
        sim.Demolish(built.Id);
        Assert.Equal(first, sim.CostOf(well)[ResourceType.Scrap]);
    }

    [Fact]
    public void Stock_never_exceeds_the_capacity()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Water, 49);
        Assert.Equal(1, sim.State.Economy.Add(ResourceType.Water, 10, "test"), 9);
        Assert.Equal(50, sim.State.Economy.Stock(ResourceType.Water), 9);
    }

    [Fact]
    public void A_well_gives_its_nominal_production_without_workers()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Water, 20);
        var well = sim.Finished("well", 3, 1);
        sim.Run(15);
        Assert.Equal(BuildingStatus.Working, well.Status);
        Assert.Equal(1, well.Efficiency, 6);
        var flows = sim.State.Economy.Flows.Breakdown(ResourceType.Water);
        Assert.Equal(9, flows.Single(f => f.Source == "well").PerMinute, 0.1);
        Assert.Equal(-7, flows.Single(f => f.Source == "colonists").PerMinute, 0.1);
    }

    [Fact]
    public void Water_tanks_store_and_do_not_produce()
    {
        var sim = TestGame.Clean();
        var before = sim.State.Economy.Capacity(ResourceType.Water);
        var tank = sim.Finished("water_tank", 3, 1);
        Assert.Equal(before + 80, sim.State.Economy.Capacity(ResourceType.Water));
        Assert.Empty(tank.Stations);
        Assert.All(new[] { "well", "water_tank" }, id => Assert.NotEmpty(TestGame.Config.Building(id).Cost));
    }

    [Fact]
    public void Lack_of_power_slows_everything_down_instead_of_stopping_it()
    {
        var sim = TestGame.Clean();
        var wells = new[]
        {
            sim.Finished("well", 3, 1), sim.Finished("well", -5, -1), sim.Finished("well", -2, 3), sim.Finished("well", -2, -5),
        };
        sim.State.Economy.SetStock(ResourceType.Water, 0);
        sim.State.Economy.SetStock(ResourceType.Energy, 0);
        sim.Run(15);
        // 16 kW available out of 20 requested.
        Assert.All(wells, y => Assert.Equal(BuildingStatus.LowPower, y.Status));
        Assert.All(wells, y => Assert.Equal(0.8, y.Efficiency, 2));
    }

    [Fact]
    public void Buildings_work_only_when_linked_to_the_shelter()
    {
        var sim = TestGame.Clean();
        var well = sim.Finished("well", 8, 1);
        sim.State.Cables.Clear();
        sim.State.OnBuildingsChanged();
        sim.Run(1);
        Assert.Equal(BuildingStatus.Disconnected, well.Status);

        foreach (var dx in new[] { 3, 4, 5, 6, 7 }) sim.Finished("corridor", dx, 1);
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
        Assert.True(sim.State.Grid.Ground[sim.StartCell(13)] > 0.5);
        Assert.True(economy.Stock(ResourceType.Waste) < economy.Capacity(ResourceType.Waste) + 10);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.WasteOverflow);
    }

    [Fact]
    public void Unfinished_buildings_give_everything_back_and_finished_ones_half()
    {
        var sim = TestGame.Clean();
        var economy = sim.State.Economy;
        var before = economy.Stock(ResourceType.Scrap);
        sim.Place(TestGame.Config.Building("well"), sim.State.Sector.StartX + 5, sim.State.Sector.StartY);
        sim.Demolish(sim.State.Buildings[^1].Id);
        Assert.Equal(before, economy.Stock(ResourceType.Scrap));

        sim.Demolish(sim.Finished("well", 5, 0).Id);
        Assert.Equal(before - TestGame.Config.Building("well").Cost[ResourceType.Scrap] / 2, economy.Stock(ResourceType.Scrap));
    }

    [Fact]
    public void People_drink_before_the_machines_and_the_player_is_warned()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Energy, 40);
        sim.State.Economy.SetStock(ResourceType.Water, 6);
        sim.State.Economy.SetStock(ResourceType.Food, 5);
        var pump = sim.Finished("oxygen_pump", 3, 1);
        sim.Run(1);
        Assert.Equal(BuildingStatus.NoInput, pump.Status);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.LowWater);
        sim.State.Economy.SetStock(ResourceType.Water, 40);
        sim.Run(1);
        Assert.Equal(BuildingStatus.Working, pump.Status);
        Assert.DoesNotContain(sim.Alerts, a => a.Type == AlertType.LowWater);
    }

    [Fact]
    public void The_game_cannot_get_stuck_without_materials()
    {
        // The workshop, the scrapyard and cleaning are enough to start again from zero.
        Assert.DoesNotContain(ResourceType.Zirconium, TestGame.Config.Building("workshop").Cost.Keys);
        Assert.DoesNotContain(ResourceType.Zirconium, TestGame.Config.Building("scrapyard").Cost.Keys);
        Assert.DoesNotContain(ResourceType.Zirconium, TestGame.Config.Building("corridor").Cost.Keys);
        Assert.Equal([ResourceType.Scrap], TestGame.Config.Building("solar_panel").Cost.Keys);
    }
}
