namespace ZonaCero.Sim.World;

/// <summary>
/// Seeded generator (SplitMix64). Own implementation because System.Random does not guarantee
/// the same sequence between .NET versions, and its state cannot be saved.
/// </summary>
public sealed class Rng(ulong state)
{
    public ulong State { get; private set; } = state;

    public ulong NextULong()
    {
        State += 0x9E3779B97F4A7C15UL;
        var z = State;
        z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
        z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
        return z ^ (z >> 31);
    }

    /// <summary>Between 0 (included) and 1 (excluded).</summary>
    public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

    public double Range(double min, double max) => min + (max - min) * NextDouble();

    public int Range(int minIncluded, int maxExcluded) =>
        minIncluded + (int)(NextULong() % (ulong)(maxExcluded - minIncluded));
}
