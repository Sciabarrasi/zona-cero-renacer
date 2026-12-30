using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Day and night, wind, energy in store and cables.</summary>
public class PowerTests
{
    private static void Blow(Simulation sim, double kmh)
    {
        sim.State.Wind.Speed = sim.State.Wind.TargetSpeed = kmh / sim.State.Config.Balance.Wind.KmhAtOne;
        sim.State.Wind.HoldSeconds = 1e9;
    }

    /// <summary>Without the generator of the old games, which hides everything else.</summary>
    private static Simulation Dark()
    {
        var sim = TestGame.Clean();
        sim.State.Buildings.RemoveAll(b => b.Def.Id == "generator");
        sim.State.OnBuildingsChanged();
        return sim;
    }

    [Fact]
    public void A_day_lasts_eight_minutes_five_of_them_with_light()
    {
        var sim = TestGame.Clean();
        var balance = sim.State.Config.Balance;
        Assert.Equal(480, balance.DaySeconds);
        Assert.Equal(300, (balance.Sun.Sunset - balance.Sun.Sunrise) * balance.HourSeconds, 6);
        Assert.Equal(8, sim.State.Hour, 6);
        Assert.True(Daylight.IsDay(sim.State));
        sim.AtHour(22);
        Assert.False(Daylight.IsDay(sim.State));
        Assert.Equal(8, Daylight.HoursLeft(sim.State), 3);
    }

    [Theory]
    [InlineData(13.5, 14)]
    [InlineData(23, 0)]
    [InlineData(3, 0)]
    public void Panels_follow_the_sun(double hour, double kilowatts)
    {
        var sim = Dark();
        var panel = sim.Finished("solar_panel", 3, 1);
        sim.AtHour(hour);
        sim.Run(0.1);
        Assert.Equal(kilowatts, sim.State.PowerProduced, 0.1);
        Assert.Equal(kilowatts > 0 ? BuildingStatus.Working : BuildingStatus.NoSun, panel.Status);
    }

    [Theory]
    [InlineData(5, 0)]
    [InlineData(27.5, 6)]
    [InlineData(50, 12)]
    public void Turbines_follow_the_wind_by_day_and_by_night(double kmh, double kilowatts)
    {
        foreach (var hour in new[] { 12.0, 24 })
        {
            var sim = Dark();
            var turbine = sim.Finished("wind_turbine", 3, 1);
            sim.AtHour(hour);
            Blow(sim, kmh);
            sim.Run(0.1);
            Assert.Equal(kilowatts, sim.State.PowerProduced, 0.1);
            Assert.Equal(kilowatts > 0 ? BuildingStatus.Working : BuildingStatus.NoWind, turbine.Status);
        }
    }

    [Fact]
    public void Kilowatts_during_an_hour_are_kilowatt_hours()
    {
        var sim = Dark();
        sim.Finished("wind_turbine", 3, 1);
        Blow(sim, 60);
        sim.State.Economy.SetStock(ResourceType.Energy, 0);
        sim.Run(sim.State.Config.Balance.HourSeconds * 3);
        Assert.Equal(36, sim.State.Economy.Stock(ResourceType.Energy), 0.2);
    }

    [Fact]
    public void The_collector_keeps_what_is_left_over_and_gives_it_back_at_night()
    {
        var sim = Dark();
        var before = sim.State.Economy.Capacity(ResourceType.Energy);
        sim.Finished("energy_collector", 3, 1);
        Assert.Equal(before + 200, sim.State.Economy.Capacity(ResourceType.Energy));
        var well = sim.Finished("well", -5, -1);
        sim.AtHour(22);
        Blow(sim, 0);
        sim.State.Economy.SetStock(ResourceType.Water, 0);
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        sim.Run(sim.State.Config.Balance.HourSeconds * 2);
        Assert.Equal(BuildingStatus.Working, well.Status);
        Assert.Equal(90, sim.State.Economy.Stock(ResourceType.Energy), 0.2);
    }

    [Fact]
    public void With_little_power_water_food_and_oxygen_go_first()
    {
        var sim = TestGame.Clean(); // 16 kW
        var wells = new[] { sim.Finished("well", 3, 1), sim.Finished("well", -5, -1), sim.Finished("well", -2, 3) };
        var yard = sim.Finished("scrapyard", -2, -6);
        sim.State.Economy.SetStock(ResourceType.Waste, 0);
        sim.State.Economy.SetStock(ResourceType.Scrap, 0);
        for (var i = 0; i < 30; i++)
        {
            sim.State.Economy.SetStock(ResourceType.Energy, 0);
            sim.State.Economy.SetStock(ResourceType.Water, 0);
            sim.Run(1);
        }
        Assert.All(wells, w => Assert.Equal(1, w.Efficiency, 1));
        Assert.Equal(BuildingStatus.LowPower, yard.Status);
        Assert.InRange(yard.Efficiency, 0.1, 0.5);
    }

    [Fact]
    public void The_player_is_warned_when_the_energy_will_not_last_until_dawn()
    {
        var sim = Dark();
        sim.Finished("solar_panel", 3, 1);
        sim.Finished("well", -5, -1);
        sim.State.Economy.SetStock(ResourceType.Water, 10);
        sim.AtHour(20);
        Blow(sim, 0);
        sim.State.Economy.SetStock(ResourceType.Energy, 10);
        sim.Run(1);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.NightReserve);
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        sim.Run(1);
        Assert.DoesNotContain(sim.Alerts, a => a.Type == AlertType.NightReserve);
    }

    [Fact]
    public void Energy_buildings_can_go_anywhere_because_they_bring_their_own_cable()
    {
        var sim = TestGame.Clean();
        var scrap = sim.State.Economy.Stock(ResourceType.Scrap);
        var def = TestGame.Config.Building("solar_panel");
        var (x, y) = (sim.State.Sector.StartX + 13, sim.State.Sector.StartY);
        Assert.NotNull(sim.AutoCableTarget(def, x, y));
        var panel = sim.Finished("solar_panel", 13, 0);
        Assert.Single(sim.State.Cables);
        Assert.True(panel.Connected);
        Assert.InRange(scrap - sim.State.Economy.Stock(ResourceType.Scrap) - def.Cost[ResourceType.Scrap], 2, 6); // The cable.

        // Next to the base there is no need for one.
        sim.Finished("solar_panel", -5, -1);
        Assert.Single(sim.State.Cables);

        sim.Demolish(panel.Id);
        Assert.Empty(sim.State.Cables);
    }

    [Fact]
    public void Any_two_buildings_can_be_joined_by_hand()
    {
        var sim = TestGame.Clean();
        var shelter = sim.State.Buildings.Single(b => b.Def.Id == "shelter");
        var room = sim.Finished("housing", 12, 0);
        Assert.False(room.Connected);
        Assert.True(sim.LayCable(shelter.Id, room.Id).Ok);
        Assert.True(room.Connected);
        Assert.Equal(Refusal.NoCableThere, sim.LayCable(room.Id, shelter.Id).Refusal);
        sim.RemoveCable(room.Id, shelter.Id);
        Assert.False(room.Connected);

        Assert.Equal(Refusal.NoCableThere, sim.CanLayCable(room.Id, sim.State.Buildings.First(b => b.Def.Mine).Id).Refusal);
        var far = sim.Finished("housing", 46, 0);
        Assert.Equal(Refusal.TooFar, sim.CanLayCable(shelter.Id, far.Id).Refusal);
        // In two stretches it does reach.
        Assert.True(sim.LayCable(shelter.Id, room.Id).Ok && sim.LayCable(room.Id, far.Id).Ok);
        Assert.True(far.Connected);
    }
}
