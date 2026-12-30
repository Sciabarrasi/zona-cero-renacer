namespace ZonaCero.Sim.World;

/// <summary>A point that radiates, such as a fragment buried in the ground.</summary>
public sealed class Hotspot
{
    public required int Cell { get; init; }
    public required double InitialStrength { get; init; }
    public double Strength { get; set; }
    public bool Active => Strength > 0;
}

/// <summary>Per-cell state of the map. Arrays are indexed by <see cref="Index"/>.</summary>
public sealed class WorldGrid
{
    public WorldGrid(int width, int height)
    {
        Width = width;
        Height = height;
        var n = width * height;
        Ground = new double[n];
        Dust = new double[n];
        Vegetation = new double[n];
        Measured = new bool[n];
        Reclaimed = new bool[n];
        Salvaged = new bool[n];
        Debris = new bool[n];
        Tree = new bool[n];
        Marked = new bool[n];
        Rock = new bool[n];
        SourceField = new double[n];
        ShieldField = new double[n];
        FixationField = new double[n];
        Dose = new double[n];
        BuildingAt = new int[n];
        Array.Fill(BuildingAt, -1);
    }

    public int Width { get; }
    public int Height { get; }
    public int Count => Ground.Length;

    // Saved state.
    /// <summary>Ground contamination, in µSv/h at the cell itself.</summary>
    public double[] Ground { get; }
    /// <summary>Contamination floating over the cell, in the same unit as the ground.</summary>
    public double[] Dust { get; }
    /// <summary>0 = dead ground, 1 = fully green.</summary>
    public double[] Vegetation { get; }
    public bool[] Measured { get; }
    public bool[] Reclaimed { get; }
    /// <summary>Its scrap was already collected, so that a dirty-again cell pays only once.</summary>
    public bool[] Salvaged { get; }
    public bool[] Debris { get; }
    public bool[] Tree { get; }
    /// <summary>Marked by the player for the colonists to clean.</summary>
    public bool[] Marked { get; }
    /// <summary>Mountain: nobody walks, builds or cleans there. It does not count as terrain to reclaim.</summary>
    public bool[] Rock { get; }
    public List<Hotspot> Hotspots { get; } = [];

    // Derived state: recalculated from the above and from the buildings.
    public double[] SourceField { get; }
    public double[] ShieldField { get; }
    public double[] FixationField { get; }
    public double[] Dose { get; }
    /// <summary>Id of the building over the cell, or -1.</summary>
    public int[] BuildingAt { get; }
    public int ReclaimedCount { get; internal set; }
    /// <summary>Measured cells, mountains aside.</summary>
    public int MeasuredCount { get; internal set; }
    /// <summary>Cells that are not mountain.</summary>
    public int OpenCount { get; internal set; }

    public int Index(int x, int y) => y * Width + x;
    public int X(int cell) => cell % Width;
    public int Y(int cell) => cell / Width;
    public bool Contains(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;
    public double ReclaimedPercent => 100.0 * ReclaimedCount / Math.Max(1, OpenCount);

    /// <summary>Recounts what depends on the saved maps.</summary>
    public void Recount()
    {
        OpenCount = MeasuredCount = ReclaimedCount = 0;
        for (var i = 0; i < Count; i++)
        {
            if (Rock[i]) continue;
            OpenCount++;
            if (Measured[i]) MeasuredCount++;
            if (Reclaimed[i]) ReclaimedCount++;
        }
    }

    public Hotspot? HotspotAt(int cell)
    {
        foreach (var h in Hotspots)
            if (h.Cell == cell && h.Active)
                return h;
        return null;
    }

    public double Distance(int a, int b)
    {
        double dx = X(a) - X(b), dy = Y(a) - Y(b);
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>Cells whose centre is at most <paramref name="radius"/> cells away, the centre included.</summary>
    public IEnumerable<int> CellsWithin(int cell, double radius)
    {
        int cx = X(cell), cy = Y(cell), r = (int)Math.Ceiling(radius);
        for (var y = Math.Max(0, cy - r); y <= Math.Min(Height - 1, cy + r); y++)
            for (var x = Math.Max(0, cx - r); x <= Math.Min(Width - 1, cx + r); x++)
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= radius * radius)
                    yield return Index(x, y);
    }
}
