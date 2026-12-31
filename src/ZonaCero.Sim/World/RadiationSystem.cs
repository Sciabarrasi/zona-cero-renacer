using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.World;

public enum DoseSource { Ground, Hotspot, Drum, WasteStore, Dust, Shielding }

/// <summary>One line of the explanation of a dose. Shielding has a negative value.</summary>
public readonly record struct DoseItem(DoseSource Source, double Value, double DistanceCells);

public sealed record DoseBreakdown(IReadOnlyList<DoseItem> Items, double Dose, RadiationLevel Level);

/// <summary>dose = max(0, ground + nearby sources + dust − shielding).</summary>
public static class RadiationSystem
{
    /// <summary>Contribution of a source: strength / (1 + (distance / falloff)²), and nothing once it is negligible.</summary>
    public static double Attenuate(double strength, double distance, double falloff, double cutoff)
    {
        var ratio = distance / falloff;
        var value = strength / (1 + ratio * ratio);
        return value < cutoff ? 0 : value;
    }

    /// <summary>Distance at which a source stops counting.</summary>
    public static double Reach(double strength, double falloff, double cutoff) =>
        strength <= cutoff ? 0 : falloff * Math.Sqrt(strength / cutoff - 1);

    /// <summary>Call when buildings change.</summary>
    public static void RebuildBuildingFields(GameState state)
    {
        var grid = state.Grid;
        Array.Clear(grid.ShieldField);
        Array.Clear(grid.FixationField);
        foreach (var b in state.Buildings)
        {
            if (!b.Completed) continue;
            var center = grid.Index(b.X, b.Y);
            if (b.Def.AreaShielding > 0)
                foreach (var cell in grid.CellsWithin(center, b.Def.AreaShieldingRadius))
                    grid.ShieldField[cell] = Math.Max(grid.ShieldField[cell], b.Def.AreaShielding);
            if (b.Def.Fixation > 0)
                foreach (var cell in grid.CellsWithin(center, b.Def.FixationRadius))
                {
                    var fixation = b.Def.Fixation * (1 - grid.Distance(cell, center) / (b.Def.FixationRadius + 1));
                    // Several trees add up, each one over what the others let through.
                    grid.FixationField[cell] = 1 - (1 - grid.FixationField[cell]) * (1 - fixation);
                }
        }
    }

    public static void UpdateDose(GameState state)
    {
        var grid = state.Grid;
        var config = state.Config.Balance.Radiation;
        Array.Clear(grid.SourceField);
        foreach (var (x, y, strength, _) in Sources(state))
        {
            var reach = (int)Math.Ceiling(Reach(strength, config.SourceFalloffCells, config.SourceCutoff));
            for (var cy = Math.Max(0, (int)y - reach); cy <= Math.Min(grid.Height - 1, (int)y + reach + 1); cy++)
                for (var cx = Math.Max(0, (int)x - reach); cx <= Math.Min(grid.Width - 1, (int)x + reach + 1); cx++)
                    grid.SourceField[grid.Index(cx, cy)] += Attenuate(
                        strength, Hypotenuse(cx - x, cy - y), config.SourceFalloffCells, config.SourceCutoff);
        }

        var dustFactor = state.Config.Balance.Dust.DoseFactor;
        for (var i = 0; i < grid.Count; i++)
            grid.Dose[i] = Math.Max(0,
                grid.Ground[i] + grid.SourceField[i] + grid.Dust[i] * dustFactor - grid.ShieldField[i]);
    }

    /// <summary>Dose for someone at that cell, who may be inside a building.</summary>
    public static double DoseInside(GameState state, int cell)
    {
        var building = state.BuildingAt(cell);
        var shielding = building is { Completed: true } ? building.Def.InteriorShielding : 0;
        // Any finished building, corridors included, keeps the rain out.
        var rain = state.Rain.Active && building is not { Completed: true, Def.Seals: true } ? state.Config.Balance.Rain.Dose : 0;
        return Math.Max(0, state.Grid.Dose[cell] + rain - shielding);
    }

    /// <summary>Where the radiation of a cell comes from, biggest first. Uses the same formula as the simulation.</summary>
    public static DoseBreakdown Explain(GameState state, int cell)
    {
        var grid = state.Grid;
        var config = state.Config.Balance.Radiation;
        var items = new List<DoseItem> { new(DoseSource.Ground, grid.Ground[cell], 0) };
        foreach (var (x, y, strength, kind) in Sources(state))
        {
            var distance = Hypotenuse(grid.X(cell) - x, grid.Y(cell) - y);
            var value = Attenuate(strength, distance, config.SourceFalloffCells, config.SourceCutoff);
            if (value > 0) items.Add(new DoseItem(kind, value, distance));
        }
        items.Add(new DoseItem(DoseSource.Dust, grid.Dust[cell] * state.Config.Balance.Dust.DoseFactor, 0));
        items.Sort((a, b) => b.Value.CompareTo(a.Value));
        if (grid.ShieldField[cell] > 0) items.Add(new DoseItem(DoseSource.Shielding, -grid.ShieldField[cell], 0));

        var dose = Math.Max(0, items.Sum(i => i.Value));
        return new DoseBreakdown(items, dose, config.LevelOf(dose));
    }

    private static IEnumerable<(double X, double Y, double Strength, DoseSource Kind)> Sources(GameState state)
    {
        foreach (var h in state.Grid.Hotspots)
            if (h.Active)
                yield return (state.Grid.X(h.Cell), state.Grid.Y(h.Cell), h.Strength, DoseSource.Hotspot);

        foreach (var d in state.Grid.Drums) yield return (state.Grid.X(d.Cell), state.Grid.Y(d.Cell), d.Strength, DoseSource.Drum);

        var fill = Math.Min(1.5, state.Economy.Fill(ResourceType.Waste));
        if (fill <= 0) yield break;
        foreach (Building b in state.Buildings)
            if (b.Completed && b.Def.WasteEmission > 0)
                yield return (b.CenterX, b.CenterY, b.Def.WasteEmission * fill, DoseSource.WasteStore);
    }

    private static double Hypotenuse(double x, double y) => Math.Sqrt(x * x + y * y);
}
