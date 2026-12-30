using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>Radiation of the body, oxygen, illnesses and diet.</summary>
public class HealthTests
{
    private static Simulation WithSupplies()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Water, 1e6);
        sim.State.Economy.SetStock(ResourceType.Food, 1e6);
        return sim;
    }

    /// <summary>Keeps someone still at a place for a while.</summary>
    private static void Hold(Simulation sim, Colonist c, int dx, int dy, double seconds)
    {
        for (var i = 0; i < seconds * 10; i++)
        {
            sim.PlaceAt(c, dx, dy);
            c.DecisionTimer = 1e9;
            sim.Tick();
        }
    }

    [Fact]
    public void Radiation_rises_slightly_outdoors_and_pure_oxygen_brings_it_down()
    {
        var sim = WithSupplies();
        // Nothing reclaimed yet, although the ground is clean here.
        Array.Clear(sim.State.Grid.Reclaimed);
        sim.State.Grid.Recount();
        Array.Fill(sim.State.Grid.Ground, 1.5);
        var c = sim.Of(Role.Botanist);
        Hold(sim, c, 12, 0, 120);
        Assert.InRange(c.Radiation, 0.01, 0.05);

        c.Radiation = 0.5;
        Hold(sim, c, 0, 0, 60);
        var alone = 0.5 - c.Radiation;
        Assert.InRange(alone, 0.01, 0.03);

        sim.Finished("oxygen_pump", 3, 1);
        c.Radiation = 0.5;
        Hold(sim, c, 0, 0, 60);
        Assert.Equal(1, sim.State.OxygenCoverage);
        Assert.True(0.5 - c.Radiation > alone * 3);
    }

    [Fact]
    public void At_the_limit_it_takes_three_supplies_and_two_days_in_bed()
    {
        var sim = WithSupplies();
        var c = sim.Of(Role.Technician);
        c.Radiation = 1;
        sim.Run(1);
        Assert.Equal(Illness.AcuteRadiation, c.Illness);
        sim.State.Economy.SetStock(ResourceType.Medicine, 2);
        sim.Run(60);
        Assert.Equal(Illness.AcuteRadiation, c.Illness);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.NoMedicine);

        sim.State.Economy.SetStock(ResourceType.Medicine, 5);
        sim.Run(60);
        Assert.Equal(Illness.None, c.Illness);
        Assert.Equal(2, sim.State.Economy.Stock(ResourceType.Medicine), 6);
        var day = sim.State.Config.Balance.DaySeconds;
        Assert.InRange(c.Convalescence, day * 2 - 60, day * 2);
        Assert.True(c.Radiation < 0.1);
        sim.Run(day);
        Assert.Equal(JobType.Rest, c.Job);
        sim.Run(day + 5);
        Assert.False(HealthSystem.Bedridden(sim.State, c));
    }

    [Fact]
    public void Without_treatment_the_acute_sickness_kills()
    {
        var sim = WithSupplies();
        sim.State.Economy.SetStock(ResourceType.Medicine, 0);
        var c = sim.State.Colonists[0];
        c.Radiation = 1;
        sim.Run(26 * 60);
        Assert.DoesNotContain(c, sim.State.Colonists);
        Assert.Equal("AcuteRadiation", sim.DrainEvents().Single(e => e.Type == SimEventType.ColonistDied && e.Text == c.Name).Detail);
    }

    [Fact]
    public void Radiation_and_illnesses_lower_performance()
    {
        var sim = TestGame.Clean();
        var c = sim.State.Colonists[0];
        Assert.Equal(1, ColonistSystem.Efficiency(sim.State, c), 6);
        c.Radiation = 0.625;
        Assert.Equal(0.5, ColonistSystem.Efficiency(sim.State, c), 6);
        c.Radiation = 0;
        c.Illness = Illness.Cold;
        Assert.Equal(0.7, ColonistSystem.Efficiency(sim.State, c), 6);
    }

    [Fact]
    public void Infections_come_from_the_air_outdoors_and_pure_oxygen_heals_them()
    {
        var sim = WithSupplies();
        sim.State.Economy.SetStock(ResourceType.Medicine, 0);
        var seen = new HashSet<string>();
        for (var i = 0; i < 90 && seen.Count < 2; i++)
        {
            foreach (var c in sim.State.Colonists)
            {
                (c.Illness, c.Health, c.Radiation, c.Oxygen, c.DecisionTimer) = (Illness.None, 100, 0.8, 1, 1e9);
                sim.PlaceAt(c, 14, 0);
            }
            sim.Run(30);
            seen.UnionWith(sim.DrainEvents().Where(e => e.Type == SimEventType.ColonistFellIll && e.Detail.EndsWith("Infection")).Select(e => e.Detail));
        }
        Assert.Equal(2, seen.Count);

        sim.Finished("oxygen_pump", 3, 1);
        foreach (var c in sim.State.Colonists) (c.Illness, c.Radiation, c.DecisionTimer) = (Illness.None, 0, 0);
        var patient = sim.State.Colonists[0];
        patient.Illness = Illness.LungInfection;
        sim.Run(330);
        Assert.Equal(Illness.None, patient.Illness);
    }

    [Fact]
    public void Colds_and_sprains_heal_on_their_own()
    {
        var sim = WithSupplies();
        var (cold, sprain) = (sim.State.Colonists[0], sim.State.Colonists[1]);
        (cold.Illness, sprain.Illness) = (Illness.Cold, Illness.Sprain);
        sim.Run(20);
        Assert.False(HealthSystem.Bedridden(sim.State, cold));
        Assert.Equal(JobType.Rest, sprain.Job);
        sim.Run(300);
        Assert.Equal((Illness.None, Illness.None), (cold.Illness, sprain.Illness));
        Assert.Equal(10, sim.State.Economy.Stock(ResourceType.Medicine));
    }

    [Fact]
    public void A_diet_without_meat_ends_in_malnutrition_and_the_laboratory_prevents_it()
    {
        var sim = WithSupplies();
        foreach (var c in sim.State.Colonists) c.Protein = 0.05;
        sim.Run(240);
        Assert.All(sim.State.Colonists, c => Assert.Equal(Illness.Malnutrition, c.Illness));

        var lab = sim.Finished("laboratory", 3, 1);
        sim.Run(60);
        Assert.Equal(BuildingStatus.Working, lab.Status);
        Assert.True(sim.State.Stats.Produced[ResourceType.Meat] > 1);
        sim.State.Economy.SetStock(ResourceType.Meat, 100);
        sim.Run(14 * 60);
        Assert.All(sim.State.Colonists, c => Assert.NotEqual(Illness.Malnutrition, c.Illness));
        Assert.Equal(0, sim.State.Stats.Deaths);
    }

    [Fact]
    public void An_airlock_refills_the_suits_sooner_than_the_shelter()
    {
        var sim = WithSupplies();
        sim.Finished("airlock", 3, 1);
        var (a, b) = (sim.State.Colonists[0], sim.State.Colonists[1]);
        (a.Oxygen, b.Oxygen) = (0, 0);
        for (var i = 0; i < 40; i++)
        {
            sim.PlaceAt(a, 4, 2);
            sim.PlaceAt(b, 0, 0);
            sim.Tick();
        }
        Assert.True(a.Oxygen > b.Oxygen * 3, $"{a.Oxygen} {b.Oxygen}");
    }

    [Fact]
    public void The_security_centre_calls_people_back_before_it_is_too_late()
    {
        var sim = WithSupplies();
        var before = HealthSystem.WithdrawAt(sim.State);
        sim.Finished("security_center", 3, 1);
        sim.State.Colonists[0].Role = Role.Guard;
        sim.Run(30);
        Assert.Equal(1, sim.State.GuardsOnDuty);
        Assert.True(HealthSystem.WithdrawAt(sim.State) < before);
        var c = sim.Of(Role.Decontaminator);
        c.Radiation = 0.7;
        sim.Run(5);
        Assert.True(c is { Withdrawn: true, Job: JobType.Rest });
    }
}
