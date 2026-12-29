using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Automation;

/// <summary>
/// Plays by itself following the objectives, like a tidy beginner. Used by the tests to check the pace
/// and by the development tools to prepare scenes. Call <see cref="Act"/> once per simulated second.
/// </summary>
public sealed class Autopilot(Simulation sim)
{
    private readonly (string Id, int Count)[] _plan =
    [
        ("waste_store", 1), ("well", 1), ("greenhouse", 1), ("solar_panel", 1), ("workshop", 1), ("housing", 1),
        ("scrapyard", 1), ("compactor", 1), ("workshop", 2), ("solar_panel", 2), ("pine", 10), ("well", 2), ("greenhouse", 2),
        ("housing", 2), ("solar_panel", 3), ("depot", 1), ("waste_store", 2), ("housing", 3),
        ("compactor", 2), ("pine", 30), ("housing", 4),
        ("housing", 5), ("housing", 6), ("waste_store", 3), ("housing", 7),
    ];

    private GameState State => sim.State;

    public void Act()
    {
        var grid = State.Grid;
        // Measure the closest unknown ground, a bit further every time.
        var start = grid.Index(State.Sector.StartX, State.Sector.StartY);
        var reach = 8 + State.Seconds / 60;
        var unknown = Enumerable.Range(0, grid.Count)
            .Where(c => !grid.Measured[c] && grid.Distance(c, start) <= reach)
            .OrderBy(c => grid.Distance(c, start)).FirstOrDefault(-1);
        if (unknown >= 0) sim.Measure(grid.X(unknown), grid.Y(unknown));

        if (State.Seconds > 120)
        {
            var r = 6 + (int)(State.Seconds / 90);
            sim.MarkForCleaning(State.Sector.StartX - r, State.Sector.StartY - r, State.Sector.StartX + r, State.Sector.StartY + r, true);
        }

        if (Needed() is { } urgent) TryBuild(State.Config.Building(urgent));
        else foreach (var (id, count) in _plan)
        {
            if (State.CountOf(id) >= count) continue;
            TryBuild(State.Config.Building(id));
            break;
        }
        CleanNearest();
    }

    /// <summary>What is running out and has no building on the way.</summary>
    private string? Needed()
    {
        foreach (var (type, id) in new[] { (ResourceType.Energy, "solar_panel"), (ResourceType.Water, "well"), (ResourceType.Food, "greenhouse") })
            if (State.CountOf(id) > 0 && State.Economy.Fill(type) < 0.5 && State.Economy.Flows.PerMinute(type) < 0
                && State.Buildings.All(b => b.Def.Id != id || b.Completed))
                return id;
        return null;
    }

    /// <summary>One click per second, much less than a person can do.</summary>
    private void CleanNearest()
    {
        var grid = State.Grid;
        var start = grid.Index(State.Sector.StartX, State.Sector.StartY);
        var best = Enumerable.Range(0, grid.Count)
            .Where(c => grid.Measured[c] && grid.Ground[c] > 0.5)
            .OrderBy(c => grid.Distance(c, start)).FirstOrDefault(-1);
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
