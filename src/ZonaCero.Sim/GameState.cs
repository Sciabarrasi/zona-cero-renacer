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
    public Difficulty Difficulty { get; init; }
    public Wind Wind { get; } = new();
    public Rain Rain { get; } = new();
    public Economy Economy { get; } = new();

    /// <summary>In order of construction.</summary>
    public List<Building> Buildings { get; } = [];
    public List<Cable> Cables { get; } = [];
    public List<Colonist> Colonists { get; } = [];
    /// <summary>Blocks waiting to be measured, oldest first.</summary>
    public List<Survey> Surveys { get; } = [];

    public long Tick { get; set; }
    public int NextBuildingId { get; set; }
    public int NextColonistId { get; set; }
    public int NextSurveyId { get; set; }

    /// <summary>What technicians do first: 0 = never, 3 = before anything else.</summary>
    public Dictionary<JobType, int> Priorities { get; } = new()
    {
        [JobType.Build] = 3,
        [JobType.Operate] = 2,
        [JobType.Repair] = 3,
    };

    /// <summary>How many people of each speciality the player wants on the next flight.</summary>
    public Dictionary<Role, int> Request { get; } = [];
    public Raid Raid { get; } = new();

    /// <summary>The player asked for guidance, and the base is not standing yet.</summary>
    public bool Tutorial { get; set; }
    /// <summary>What everybody has been told to do. See <see cref="AlarmSystem"/>.</summary>
    public AlarmLevel Alarm { get; set; }
    /// <summary>The danger of the alarm has already come, so when it goes the alarm goes too.</summary>
    public bool AlarmServed { get; set; }

    /// <summary>0 to 100.</summary>
    public double Stability { get; set; }
    /// <summary>Points that recent misfortunes take from the stability. It fades.</summary>
    public double Shock { get; set; }

    /// <summary>The arrival has not been shown yet. The simulation does not depend on it.</summary>
    public bool IntroPending { get; set; }

    // Derived on every tick.
    /// <summary>0 to 1: share of the people for whom there is pure oxygen indoors.</summary>
    public double OxygenCoverage { get; set; }
    public int GuardsOnDuty { get; set; }
    /// <summary>0 to 1: share of the energy requested that can be given.</summary>
    public double PowerSupply { get; set; } = 1;
    /// <summary>kW given by the panels, turbines and generators right now.</summary>
    public double PowerProduced { get; set; }
    /// <summary>kW that everything running asks for.</summary>
    public double PowerDemand { get; set; }

    public Stats Stats { get; init; } = new();
    public HashSet<string> CompletedObjectives { get; } = [];

    /// <summary>What the State owes the colony for its milestones, to be exchanged for supplies or blueprints.</summary>
    public int StatePoints { get; set; }
    public HashSet<string> CompletedMilestones { get; } = [];
    /// <summary>Advanced buildings whose blueprint has been obtained.</summary>
    public HashSet<string> Blueprints { get; } = [];
    /// <summary>Crates of each kind that the player wants on the next supply flight, and their size.</summary>
    public Dictionary<string, int> Order { get; } = [];
    public int OrderSize { get; set; }
    /// <summary>Seconds until the supplies land, or -1 if none are on their way.</summary>
    public double SupplyIn { get; set; } = -1;
    public double SupplyCooldown { get; set; }
    /// <summary>What the helicopter on its way brings, and the points paid for it.</summary>
    public Dictionary<ResourceType, double> Cargo { get; } = [];
    public int CargoPrice { get; set; }

    /// <summary>Seconds until the helicopter lands with the group requested, or -1 if there is none on its way.</summary>
    public double ArrivalIn { get; set; } = -1;
    public double ArrivalCooldown { get; set; }
    public bool GameOver { get; set; }

    public double Seconds => (double)Tick / Config.Balance.TicksPerSecond;

    /// <summary>The first one is day 1.</summary>
    public int Day => (int)(Seconds / Config.Balance.DaySeconds + 8.0 / 24) + 1;
    /// <summary>0 to 24. The expedition lands at eight in the morning.</summary>
    public double Hour => (Seconds / Config.Balance.DaySeconds * 24 + 8) % 24;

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
        MiningSystem.OpenEntrances(this);
        Array.Fill(Grid.BuildingAt, -1);
        foreach (var b in Buildings)
            for (var y = b.Y; y < b.Y + b.Height; y++)
                for (var x = b.X; x < b.X + b.Width; x++)
                    Grid.BuildingAt[Grid.Index(x, y)] = b.Id;
        Array.Clear(Grid.Bridged);
        foreach (var b in Buildings)
            if (b.Def.Bridge && b.Completed)
                for (var y = b.Y; y < b.Y + b.Height; y++)
                    for (var x = b.X; x < b.X + b.Width; x++) Grid.Bridged[Grid.Index(x, y)] = true;
        Grid.RebuildZones();
        Economy.RecalculateCapacity(Buildings);
        ProductionSystem.RebuildConnections(this);
        RadiationSystem.RebuildBuildingFields(this);
    }

    /// <summary>What is inside a building changes what it can store, never what it is connected to.</summary>
    public void OnFurnitureChanged() => Economy.RecalculateCapacity(Buildings);

    public Colonist? ColonistById(int id) => Colonists.Find(c => c.Id == id);

    public Survey? SurveyById(int id) => Surveys.Find(s => s.Id == id);

    /// <summary>Mines from which ore can be taken, and those that have already given all of it.</summary>
    public int MinesOpened => Buildings.Count(b => b is { Def.Mine: true, Completed: true } && (b.OreLeft <= 0 || MiningSystem.PostOf(this, b) is { Completed: true }));

    /// <summary>Of <see cref="WorldGrid.Zone"/>: everything that can be reached on foot from the place where the expedition landed.</summary>
    public int HomeZone => Grid.Zone[Grid.Index(Sector.StartX, Sector.StartY)];

    /// <summary>Where they gather while there is no base: next to the crate, or where they landed.</summary>
    public int CampCell => Buildings.Find(b => b.Def.Crate) is { } crate ? Grid.Index(crate.X, crate.Y) : Grid.Index(Sector.StartX, Sector.StartY);

    public int Beds => Buildings.Where(b => b.Completed).Sum(b => b.Beds);
}

/// <summary>Totals of the whole game. A record so that a copy is a one-liner; see <see cref="Copy"/>.</summary>
public sealed record Stats
{
    public int CleanedCells { get; set; }
    public int HotspotsRemoved { get; set; }
    public int DrumsRemoved { get; set; }
    public int Deaths { get; set; }
    public int Arrivals { get; set; }
    public int SupplyFlights { get; set; }
    public int Injuries { get; set; }
    public int Illnesses { get; set; }
    public int RaidsRepelled { get; set; }
    public int Robberies { get; set; }
    public int Treatments { get; set; }
    public int Repairs { get; set; }
    public double OreDelivered { get; set; }
    public double ContaminationRemoved { get; set; }
    public Dictionary<ResourceType, double> Produced { get; init; } = [];

    public Stats Copy() => this with { Produced = new(Produced) };
}
