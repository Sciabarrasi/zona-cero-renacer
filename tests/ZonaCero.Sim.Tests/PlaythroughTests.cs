using Xunit.Abstractions;
using ZonaCero.Sim.Automation;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>Plays the way a beginner would, with the tutorial, and without a single reward: they must never be needed to go on.</summary>
public abstract class PlaythroughTests(ITestOutputHelper output, Difficulty difficulty)
{
    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    public void The_colony_grows_even_without_the_rewards_of_the_missions(ulong seed) => Play(output, difficulty, seed, 35);

    /// <summary>The real data with every reward taken away.</summary>
    private static readonly Config.GameConfig Unrewarded = Config.GameConfigLoader.Load(name => name != "objectives.json" ? TestGame.ReadData(name)
        : System.Text.RegularExpressions.Regex.Replace(TestGame.ReadData(name), """, "reward": \{[^}]*\}""", ""));

    internal static void Play(ITestOutputHelper output, Difficulty difficulty, ulong seed, int minutes)
    {
        Assert.All(Unrewarded.Objectives, o => Assert.Empty(o.Reward));
        var sim = Simulation.NewGame(Unrewarded, seed, difficulty, tutorial: true);
        var bot = new Autopilot(sim);
        var times = new Dictionary<string, double>();
        for (var second = 0; second < minutes * 60; second++)
        {
            bot.Act();
            sim.Run(1);
            // One step at a time and then, until quite late, something for now, for later and for the story.
            var active = ObjectiveSystem.Active(sim.State).ToList();
            if (sim.State.Tutorial) Assert.Single(active);
            else if (sim.State.Grid.ReclaimedPercent < 50) Assert.Equal(3, active.Select(o => o.Track).Distinct().Count());
            foreach (var e in sim.DrainEvents())
                if (e.Type is SimEventType.TutorialStepDone or SimEventType.MissionsOpened or SimEventType.AlarmGiven or SimEventType.ObjectiveCompleted or SimEventType.ColonistDied or SimEventType.ColonistFellIll or SimEventType.RaidSpotted or SimEventType.RaidRepelled or SimEventType.RaidStole or SimEventType.ColonistsArrived)
                {
                    times.TryAdd(e.Type == SimEventType.MissionsOpened ? "missions" : e.Text, sim.State.Seconds / 60);
                    output.WriteLine($"{sim.State.Seconds / 60,5:0.0} min  {e.Type} {e.Text} {e.Detail}");
                }
        }
        output.WriteLine($"pop {sim.State.Colonists.Count}  reclaimed {sim.State.Grid.ReclaimedPercent:0.0} %  buildings {sim.State.Buildings.Count}"
            + $"  max radiation {sim.State.Colonists.Max(c => c.Radiation):0.00}  mean {sim.State.Colonists.Average(c => c.Radiation):0.00}  stability {sim.State.Stability:0}");
        foreach (var type in Economy.Types)
            output.WriteLine($"{type}: {sim.State.Economy.Stock(type):0}/{sim.State.Economy.Capacity(type):0} ({sim.State.Economy.Flows.PerMinute(type):+0.0;-0.0}/min)");

        var stats = sim.State.Stats;
        output.WriteLine($"injuries {stats.Injuries}  illnesses {stats.Illnesses}  repelled {stats.RaidsRepelled}  robberies {stats.Robberies}  treatments {stats.Treatments}  repairs {stats.Repairs}  ore {stats.OreDelivered:0}  measured {100.0 * sim.State.Grid.MeasuredCount / sim.State.Grid.OpenCount:0} %");
        output.WriteLine(string.Join("  ", sim.State.Colonists.GroupBy(c => c.Role).Select(g => $"{g.Key} {g.Count()}")));
        output.WriteLine(string.Join("  ", sim.State.Colonists.GroupBy(c => c.Job).Select(g => $"{g.Key} {g.Count()}")));
        output.WriteLine(string.Join("  ", sim.State.Buildings.Where(b => !b.Def.DragPlace).GroupBy(b => (b.Def.Id, b.Status)).Select(g => $"{g.Key} {g.Count()}")));

        Assert.Equal(0, sim.State.Stats.Deaths);
        // The smaller the crew, the longer everything takes.
        var slack = difficulty switch { Difficulty.Easy => 1, Difficulty.Normal => 1.4, _ => 1.7 };
        // Whoever raises the base before cleaning the whole site has already learnt what the tutorial teaches.
        Assert.True(times.GetValueOrDefault("clean_site", times["missions"]) < 5 * slack, "The first steps must be quick");
        Assert.True(times["missions"] < 9 * slack, "The tutorial must not drag on");
        Assert.True(times["secure_water"] < 8 * slack, "Water must come before supplies run out");
        Assert.True(times["secure_food"] < 8 * slack, "Food must come before supplies run out");
        Assert.True(times["build_housing"] < 10 * slack, "Nobody should sleep in the open for long");
        Assert.True(times["first_group"] < 16 * slack, "The first group is the reward of the tutorial");
        Assert.True(sim.State.Colonists.Count >= 14);
        if (minutes >= 120) Assert.Contains("reclaim_sector", times.Keys);
    }
}

// In classes of their own so that they run at the same time.
public class EasyPlaythroughTests(ITestOutputHelper output) : PlaythroughTests(output, Difficulty.Easy);

public class NormalPlaythroughTests(ITestOutputHelper output) : PlaythroughTests(output, Difficulty.Normal);

public class HardPlaythroughTests(ITestOutputHelper output) : PlaythroughTests(output, Difficulty.Hard);

/// <summary>Also with one person per speciality.</summary>
public class LongHardPlaythroughTests(ITestOutputHelper output)
{
    [Fact]
    public void The_whole_sector_can_be_reclaimed_by_a_small_crew() => PlaythroughTests.Play(output, Difficulty.Hard, 1, 120);
}

public class LongPlaythroughTests(ITestOutputHelper output)
{
    [Fact]
    public void The_whole_sector_can_be_reclaimed_in_two_hours() => PlaythroughTests.Play(output, Difficulty.Easy, 7, 120);
}
