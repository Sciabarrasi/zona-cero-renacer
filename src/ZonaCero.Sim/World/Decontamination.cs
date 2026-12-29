namespace ZonaCero.Sim.World;

/// <summary>Removing contamination, whoever does it: the player, a colonist or, later on, a machine.</summary>
public static class Decontamination
{
    /// <summary>Applies cleaning power to a cell. Returns the waste it produced.</summary>
    public static double Clean(GameState state, int cell, double power, bool byColonist)
    {
        var grid = state.Grid;
        var balance = state.Config.Balance;
        var wasReclaimed = grid.Reclaimed[cell];

        var removed = Math.Min(grid.Ground[cell], power);
        grid.Ground[cell] -= removed;
        var left = power - removed;

        // Under the dirty ground there may be a buried fragment, much harder to remove.
        if (left > 0 && grid.HotspotAt(cell) is { } hotspot)
        {
            var factor = balance.Tools.SourceRemovalFactor;
            var weakened = Math.Min(hotspot.Strength, left * factor);
            hotspot.Strength -= weakened;
            if (hotspot.Strength < 1e-9) hotspot.Strength = 0;
            removed += weakened / factor;
            if (!hotspot.Active) state.Stats.HotspotsRemoved++;
        }

        state.Stats.ContaminationRemoved += removed;
        var waste = removed * balance.Waste.WastePerContamination;
        if (waste > 0) state.Economy.AddUnlimited(ResourceType.Waste, waste, "cleaning");

        TerrainSystem.UpdateReclaimed(state, cell);
        if (grid.Reclaimed[cell] && !wasReclaimed)
        {
            state.Stats.CleanedCells++;
            if (byColonist) state.Stats.ColonistCleanedCells++;
        }
        if (grid.Reclaimed[cell] && !grid.Salvaged[cell]) Salvage(state, cell);
        return waste;
    }

    public static bool IsDirty(GameState state, int cell) =>
        state.Grid.Ground[cell] > 0.01 || state.Grid.Debris[cell] || state.Grid.HotspotAt(cell) is not null;

    /// <summary>Dirty enough to send someone.</summary>
    public static bool IsWorthMarking(GameState state, int cell) =>
        IsDirty(state, cell) && (state.Grid.Ground[cell] >= state.Config.Balance.Tools.MinGroundToMark
            || state.Grid.Debris[cell] || state.Grid.HotspotAt(cell) is not null);

    private static void Salvage(GameState state, int cell)
    {
        var salvage = state.Config.Balance.Salvage;
        state.Grid.Salvaged[cell] = true;
        var scrap = state.Grid.Debris[cell] ? salvage.ScrapPerDebris : salvage.ScrapPerCell;
        state.Grid.Debris[cell] = false;
        state.Economy.Add(ResourceType.Scrap, scrap, "cleaning");
    }
}
