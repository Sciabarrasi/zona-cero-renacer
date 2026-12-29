using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim;

/// <summary>Everything that makes up a game in progress. The systems read it and change it.</summary>
public sealed class GameState
{
    public required GameConfig Config { get; init; }
    public required SectorDef Sector { get; init; }
    public required WorldGrid Grid { get; init; }
    public required Rng Rng { get; init; }
    public Wind Wind { get; } = new();
    public Economy Economy { get; } = new();

    /// <summary>In order of construction.</summary>
    public List<Building> Buildings { get; } = [];
    public List<Colonist> Colonists { get; } = [];

    public long Tick { get; set; }
    public int NextBuildingId { get; set; }
    public int NextColonistId { get; set; }

    /// <summary>0 = never, 3 = first.</summary>
    public Dictionary<JobType, int> Priorities { get; } = new()
    {
        [JobType.Build] = 3,
        [JobType.Operate] = 2,
        [JobType.Clean] = 1,
    };

    public Stats Stats { get; } = new();
    public HashSet<string> CompletedObjectives { get; } = [];

    public double MeasureCooldown { get; set; }
    public double CleanCooldown { get; set; }
    /// <summary>Seconds until the announced group arrives, or -1 if none was announced.</summary>
    public double ArrivalIn { get; set; } = -1;
    public double ArrivalCooldown { get; set; }
    public bool GameOver { get; set; }

    public double Seconds => (double)Tick / Config.Balance.TicksPerSecond;

    public Building? BuildingById(int id)
    {
        // Ids grow with every construction, so the list is always sorted by id.
        int low = 0, high = Buildings.Count - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var id2 = Buildings[middle].Id;
            if (id2 == id) return Buildings[middle];
            if (id2 < id) low = middle + 1; else high = middle - 1;
        }
        return null;
    }

    public Building? BuildingAt(int cell) => Grid.BuildingAt[cell] is var id and >= 0 ? BuildingById(id) : null;

    public int CountOf(string buildingId) => Buildings.Count(b => b.Def.Id == buildingId);

    /// <summary>Recalculates everything that depends on which buildings exist and are finished.</summary>
    public void OnBuildingsChanged()
    {
        Array.Fill(Grid.BuildingAt, -1);
        foreach (var b in Buildings)
            for (var y = b.Y; y < b.Y + b.Def.Height; y++)
                for (var x = b.X; x < b.X + b.Def.Width; x++)
                    Grid.BuildingAt[Grid.Index(x, y)] = b.Id;
        Economy.RecalculateCapacity(Buildings);
        ProductionSystem.RebuildConnections(this);
        RadiationSystem.RebuildBuildingFields(this);
    }

    public int Beds => Buildings.Where(b => b.Completed).Sum(b => b.Def.Beds);
}

public sealed class Stats
{
    public int CleanedCells { get; set; }
    public int ColonistCleanedCells { get; set; }
    public int HotspotsRemoved { get; set; }
    public int Deaths { get; set; }
    public int Arrivals { get; set; }
    public double ContaminationRemoved { get; set; }
}
