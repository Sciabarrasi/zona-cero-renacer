namespace ZonaCero.Sim.World;

/// <summary>
/// The wind lifts contamination from dirty ground, carries it and drops it elsewhere.
/// Nothing is created or destroyed: only what crosses the border of the map is lost.
/// </summary>
public static class DustSystem
{
    /// <returns>Contamination that left the map.</returns>
    public static double Step(GameState state, double dt)
    {
        var grid = state.Grid;
        var config = state.Config.Balance.Dust;
        var wind = state.Wind;
        var dust = grid.Dust;
        var moved = new double[grid.Count];

        for (var i = 0; i < grid.Count; i++)
        {
            if (IsSealed(state, i)) continue;
            var lifted = grid.Ground[i] * config.EmissionPerSecond * wind.Speed * (1 - Fixation(state, i)) * dt;
            grid.Ground[i] -= lifted;
            dust[i] += lifted;
        }

        double moveX = Math.Cos(wind.Angle) * wind.Speed * config.AdvectionCellsPerSecond * dt;
        double moveY = Math.Sin(wind.Angle) * wind.Speed * config.AdvectionCellsPerSecond * dt;
        double shareX = Math.Abs(moveX), shareY = Math.Abs(moveY);
        if (shareX + shareY > 1)
        {
            var total = shareX + shareY;
            shareX /= total;
            shareY /= total;
        }
        int stepX = Math.Sign(moveX), stepY = Math.Sign(moveY);
        var lost = 0.0;

        for (var y = 0; y < grid.Height; y++)
            for (var x = 0; x < grid.Width; x++)
            {
                var amount = dust[grid.Index(x, y)];
                if (amount <= 0) continue;
                moved[grid.Index(x, y)] += amount * (1 - shareX - shareY);
                Drop(x + stepX, y, amount * shareX);
                Drop(x, y + stepY, amount * shareY);
            }

        for (var i = 0; i < grid.Count; i++)
        {
            if (!IsSealed(state, i))
            {
                var caught = Math.Min(1, config.DepositPerSecond * (1 + config.CaptureBoost * Fixation(state, i)) * dt);
                grid.Ground[i] += moved[i] * caught;
                moved[i] *= 1 - caught;
            }
            dust[i] = moved[i];
        }
        return lost;

        void Drop(int x, int y, double amount)
        {
            if (grid.Contains(x, y)) moved[grid.Index(x, y)] += amount;
            else lost += amount;
        }
    }

    /// <summary>0 to 1: how much of the dust stays on the ground thanks to plants.</summary>
    public static double Fixation(GameState state, int cell)
    {
        var config = state.Config.Balance.Dust;
        var plants = state.Grid.Vegetation[cell] * config.VegetationFixation;
        return Math.Min(config.MaxFixation, 1 - (1 - plants) * (1 - state.Grid.FixationField[cell]));
    }

    private static bool IsSealed(GameState state, int cell) => !state.Grid.IsLand(cell) || state.BuildingAt(cell) is { Def.Seals: true };
}
