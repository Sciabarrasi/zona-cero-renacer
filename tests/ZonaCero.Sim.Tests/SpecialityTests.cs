using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Measuring, mining, medicine, rain and repairs.</summary>
public class SpecialityTests
{
    /// <summary>Seconds until a team measures one block, once everyone is in place.</summary>
    private static double SecondsToMeasure(int team)
    {
        var sim = TestGame.Clean();
        var grid = sim.State.Grid;
        foreach (var c in sim.State.Colonists) c.Role = Role.Medic;
        foreach (var c in sim.State.Colonists.Take(team)) c.Role = Role.Dosimetrist;
        for (var y = 72; y < 81; y++) Array.Fill(grid.Measured, false, grid.Index(54, y), 9);
        Assert.Equal(1, sim.OrderSurvey(58, 76, 58, 76, true));
        double seconds = 0, first = -1;
        for (; sim.State.Surveys.Count > 0 && seconds < 300; seconds += 0.1)
        {
            sim.Tick();
            if (first < 0 && sim.State.Colonists.Count(c => c.Job == JobType.Measure && c.Arrived) == team) first = seconds;
        }
        Assert.All(Enumerable.Range(72, 9), y => Assert.True(grid.Measured[grid.Index(54, y)]));
        Assert.True(first >= 0);
        return seconds;
    }

    [Fact]
    public void The_bigger_the_team_the_faster_it_measures()
    {
        double one = SecondsToMeasure(1), two = SecondsToMeasure(2), four = SecondsToMeasure(4);
        Assert.True(two < one * 0.7, $"{one} {two} {four}");
        Assert.True(four < two * 0.8, $"{one} {two} {four}");
        Assert.Equal(1, SurveySystem.TeamSpeed(1, 1, 0.25));
        Assert.Equal(2.5, SurveySystem.TeamSpeed(2, 2, 0.25));
        Assert.Equal(7, SurveySystem.TeamSpeed(4, 4, 0.25));
    }

    [Fact]
    public void Without_dosimetrists_nothing_is_measured()
    {
        var sim = TestGame.New();
        foreach (var c in sim.State.Colonists) c.Role = Role.Technician;
        var before = sim.State.Grid.MeasuredCount;
        Assert.True(sim.OrderSurvey(70, 60, 80, 70, true) > 0);
        sim.Run(60);
        Assert.Equal(before, sim.State.Grid.MeasuredCount);
        sim.OrderSurvey(0, 0, 119, 119, false);
        Assert.Empty(sim.State.Surveys);
    }

    [Fact]
    public void The_mountains_take_up_a_good_part_of_every_map_and_leave_passes_between_them()
    {
        for (ulong seed = 1; seed <= 20; seed++)
        {
            var sim = TestGame.New(seed);
            var grid = sim.State.Grid;
            Assert.DoesNotContain(sim.State.Buildings, b => b.Def.Mine);
            Assert.InRange(grid.Rock.Count(r => r) / (double)grid.Count, 0.2, 0.42);
            // Room for a base to begin with, and mountains at hand to mine.
            var near = grid.CellsWithin(sim.StartCell(), sim.State.Sector.Mountains.NearRadius).ToList();
            Assert.InRange(near.Count(c => !grid.Rock[c]) / (double)near.Count, 0.6, 0.94);
            var site = sim.State.Sector.Site;
            for (var i = 0; i < site.Width * site.Height; i++) Assert.False(grid.Rock[sim.StartCell(site.Dx + i % site.Width, site.Dy + i / site.Width)]);
            // All of this side of the river can be reached on foot, without crossing them.
            var home = Enumerable.Range(0, grid.Count).Where(c => grid.Zone[c] == sim.State.HomeZone).ToList();
            foreach (var goal in grid.Hotspots.Select(h => h.Cell).Where(home.Contains).Append(home[0]).Append(home[^1]))
            {
                var path = new Pathfinder().Find(sim.State, sim.StartCell(), goal);
                Assert.NotEmpty(path);
                Assert.DoesNotContain(path, cell => !grid.IsLand(cell));
            }
        }
    }

    [Fact]
    public void No_two_games_have_the_same_mountains()
    {
        var maps = Enumerable.Range(1, 20).Select(seed => TestGame.New((ulong)seed).State.Grid.Rock).ToList();
        Assert.Equal(maps[0], TestGame.New(1).State.Grid.Rock);
        for (var i = 0; i < maps.Count; i++)
            for (var j = 0; j < i; j++)
            {
                // Rock in both, out of the rock in any of them: with chance alone it would be about a fifth.
                var both = maps[i].Zip(maps[j]).Count(p => p.First && p.Second);
                var any = maps[i].Zip(maps[j]).Count(p => p.First || p.Second);
                Assert.True(both < any * 0.45, $"{j + 1} and {i + 1}: {both} of {any}");
            }
        // Nor are they a ring around the camp, always at the same distance.
        var share = maps.Select(m => TestGame.New(1).State.Grid is var g ? g.CellsWithin(g.Index(58, 62), 30).Where(c => g.Distance(c, g.Index(58, 62)) > 22).Average(c => m[c] ? 1.0 : 0) : 0).ToList();
        Assert.True(share.Max() - share.Min() > 0.2, $"{share.Min():0.00} {share.Max():0.00}");
    }

