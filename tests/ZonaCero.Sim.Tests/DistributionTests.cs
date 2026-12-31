using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>Energy and water lose strength far from the camp, and the distribution stations that take them further.</summary>
public class DistributionTests
{
    private static double At(Simulation sim, double away) =>
        DistributionSystem.ServiceAt(sim.State, sim.State.Grid.X(sim.State.CampCell) + away, sim.State.Grid.Y(sim.State.CampCell));

    [Fact]
    public void Service_is_whole_near_the_camp_and_fades_down_to_a_floor()
    {
        var sim = TestGame.Clean();
        var config = sim.State.Config.Balance.Distribution;
        Assert.Equal(1, At(sim, config.StartReach));
        Assert.Equal(1 - 10 * config.LossPerCell, At(sim, config.StartReach + 10), 6);
        Assert.Equal(config.MinService, At(sim, config.StartReach + 100), 6);
    }

    [Fact]
    public void A_distant_machine_makes_less_until_a_station_reaches_it()
    {
        var sim = TestGame.Clean();
        var far = sim.Finished("well", -34, 0);
        for (var x = -31; x < -2; x += 1) if (sim.State.BuildingAt(sim.StartCell(x, 1)) is null) sim.Finished("corridor", x, 1);
        foreach (var type in new[] { ResourceType.Energy, ResourceType.Water }) sim.State.Economy.SetStock(type, 0);
        sim.State.Economy.SetStock(ResourceType.Energy, 60);
        sim.Run(1);
        Assert.True(far.Connected, far.Status.ToString());
        Assert.InRange(far.Service, sim.State.Config.Balance.Distribution.MinService, 0.8);
        Assert.True(DistributionSystem.IsWeak(sim.State, far));
        Assert.Contains(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.WeakService);
        Assert.Equal(BuildingStatus.Working, far.Status);
        Assert.Equal(far.Service, far.Efficiency, 4);

        var station = sim.Finished("distribution_station", -24, 2);
        sim.State.Economy.SetStock(ResourceType.Energy, 120);
        sim.Run(1);
        Assert.Equal(1, far.Service, 6);
        Assert.DoesNotContain(AlertSystem.Evaluate(sim.State), a => a.Type == AlertType.WeakService);

        // Without energy it does not push anything.
        station.Enabled = false;
        sim.Run(1);
        Assert.True(far.Service < 0.8);
    }

    [Fact]
    public void A_chain_of_stations_whose_areas_touch_loses_nothing()
    {
        var sim = TestGame.Clean();
        var config = sim.State.Config.Balance.Distribution;
        double x = sim.State.Grid.X(sim.State.CampCell), y = sim.State.Grid.Y(sim.State.CampCell);
        var nodes = DistributionSystem.Nodes(sim.State);
        Assert.Equal(1, DistributionSystem.ServiceOfStation(sim.State, nodes, x - config.StartReach - config.StationReach, y), 6);
        Assert.Equal(1 - 5 * config.LossPerCell, DistributionSystem.ServiceOfStation(sim.State, nodes, x - config.StartReach - config.StationReach - 5, y), 6);
    }
}
