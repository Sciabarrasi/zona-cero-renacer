using Xunit.Abstractions;
using ZonaCero.Sim.Automation;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>Plays the way a beginner would, following the objectives, to check that they can be achieved in time.</summary>
public class PlaythroughTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1UL, 30)]
    [InlineData(2UL, 30)]
    [InlineData(3UL, 30)]
    [InlineData(4UL, 75)]
    public void Following_the_objectives_leads_to_a_growing_colony(ulong seed, int minutes)
    {
        var sim = TestGame.New(seed);
        var bot = new Autopilot(sim);
        var times = new Dictionary<string, double>();
        for (var second = 0; second < minutes * 60; second++)
        {
            bot.Act();
            sim.Run(1);
            if (sim.State.Grid.ReclaimedPercent < 60) Assert.Equal(3, ObjectiveSystem.Active(sim.State).Count());
            foreach (var e in sim.DrainEvents())
                if (e.Type is SimEventType.ObjectiveCompleted or SimEventType.ColonistDied)
                {
                    times.TryAdd(e.Text, sim.State.Seconds / 60);
                    output.WriteLine($"{sim.State.Seconds / 60,5:0.0} min  {e.Type} {e.Text} {e.Detail}");
                }
        }
        output.WriteLine($"pop {sim.State.Colonists.Count}  reclaimed {sim.State.Grid.ReclaimedPercent:0.0} %  buildings {sim.State.Buildings.Count}"
            + $"  max dose {sim.State.Colonists.Max(c => c.Dose):0}");
        foreach (var type in Economy.Types)
            output.WriteLine($"{type}: {sim.State.Economy.Stock(type):0}/{sim.State.Economy.Capacity(type):0} ({sim.State.Economy.Flows.PerMinute(type):+0.0;-0.0}/min)");

        Assert.Equal(0, sim.State.Stats.Deaths);
        Assert.True(times["clean_five"] < 2, "The first steps must be quick");
        Assert.True(times["secure_water"] < 8, "Water must come before supplies run out");
        Assert.True(times["secure_food"] < 9, "Food must come before supplies run out");
        Assert.True(times["first_group"] < 15, "The first group is the reward of the tutorial");
        Assert.True(sim.State.Colonists.Count >= 8);
        if (minutes >= 75) Assert.Contains("reclaim_sector", times.Keys);
    }
}