    [Fact]
    public void Miners_bring_the_ore_to_the_base_and_the_workshop_turns_it_into_zirconium()
    {
        var sim = TestGame.Clean();
        sim.Finished("workshop", 3, 1);
        sim.WithMine();
        sim.State.Economy.SetStock(ResourceType.Zirconium, 0);
        sim.Run(180);
        Assert.True(sim.State.Stats.OreDelivered >= 8);
        Assert.True(sim.State.Stats.Produced[ResourceType.Zirconium] > 1);
    }

    [Fact]
    public void A_broken_bone_needs_a_medic_and_a_supply()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Medicine, 0);
        var miner = sim.Of(Role.Miner);
        miner.Illness = Illness.Fracture;
        sim.Run(40);
        Assert.True(miner is { Illness: Illness.Fracture, Job: JobType.Rest });

        sim.State.Economy.SetStock(ResourceType.Medicine, 10);
        sim.Run(60);
        Assert.Equal(Illness.None, miner.Illness);
        Assert.Equal(9, sim.State.Economy.Stock(ResourceType.Medicine), 6);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.ColonistTreated);
    }

    [Fact]
    public void Accidents_happen_only_in_the_mine()
    {
        var sim = TestGame.Clean();
        foreach (var side in new[] { 0, 1, 2 }) sim.WithMine(side);
        sim.State.Economy.SetStock(ResourceType.Water, 1e6);
        sim.State.Economy.SetStock(ResourceType.Food, 1e6);
        foreach (var c in sim.State.Colonists.Where(c => c.Role != Role.Medic)) c.Role = Role.Miner;
        for (var i = 0; i < 20 * 60; i++)
        {
            sim.State.Economy.SetStock(ResourceType.Ore, 0);
            sim.Run(1);
            foreach (var e in sim.DrainEvents().Where(e => e is { Type: SimEventType.ColonistFellIll, Detail: nameof(Illness.Fracture) }))
                Assert.True(sim.State.BuildingAt(e.Cell) is { Def.Mine: true });
        }
        Assert.InRange(sim.State.Stats.Injuries, 1, 20);
        Assert.Equal(0, sim.State.Stats.Deaths);
    }

    [Fact]
    public void Only_medics_make_medicine_unless_there_are_none_left()
    {
        var sim = TestGame.Clean();
        var workshop = sim.Finished("laboratory", 3, 1);
        sim.RemoveFurniture(workshop.Id, 0);
        sim.Furnished(workshop, "medicine_bench");
        sim.State.Economy.SetStock(ResourceType.Herbs, 20);
        var medic = sim.Of(Role.Medic);
        // There is a medic, but asleep: nobody takes over.
        medic.Convalescence = 1000;
        sim.Run(30);
        Assert.Equal(BuildingStatus.NoWorkers, workshop.Status);
        Assert.Equal(10, sim.State.Economy.Stock(ResourceType.Medicine));

        // Without any, a technician does it at half speed.
        medic.Role = Role.Miner;
        sim.Run(30);
        Assert.Equal(BuildingStatus.Working, workshop.Status);
        Assert.InRange(workshop.Efficiency, 0.2, 0.5);
        sim.State.Economy.SetStock(ResourceType.Medicine, 10);

        sim.State.Colonists[0].Role = Role.Medic;
        sim.Run(60);
        Assert.True(sim.State.Economy.Stock(ResourceType.Medicine) > 10);
    }

    [Fact]
    public void Rain_dirties_the_ground_and_damages_electrical_equipment()
    {
        var sim = TestGame.Clean();
        var panel = sim.Finished("solar_panel", 3, 1);
        var cell = sim.StartCell(12);
        sim.State.Rain.NextIn = 5;
        sim.Run(10);
        Assert.True(sim.State.Rain.Active);
        Assert.True(RadiationSystem.DoseInside(sim.State, cell) >= 6);
        Assert.Equal(0, RadiationSystem.DoseInside(sim.State, sim.StartCell()), 6);
        sim.Run(60);
        Assert.False(sim.State.Rain.Active);
        Assert.True(sim.State.Grid.Ground[cell] > 0.1);
        Assert.True(panel.Condition < 0.9);
        Assert.Equal(1, sim.State.Buildings.Single(b => b.Def.Id == "shelter").Condition);
        var types = sim.DrainEvents().Select(e => e.Type).ToList();
        Assert.Contains(SimEventType.RainStarted, types);
        Assert.Contains(SimEventType.RainEnded, types);
    }

    [Fact]
    public void Technicians_repair_with_spare_parts()
    {
        var sim = TestGame.Clean();
        var panel = sim.Finished("oxygen_pump", 3, 1);
        panel.Condition = 0;
        sim.State.Economy.SetStock(ResourceType.Spares, 0);
        sim.Run(30);
        Assert.Equal(BuildingStatus.Broken, panel.Status);
        Assert.Contains(sim.Alerts, a => a.Type == AlertType.NoSpares);

        sim.State.Economy.SetStock(ResourceType.Spares, 2);
        sim.Run(40);
        Assert.True(panel.Condition > 0.9);
        Assert.Equal(1, sim.State.Economy.Stock(ResourceType.Spares));
        Assert.Equal(BuildingStatus.Working, panel.Status);
    }
}
