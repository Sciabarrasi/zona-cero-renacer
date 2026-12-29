using Xunit.Abstractions;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Plays the way a beginner would, following the objectives, to check that they can be achieved in time.</summary>
public class PlaythroughTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData(1UL)]
    [InlineData(2UL)]
    [InlineData(3UL)]
    [InlineData(4UL)]
    public void Following_the_objectives_leads_to_a_growing_colony(ulong seed)
    {
        var sim = TestGame.New(seed);
        var bot = new Bot(sim);
        var times = new Dictionary<string, double>();
        for (var second = 0; second < 30 * 60; second++)
        {
            bot.Act();
            sim.Run(1);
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
    }

    private sealed class Bot(Simulation sim)
    {
        private readonly (string Id, int Count)[] _plan =
        [
            ("waste_store", 1), ("well", 1), ("greenhouse", 1), ("solar_panel", 1), ("workshop", 1), ("housing", 1),
            ("scrapyard", 1), ("compactor", 1), ("solar_panel", 2), ("pine", 10), ("well", 2), ("greenhouse", 2),
            ("housing", 2), ("solar_panel", 3), ("depot", 1), ("waste_store", 2), ("housing", 3),
        ];

        private GameState State => sim.State;

        public void Act()
        {
            var grid = State.Grid;
            // Measure in a ring around the camp, one spot per second.
            var turn = (int)State.Seconds % 60;
            if (grid.MeasuredCount < grid.Count * 0.6)
            {
                var angle = turn * Math.PI / 6;
                var radius = 5 + State.Seconds / 15 % 15;
                sim.Measure(Clamp(State.Sector.StartX + Math.Cos(angle) * radius), Clamp(State.Sector.StartY + Math.Sin(angle) * radius));
            }

            if (State.Seconds > 120)
            {
                var r = Math.Min(20, 6 + (int)(State.Seconds / 90));
                sim.MarkForCleaning(State.Sector.StartX - r, State.Sector.StartY - r, State.Sector.StartX + r, State.Sector.StartY + r, true);
            }

            foreach (var (id, count) in _plan)
            {
                if (State.CountOf(id) >= count) continue;
                TryBuild(State.Config.Building(id));
                break;
            }
            CleanNearest();
        }

        private int Clamp(double v) => Math.Clamp((int)v, 0, State.Grid.Width - 1);

        /// <summary>One click per second, much less than a person can do.</summary>
        private void CleanNearest()
        {
            var grid = State.Grid;
            var best = Enumerable.Range(0, grid.Count)
                .Where(c => grid.Measured[c] && grid.Ground[c] > 0.5)
                .OrderBy(c => grid.Distance(c, sim.StartCell())).FirstOrDefault(-1);
            if (best >= 0) sim.CleanManually(grid.X(best), grid.Y(best));
        }

        private void TryBuild(BuildingDef def)
        {
            var grid = State.Grid;
            for (var radius = 2; radius < 12; radius++)
                for (var dy = -radius; dy <= radius; dy++)
                    for (var dx = -radius; dx <= radius; dx++)
                    {
                        if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                        int x = State.Sector.StartX + dx, y = State.Sector.StartY + dy;
                        if (def.NeedsConnection && !Touches(def, x, y)) continue;
                        if (def.Id == "waste_store" && radius < 4 && State.CountOf("corridor") > 3) continue;
                        if (sim.Place(def, x, y).Ok) return;
                    }
        }

        private bool Touches(BuildingDef def, int x, int y)
        {
            for (var cy = y - 1; cy <= y + def.Height; cy++)
                for (var cx = x - 1; cx <= x + def.Width; cx++)
                {
                    var corner = (cx < x || cx >= x + def.Width) && (cy < y || cy >= y + def.Height);
                    if (!corner && State.Grid.Contains(cx, cy) && State.BuildingAt(State.Grid.Index(cx, cy)) is { Def.NeedsConnection: true }) return true;
                }
            return false;
        }
    }
}
