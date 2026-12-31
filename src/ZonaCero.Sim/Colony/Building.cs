using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

public enum BuildingStatus
{
    UnderConstruction, Disabled, Disconnected, NoWorkers, NoPower, LowPower, NoInput, StorageFull, Broken, Empty, NoSun, NoWind, NoPost, OpeningMine, Exhausted, Working,
}

public sealed class Building
{
    public required int Id { get; init; }
    public required BuildingDef Def { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>Quarter turns, from 0 to 3, like those of the furniture. <see cref="Width"/> and <see cref="Height"/> already count it.</summary>
    public int Turn { get; init; }
    /// <summary>Only for miners' posts: the mine they are for, or -1.</summary>
    public int MineId { get; set; } = -1;
    /// <summary>Only for mines: the ore that their vein had, and what is left of it.</summary>
    public double OreTotal { get; set; }
    public double OreLeft { get; set; }
    /// <summary>What was paid for it, needed to refund part of it.</summary>
    public required Dictionary<ResourceType, double> Paid { get; init; }

    public double BuiltSeconds { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>True while its output does not fit. It has to drop a bit before restarting, to avoid workers coming and going.</summary>
    public bool OutputBlocked { get; set; }

    /// <summary>Only for the supply crate: its contents have already been handed out.</summary>
    public bool Opened { get; set; }

    /// <summary>Only for landing pads: which helicopters may land.</summary>
    public bool AcceptsPeople { get; set; } = true;
    public bool AcceptsTrade { get; set; } = true;

    /// <summary>1 = as new, 0 = broken. Only electrical buildings wear out.</summary>
    public double Condition { get; set; } = 1;
    /// <summary>0 to 1, of the repair in progress.</summary>
    public double RepairProgress { get; set; }

    /// <summary>In order of placement. Change it only through <see cref="Interior"/> or call <see cref="RefreshStations"/>.</summary>
    public List<Furniture> Furniture { get; } = [];

    // Derived on every tick.
    /// <summary>0 to 1: how much of the energy and the water that it exchanges with the rest of the base gets through. See <see cref="DistributionSystem"/>.</summary>
    public double Service { get; set; } = 1;
    public bool Connected { get; set; }
    public BuildingStatus Status { get; set; }
    /// <summary>0 to 1: share of its nominal rate at which it is running.</summary>
    public double Efficiency { get; set; }

    public bool Completed => BuiltSeconds >= Def.BuildSeconds;
    public double BuildProgress => Def.BuildSeconds <= 0 ? 1 : Math.Min(1, BuiltSeconds / Def.BuildSeconds);
    public double CenterX => X + (Width - 1) / 2.0;
    public double CenterY => Y + (Height - 1) / 2.0;
    public int Area => Width * Height;

    private List<Station>? _stations;
    /// <summary>Everything that works in here: the building itself or each of its machines and crops.</summary>
    public IReadOnlyList<Station> Stations => _stations ??= CreateStations();
    public void RefreshStations() => _stations = null;

    public int Beds => Def.Beds + Furniture.Sum(f => f.Def.Beds);
    public int Seats => Def.Seats + Furniture.Sum(f => f.Def.Seats);
    public int Patients => Def.Patients + Furniture.Sum(f => f.Def.Patients);
    public double StorageOf(ResourceType type) => Def.StorageOf(type) + Furniture.Sum(f => f.Def.Storage.GetValueOrDefault(type));
    public bool HasRadio => Stations.Any(s => s.Item is { Def.Radio: true } && s.Efficiency > 0);

    /// <summary>What it makes with everything it has running.</summary>
    public bool Makes(ResourceType type) => Stations.Any(s => s.Produces.ContainsKey(type));

    private bool Operational => !Def.Mine && Completed && Enabled && Connected;

    /// <summary>People of a speciality that it has work for.</summary>
    public int PostsFor(Role role)
    {
        if (!Operational) return 0;
        var (posts, care) = (0, 0.0);
        foreach (var s in Stations)
            if (s.Role == role && s.IsOpen)
            {
                posts += s.Workers;
                care += s.Care;
            }
        return posts + (int)Math.Ceiling(care - 1e-9);
    }

    /// <summary>All the posts, whoever they are for.</summary>
    public int Posts => Def.Mine ? Def.Workers : Stations.Where(s => s.IsOpen).GroupBy(s => s.Role).Sum(g => PostsFor(g.Key));

    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;

    private List<Station> CreateStations()
    {
        List<Station> stations = [];
        if (!Def.Mine && (Def.Workers > 0 || Def.Produces.Count > 0 || Def.Consumes.Count > 0))
            stations.Add(new Station(this, null, Def.Role, Def.Workers, Def.Produces, Def.Consumes));
        foreach (var f in Furniture)
            if (f.Def.Works || f.Def.Care > 0)
                stations.Add(new Station(this, f, f.Def.Role, f.Def.Workers, f.Def.Produces, f.Def.Consumes));
        return stations;
    }
}

/// <summary>Something that works: a machine, a crop or, when it has no furniture, the building itself.</summary>
public sealed class Station(
    Building building, Furniture? item, Role role, int workers, Dictionary<ResourceType, double> produces, Dictionary<ResourceType, double> consumes)
{
    public Building Building { get; } = building;
    public Furniture? Item { get; } = item;
    public Role Role { get; } = role;
    public int Workers { get; } = workers;
    public double Care => Item?.Def.Care ?? 0;
    public Dictionary<ResourceType, double> Produces { get; } = produces;
    public Dictionary<ResourceType, double> Consumes { get; } = consumes;
    /// <summary>What it is there for. The waste that some machines leave does not count.</summary>
    public IReadOnlyList<ResourceType> Goods { get; } = [.. produces.Keys.Where(type => type != ResourceType.Waste)];
    /// <summary>It gives or takes something that loses strength on the way.</summary>
    public bool UsesNetwork { get; } = produces.Keys.Concat(consumes.Keys).Any(type => type is ResourceType.Energy or ResourceType.Water or ResourceType.RawWater);

    public bool Enabled => Item?.Enabled ?? true;
    public bool OutputBlocked
    {
        get => Item?.OutputBlocked ?? Building.OutputBlocked;
        set { if (Item is null) Building.OutputBlocked = value; else Item.OutputBlocked = value; }
    }
    /// <summary>It has something to do.</summary>
    public bool IsOpen => Enabled && !OutputBlocked;
    public bool NeedsPeople => Workers > 0 || Care > 0;

    // Derived on every tick.
    /// <summary>What its workers add up to: as many as it needs, in good shape, are worth 1.</summary>
    public double Crew { get; set; }
    public double Efficiency { get; set; }
    public BuildingStatus Status { get; set; }
}
