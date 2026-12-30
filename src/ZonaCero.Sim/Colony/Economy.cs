using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

/// <summary>Stock, capacity and flows of every resource.</summary>
public sealed class Economy
{
    public static readonly ResourceType[] Types = Enum.GetValues<ResourceType>();

    private readonly double[] _stock = new double[Types.Length];
    private readonly double[] _capacity = new double[Types.Length];

    public FlowLedger Flows { get; } = new();

    public double Stock(ResourceType type) => _stock[(int)type];
    public double Capacity(ResourceType type) => _capacity[(int)type];
    /// <summary>1 = full. Can exceed 1 with waste.</summary>
    public double Fill(ResourceType type) =>
        _capacity[(int)type] > 0 ? _stock[(int)type] / _capacity[(int)type] : _stock[(int)type] > 0 ? 1 : 0;

    public void SetStock(ResourceType type, double amount) => _stock[(int)type] = Math.Max(0, amount);

    public void RecalculateCapacity(IEnumerable<Building> buildings)
    {
        Array.Clear(_capacity);
        foreach (var b in buildings)
            if (b.Completed)
                foreach (var type in Types)
                    _capacity[(int)type] += b.StorageOf(type);
    }

    /// <summary>Adds without exceeding the capacity. Returns what fitted.</summary>
    public double Add(ResourceType type, double amount, string source)
    {
        var room = Math.Max(0, _capacity[(int)type] - _stock[(int)type]);
        var added = Math.Min(room, amount);
        AddUnlimited(type, added, source);
        return added;
    }

    /// <summary>Like <see cref="Add"/>, for what is shown in the balance in another way.</summary>
    public double AddQuietly(ResourceType type, double amount)
    {
        var added = Math.Min(Math.Max(0, _capacity[(int)type] - _stock[(int)type]), amount);
        _stock[(int)type] += added;
        return added;
    }

    /// <summary>Adds even over the capacity: waste (which then leaks) and rewards.</summary>
    public void AddUnlimited(ResourceType type, double amount, string source)
    {
        _stock[(int)type] += amount;
        Flows.Record(type, source, amount);
    }

    /// <summary>Removes up to the available stock. Returns what was removed.</summary>
    public double Take(ResourceType type, double amount, string source)
    {
        var taken = Math.Min(_stock[(int)type], amount);
        _stock[(int)type] -= taken;
        Flows.Record(type, source, -taken);
        return taken;
    }

    /// <summary>Like <see cref="Take"/>, for what is shown in the balance in another way.</summary>
    public double TakeQuietly(ResourceType type, double amount)
    {
        var taken = Math.Min(_stock[(int)type], amount);
        _stock[(int)type] -= taken;
        return taken;
    }

    public bool CanPay(IReadOnlyDictionary<ResourceType, double> cost) => MissingFor(cost) is null;

    public ResourceType? MissingFor(IReadOnlyDictionary<ResourceType, double> cost)
    {
        foreach (var type in Types)
            if (cost.TryGetValue(type, out var amount) && _stock[(int)type] < amount)
                return type;
        return null;
    }

    /// <summary>One-off payment. It is not a flow, so it stays out of the balance per minute.</summary>
    public void Pay(IReadOnlyDictionary<ResourceType, double> cost)
    {
        foreach (var (type, amount) in cost)
            _stock[(int)type] = Math.Max(0, _stock[(int)type] - amount);
    }

    /// <summary>One-off income: rewards and refunds.</summary>
    public void Grant(IReadOnlyDictionary<ResourceType, double> amounts, double factor = 1)
    {
        foreach (var (type, amount) in amounts)
            _stock[(int)type] += amount * factor;
    }

    /// <summary>cost = base × growth^owned, rounded up so that the price shown is the price paid.</summary>
    /// <param name="size">Which of its sizes; the cost grows with the area.</param>
    public static Dictionary<ResourceType, double> CostOf(BuildingDef def, int owned, int size = 0)
    {
        var chosen = def.SizeAt(size);
        var factor = Math.Pow(def.CostGrowth, owned) * chosen.Width * chosen.Height / (def.Width * def.Height);
        // The small margin keeps 30 × 1 from becoming 31 because of floating point error.
        return def.Cost.ToDictionary(c => c.Key, c => Math.Ceiling(c.Value * factor - 1e-9));
    }
}

/// <summary>
/// Remembers what went in and out during the last seconds, by source, to show the balance per minute.
/// It is only information for the player: nothing in the simulation depends on it and it is not saved.
/// </summary>
public sealed class FlowLedger
{
    public const int WindowSeconds = 10;

    private readonly Dictionary<(ResourceType, string), double[]> _buckets = [];
    private int _current;
    private double _elapsed;
    private int _filled = 1;

    public void Record(ResourceType type, string source, double amount)
    {
        if (amount == 0) return;
        if (!_buckets.TryGetValue((type, source), out var seconds))
            _buckets[(type, source)] = seconds = new double[WindowSeconds];
        seconds[_current] += amount;
    }

    public void Advance(double dt)
    {
        _elapsed += dt;
        if (_elapsed < 1) return;
        _elapsed -= 1;
        _current = (_current + 1) % WindowSeconds;
        _filled = Math.Min(WindowSeconds, _filled + 1);
        foreach (var seconds in _buckets.Values)
            seconds[_current] = 0;
    }

    public double PerMinute(ResourceType type)
    {
        var total = 0.0;
        foreach (var ((t, _), seconds) in _buckets)
            if (t == type)
                total += seconds.Sum();
        return ToMinute(total);
    }

    /// <summary>Non-zero flows of a resource, income first.</summary>
    public List<(string Source, double PerMinute)> Breakdown(ResourceType type)
    {
        var result = new List<(string, double)>();
        foreach (var ((t, source), seconds) in _buckets)
        {
            var perMinute = ToMinute(seconds.Sum());
            if (t == type && Math.Abs(perMinute) >= 0.005)
                result.Add((source, perMinute));
        }
        result.Sort((a, b) => b.Item2.CompareTo(a.Item2));
        return result;
    }

    private double ToMinute(double total)
    {
        var seconds = _filled - 1 + _elapsed;
        return seconds < 0.5 ? 0 : total * 60 / seconds;
    }
}
