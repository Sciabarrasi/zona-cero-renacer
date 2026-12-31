using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Sim.Tests;

/// <summary>The tutorial, the moment when the missions open, and the alarm of the security centre.</summary>
public class GuidanceTests
{
    private static readonly string[] Essentials = ["solar_panel", "well", "oxygen_pump", "greenhouse", "housing", "workshop", "landing_pad"];

    /// <summary>With everything essential working, and nothing else.</summary>
    private static void RaiseBase(Simulation sim)
    {
        var x = 6;
        foreach (var id in Essentials)
        {
            sim.Finished(id, x, 8);
            x += TestGame.Config.Building(id).Width; // Touching, so that everything is connected.
        }
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        sim.State.Economy.SetStock(ResourceType.Water, 40);
    }

    [Fact]
    public void The_tutorial_goes_from_the_crate_to_the_building_site()
    {
        var sim = Simulation.NewGame(TestGame.Config, 42, Difficulty.Normal, tutorial: true);
        var (state, sector) = (sim.State, sim.State.Sector);
        string Now() => ObjectiveSystem.Active(state).Single().Id;
        Assert.Equal("open_crate", Now());
        sim.OpenCrate(state.Buildings.Single(b => b.Def.Crate).Id);
        sim.Run(1);
        Assert.Equal("measure_site", Now());

        var (x, y) = (sector.StartX + sector.Site.Dx, sector.StartY + sector.Site.Dy);
        Assert.Equal(4, sim.OrderSurvey(x, y, x + sector.Site.Width - 1, y + sector.Site.Height - 1, true));
        sim.Run(150);
        Assert.Equal("clean_site", Now());
        sim.MarkForCleaning(x, y, x + sector.Site.Width - 1, y + sector.Site.Height - 1, true);
        sim.Run(150);
        Assert.Equal("secure_power", Now());
        Assert.All(ObjectiveSystem.Steps(state), step => Assert.Empty(step.Reward));
    }

