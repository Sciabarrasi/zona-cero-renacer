namespace ZonaCero.Sim.World;

/// <summary>Regrowth of the vegetation and count of reclaimed cells.</summary>
public static class TerrainSystem
{
    public static void Step(GameState state, double dt)
    {
        var grid = state.Grid;
        var config = state.Config.Balance.Vegetation;
        for (var i = 0; i < grid.Count; i++)
        {
            if (!grid.IsLand(i)) continue;
            UpdateReclaimed(state, i);
            if (state.BuildingAt(i) is { Def.Seals: true })
                grid.Vegetation[i] = 0;
            else if (grid.Reclaimed[i])
                // Pines nearby speed up the recovery.
                grid.Vegetation[i] = Math.Min(1, grid.Vegetation[i] + config.GrowthPerSecond * (1 + grid.FixationField[i]) * dt);
            else if (grid.Ground[i] > config.WitherAboveGround)
                grid.Vegetation[i] = Math.Max(0, grid.Vegetation[i] - config.WitherPerSecond * dt);
        }
    }

    public static void UpdateReclaimed(GameState state, int cell)
    {
        var grid = state.Grid;
        if (!grid.IsLand(cell)) return;
        var config = state.Config.Balance.Radiation;
        var reclaimed = grid.Reclaimed[cell]
            ? grid.Ground[cell] <= config.LostAbove
            : grid.Ground[cell] <= config.ReclaimedBelow && !grid.HasDrum[cell] && grid.HotspotAt(cell) is null;
        if (reclaimed == grid.Reclaimed[cell]) return;
        grid.Reclaimed[cell] = reclaimed;
        grid.ReclaimedCount += reclaimed ? 1 : -1;
    }
}
