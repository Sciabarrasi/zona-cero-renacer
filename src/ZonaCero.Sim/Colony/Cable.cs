namespace ZonaCero.Sim.Colony;

/// <summary>
/// Joins two buildings that do not touch, over whatever lies between them. It carries energy and water, not people:
/// those walk outdoors or along the corridors.
/// </summary>
/// <param name="A">Id of the older building.</param>
/// <param name="B">Id of the newer one.</param>
public readonly record struct Cable(int A, int B)
{
    public static Cable Between(int a, int b) => new(Math.Min(a, b), Math.Max(a, b));
    public bool Reaches(int building) => A == building || B == building;
    public int Other(int building) => A == building ? B : A;
}

public static class CableSystem
{
    public static bool CanHold(Building b) => b.Def is { NeedsConnection: true, Corridor: false, AreaShielding: 0 };

    /// <summary>Cells of open ground between two buildings. 0 = they touch or share a corner.</summary>
    public static double Gap(Building a, Building b) => Gap(a.X, a.Y, a.Width, a.Height, b);

    public static double Gap(int x, int y, int width, int height, Building b) => Gap(x, y, width, height, b.X, b.Y, b.Width, b.Height);

    public static double Gap(int x, int y, int width, int height, int otherX, int otherY, int otherWidth, int otherHeight)
    {
        double dx = Math.Max(0, Math.Max(otherX - (x + width), x - (otherX + otherWidth)));
        double dy = Math.Max(0, Math.Max(otherY - (y + height), y - (otherY + otherHeight)));
        return Math.Sqrt(dx * dx + dy * dy);
    }

    public static Dictionary<ResourceType, double> CostOf(GameState state, double gap) =>
        new() { [ResourceType.Scrap] = Math.Max(1, Math.Ceiling(gap * state.Config.Balance.Cables.ScrapPerCell)) };

    /// <summary>Closest building of the base that a cable from there would reach.</summary>
    public static Building? Closest(GameState state, int x, int y, int width, int height, int except = -1)
    {
        Building? best = null;
        var bestGap = state.Config.Balance.Cables.MaxCells + 1e-9;
        foreach (var b in state.Buildings)
        {
            if (b.Id == except || !b.Connected || !CanHold(b)) continue;
            var gap = Gap(x, y, width, height, b);
            if (gap >= bestGap) continue;
            (best, bestGap) = (b, gap);
        }
        return best;
    }

    /// <summary>Whether something built there would touch the base.</summary>
    public static bool Touches(GameState state, int x, int y, int width, int height)
    {
        for (var cx = x; cx < x + width; cx++) if (Is(cx, y - 1) || Is(cx, y + height)) return true;
        for (var cy = y; cy < y + height; cy++) if (Is(x - 1, cy) || Is(x + width, cy)) return true;
        return false;

        bool Is(int cx, int cy) => state.Grid.Contains(cx, cy) && state.BuildingAt(state.Grid.Index(cx, cy)) is { Def.NeedsConnection: true };
    }
}