    [Fact]
    public void What_is_done_ahead_of_its_step_counts()
    {
        var sim = Simulation.NewGame(TestGame.Settled, 42, Difficulty.Easy, tutorial: true);
        sim.OpenCrate(sim.State.Buildings.Single(b => b.Def.Crate).Id);
        sim.Run(1);
        Assert.Contains("secure_power", sim.State.CompletedObjectives); // The generator of the shelter.
        Assert.Equal("measure_site", ObjectiveSystem.Active(sim.State).Single().Id);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_missions_wait_until_the_base_stands_with_the_tutorial_or_without_it(bool tutorial)
    {
        var sim = TestGame.Clean();
        sim.State.Tutorial = tutorial;
        sim.Run(1);
        Assert.False(ObjectiveSystem.MissionsOpen(sim.State));
        Assert.Equal(tutorial ? 1 : 0, ObjectiveSystem.Active(sim.State).Count());

        RaiseBase(sim);
        sim.DrainEvents();
        sim.Run(20); // The botanist has to get there.
        Assert.True(ObjectiveSystem.MissionsOpen(sim.State), string.Join(" ", sim.State.Buildings.Select(b => $"{b.Def.Id}:{b.Status}:{b.Connected}")) + " / " + string.Join(" ", sim.State.CompletedObjectives));
        Assert.False(sim.State.Tutorial);
        Assert.Single(sim.DrainEvents(), e => e.Type == SimEventType.MissionsOpened);
        // Several to choose from, one for later and the story.
        Assert.Equal(TestGame.Config.Balance.Missions.ShortAtOnce, ObjectiveSystem.Active(sim.State).Count(o => o.Track == ObjectiveTrack.Short));
        Assert.Contains(ObjectiveSystem.Active(sim.State), o => o.Id == "first_group");

        // Losing a building later does not take them away.
        sim.Demolish(sim.State.Buildings.Find(b => b.Def.Id == "housing")!.Id);
        sim.Run(3);
        Assert.True(ObjectiveSystem.MissionsOpen(sim.State));
    }

    [Fact]
    public void A_mission_that_is_not_the_first_of_the_list_can_be_done_first()
    {
        var sim = TestGame.Clean();
        RaiseBase(sim);
        sim.Run(20);
        var second = ObjectiveSystem.Active(sim.State).Where(o => o.Track == ObjectiveTrack.Short).ElementAt(1);
        var scrap = sim.State.Economy.Stock(ResourceType.Scrap);
        Assert.Equal("energy_collector", second.Subject);
        sim.State.Economy.SetStock(ResourceType.Scrap, 60);
        sim.Finished("energy_collector", -8, 8);
        sim.Run(2);
        Assert.Contains(second.Id, sim.State.CompletedObjectives);
        Assert.DoesNotContain("store_water", sim.State.CompletedObjectives);
    }

    [Fact]
    public void The_tutorial_can_be_skipped()
    {
        var sim = Simulation.NewGame(TestGame.Config, 42, Difficulty.Normal, tutorial: true);
        sim.SkipTutorial();
        sim.Run(2);
        Assert.Empty(ObjectiveSystem.Active(sim.State));
    }

    // ---- The alarm ----

    private static Simulation WithSecurity(int guards = 0)
    {
        var sim = TestGame.Clean();
        sim.Finished("security_center", -2, 3);
        foreach (var c in sim.State.Colonists) (c.Rest, c.Nutrition) = (1, 1);
        foreach (var c in sim.State.Colonists.Where(c => c.Role != Role.Technician).Take(guards)) c.Role = Role.Guard;
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        sim.State.Economy.SetStock(ResourceType.Water, 50);
        sim.State.Economy.SetStock(ResourceType.Food, 60);
        return sim;
    }

    private static bool Indoors(Simulation sim, Colonist c) => HealthSystem.IsIndoors(sim.State, ColonistSystem.CellOf(sim.State, c));

    [Fact]
    public void There_is_no_alarm_without_a_security_centre()
    {
        var sim = TestGame.Clean();
        Assert.Equal(Refusal.NoAlarm, sim.SetAlarm(AlarmLevel.Yellow).Refusal);
        var center = sim.Finished("security_center", -2, 3);
        Assert.True(sim.SetAlarm(AlarmLevel.Yellow).Ok);
        sim.Demolish(center.Id);
        sim.Run(1);
        Assert.Equal(AlarmLevel.None, sim.State.Alarm);
    }

    [Fact]
    public void The_first_security_centre_is_announced_once()
    {
        var sim = WithSecurity();
        sim.State.Buildings.RemoveAll(b => b.Def.Id == "security_center");
        sim.State.OnBuildingsChanged();
        foreach (var dx in new[] { 4, 11 })
        {
            Assert.True(sim.Place(TestGame.Config.Building("security_center"), sim.State.Sector.StartX + dx, sim.State.Sector.StartY + 4).Ok);
            sim.DrainEvents();
            sim.Run(120);
            Assert.Equal(dx == 4 ? 1 : 0, sim.DrainEvents().Count(e => e.Type == SimEventType.AlarmReady));
        }
    }

    [Theory]
    [InlineData(AlarmLevel.Yellow)]
    [InlineData(AlarmLevel.Orange)]
    [InlineData(AlarmLevel.Red)]
    public void Everybody_runs_indoors_and_goes_back_to_work_afterwards(AlarmLevel level)
    {
        double SecondsToShelter(bool running)
        {
            var sim = WithSecurity();
            var i = 0;
            foreach (var c in sim.State.Colonists) sim.PlaceAt(c, 22 + i++ % 3, 10 + i % 4);
            if (running) Assert.True(sim.SetAlarm(level).Ok);
            else foreach (var c in sim.State.Colonists) (c.Oxygen, c.OutOfOxygen) = (0.2, true); // Going back for air is done walking.
            for (var s = 1; s < 60; s++)
            {
                sim.Run(1);
                if (sim.State.Colonists.All(c => Indoors(sim, c))) return s;
            }
            return 60;
        }
        Assert.True(SecondsToShelter(true) < SecondsToShelter(false) * 0.8);

        var sim = WithSecurity();
        var grid = sim.State.Grid;
        for (var x = 20; x < 30; x++) grid.Ground[sim.StartCell(x, 5)] = 20;
        sim.MarkForCleaning(sim.State.Sector.StartX + 20, sim.State.Sector.StartY + 5, sim.State.Sector.StartX + 29, sim.State.Sector.StartY + 5, true);
        sim.Run(12);
        Assert.Contains(sim.State.Colonists, c => c.Job == JobType.Clean);
        sim.SetAlarm(level);
        sim.Run(15);
        Assert.All(sim.State.Colonists, c => Assert.True(Indoors(sim, c)));
        Assert.Equal(sim.State.Colonists.Count, AlarmSystem.Sheltered(sim.State));
        if (level == AlarmLevel.Red) Assert.DoesNotContain(sim.State.Colonists, c => c.Job == JobType.Operate);
        sim.SetAlarm(AlarmLevel.None);
        sim.Run(12);
        Assert.DoesNotContain(sim.State.Colonists, c => c.Job == JobType.Shelter);
        Assert.Contains(sim.State.Colonists, c => c.Job == JobType.Clean);
    }

    [Fact]
    public void The_yellow_alarm_keeps_the_rain_off_people_and_lifts_itself()
    {
        double Radiation(bool alarm)
        {
            var sim = WithSecurity();
            foreach (var cell in sim.State.Grid.CellsWithin(sim.StartCell(24, 5), 6)) sim.State.Grid.Ground[cell] = 1.5;
            sim.MarkForCleaning(sim.State.Sector.StartX + 18, sim.State.Sector.StartY - 1, sim.State.Sector.StartX + 30, sim.State.Sector.StartY + 11, true);
            sim.State.Rain.NextIn = TestGame.Config.Balance.Rain.WarningSeconds + 5;
            sim.Run(6);
            Assert.Equal(AlarmLevel.Yellow, AlarmSystem.Suggested(sim.State));
            if (alarm) sim.SetAlarm(AlarmLevel.Yellow);
            var worst = 0.0;
            for (var s = 0; s < TestGame.Config.Balance.Rain.WarningSeconds + 20 + TestGame.Config.Balance.Rain.DurationSeconds; s++)
            {
                sim.Run(1);
                if (sim.State.Rain.Active && alarm) Assert.Equal(AlarmLevel.Yellow, sim.State.Alarm);
                worst = Math.Max(worst, sim.State.Colonists.Max(c => c.Radiation));
            }
            Assert.False(sim.State.Rain.Active);
            Assert.Equal(AlarmLevel.None, sim.State.Alarm);
            return worst;
        }
        var (warned, surprised) = (Radiation(alarm: true), Radiation(alarm: false));
        Assert.True(warned < surprised * 0.6, $"{warned} against {surprised}");
    }

    [Fact]
    public void The_orange_alarm_locks_the_stores_and_keeps_the_guards_at_their_posts()
    {
        double Stolen(bool alarm)
        {
            var sim = WithSecurity();
            sim.State.Economy.SetStock(ResourceType.Scrap, 100);
            sim.State.Raid.NextIn = 5;
            sim.Run(6);
            Assert.Equal(AlarmLevel.Orange, AlarmSystem.Suggested(sim.State));
            if (alarm) sim.SetAlarm(AlarmLevel.Orange);
            for (var s = 0; s < 120 && sim.State.Stats.Robberies == 0; s++) sim.Run(1);
            return 100 - sim.State.Economy.Stock(ResourceType.Scrap);
        }
        Assert.Equal(25, Stolen(alarm: false), 6);
        Assert.Equal(10, Stolen(alarm: true), 6);

        var guarded = WithSecurity(guards: 2);
        guarded.State.Economy.SetStock(ResourceType.Weapons, 4);
        guarded.State.Raid.NextIn = 5;
        guarded.Run(6);
        guarded.SetAlarm(AlarmLevel.Orange);
        guarded.Run(15);
        Assert.Equal(2, guarded.State.GuardsOnDuty);
        guarded.Run(100);
        Assert.Equal(1, guarded.State.Stats.RaidsRepelled);
        Assert.Equal(AlarmLevel.None, guarded.State.Alarm);
    }

    [Fact]
    public void A_long_alarm_starves_nobody()
    {
        var sim = WithSecurity();
        sim.SetAlarm(AlarmLevel.Red);
        for (var i = 0; i < 12 * 60; i++)
        {
            sim.State.Economy.SetStock(ResourceType.Food, 60);
            sim.State.Economy.SetStock(ResourceType.Water, 50);
            sim.Run(1);
        }
        Assert.Equal(AlarmLevel.Red, sim.State.Alarm);
        Assert.Equal(0, sim.State.Stats.Deaths);
        Assert.All(sim.State.Colonists, c => Assert.True(c.Nutrition > 0));
    }

    [Fact]
    public void The_alarm_and_the_tutorial_are_saved_and_older_games_have_neither()
    {
        var sim = WithSecurity();
        sim.State.Tutorial = true;
        sim.State.Rain.NextIn = 20;
        sim.SetAlarm(AlarmLevel.Yellow);
        sim.Run(3);
        var json = SaveSerializer.Serialize(SaveData.Capture(sim.State, DateTime.UnixEpoch));
        var copy = SaveSerializer.Deserialize(json).Restore(TestGame.Settled);
        Assert.Equal((true, AlarmLevel.Yellow, true), (copy.State.Tutorial, copy.State.Alarm, copy.State.AlarmServed));

        var old = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        old["format"] = 5;
        foreach (var name in new[] { "tutorial", "alarm", "alarmServed" }) old.Remove(name);
        var restored = SaveSerializer.Deserialize(old.ToJsonString()).Restore(TestGame.Settled);
        Assert.Equal((false, AlarmLevel.None, false), (restored.State.Tutorial, restored.State.Alarm, restored.State.AlarmServed));
    }
}
