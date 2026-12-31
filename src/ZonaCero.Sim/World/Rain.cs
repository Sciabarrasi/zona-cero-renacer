using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.World;

/// <summary>When it rains and when it will rain again.</summary>
public sealed class Rain
{
    /// <summary>Seconds until the next one.</summary>
    public double NextIn { get; set; }
    /// <summary>Seconds left of the current one. 0 = dry.</summary>
    public double Left { get; set; }
    public bool Announced { get; set; }
    public bool Active => Left > 0;
}

/// <summary>Radioactive rain falls on the open ground and on the electrical equipment.</summary>
public static class RainSystem
{
    public static void Step(GameState state, double dt, List<SimEvent> events)
    {
        var rain = state.Rain;
        var config = state.Config.Balance.Rain;
        if (!rain.Active)
        {
            rain.NextIn -= dt;
            if (!rain.Announced && rain.NextIn <= config.WarningSeconds)
            {
                rain.Announced = true;
                events.Add(new SimEvent(SimEventType.RainAnnounced, Amount: Math.Max(0, rain.NextIn)));
            }
            if (rain.NextIn > 0) return;
            rain.Left = config.DurationSeconds;
            rain.Announced = false;
            rain.NextIn = state.Rng.Range(config.MinGapSeconds, config.MaxGapSeconds);
            events.Add(new SimEvent(SimEventType.RainStarted));
            return;
        }

        rain.Left = Math.Max(0, rain.Left - dt);
        Wet(state, config, dt);
        if (!rain.Active) events.Add(new SimEvent(SimEventType.RainEnded));
    }

    private static void Wet(GameState state, RainConfig config, double dt)
    {
        var grid = state.Grid;
        for (var cell = 0; cell < grid.Count; cell++)
            // Plants filter part of what falls.
            if (grid.IsLand(cell) && state.BuildingAt(cell) is not { Def.Seals: true })
                grid.Ground[cell] += config.GroundPerSecond * dt * (1 - DustSystem.Fixation(state, cell));
        // What is still buried seeps out.
        var drums = state.Config.Balance.Drums;
        foreach (var drum in grid.Drums)
            foreach (var cell in grid.CellsWithin(drum.Cell, drums.RainRadius))
                if (grid.IsLand(cell) && state.BuildingAt(cell) is not { Def.Seals: true }) grid.Ground[cell] += drums.RainGroundPerSecond * dt;
        foreach (var b in state.Buildings)
            if (b.Completed && b.Def.Electrical)
                b.Condition = Math.Max(0, b.Condition - config.WearPerSecond * dt);
    }
}
