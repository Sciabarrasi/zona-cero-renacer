namespace ZonaCero.Sim.Config;

/// <summary>All tunable data. Loaded once from the JSON files in game/data and never modified.</summary>
public sealed class GameConfig
{
    private readonly Dictionary<string, BuildingDef> _buildingsById;

    public GameConfig(
        BalanceConfig balance,
        IReadOnlyList<BuildingDef> buildings,
        IReadOnlyList<SectorDef> sectors,
        IReadOnlyList<ObjectiveDef> objectives,
        IReadOnlyList<string> colonistNames)
    {
        Balance = balance;
        Buildings = buildings;
        Sectors = sectors;
        Objectives = objectives;
        ColonistNames = colonistNames;
        _buildingsById = buildings.ToDictionary(b => b.Id);
    }

    public BalanceConfig Balance { get; }
    public IReadOnlyList<BuildingDef> Buildings { get; }
    public IReadOnlyList<SectorDef> Sectors { get; }
    public IReadOnlyList<ObjectiveDef> Objectives { get; }
    public IReadOnlyList<string> ColonistNames { get; }

    public BuildingDef Building(string id) => _buildingsById[id];
    public bool HasBuilding(string id) => _buildingsById.ContainsKey(id);
}

public sealed record BalanceConfig
{
    public required int TicksPerSecond { get; init; }
    public required RadiationConfig Radiation { get; init; }
    public required DustConfig Dust { get; init; }
    public required WindConfig Wind { get; init; }
    public required VegetationConfig Vegetation { get; init; }
    public required ToolsConfig Tools { get; init; }
    public required WasteConfig Waste { get; init; }
    public required SalvageConfig Salvage { get; init; }
    public required ColonistsConfig Colonists { get; init; }
    public required ArrivalsConfig Arrivals { get; init; }
    public required StartConfig Start { get; init; }
}

public sealed record RadiationConfig
{
    public required double CautionFrom { get; init; }
    public required double DangerFrom { get; init; }
    public required double LethalFrom { get; init; }
    /// <summary>Ground value under which a cell starts counting as reclaimed.</summary>
    public required double ReclaimedBelow { get; init; }
    /// <summary>Ground value over which a reclaimed cell is lost again. Higher than ReclaimedBelow to avoid flicker.</summary>
    public required double LostAbove { get; init; }
    public required double SourceFalloffCells { get; init; }
    public required double SourceCutoff { get; init; }
    public required double FieldUpdateSeconds { get; init; }

    public RadiationLevel LevelOf(double dose) =>
        dose >= LethalFrom ? RadiationLevel.Lethal
        : dose >= DangerFrom ? RadiationLevel.Danger
        : dose >= CautionFrom ? RadiationLevel.Caution
        : RadiationLevel.Safe;
}

public sealed record DustConfig
{
    public required double StepSeconds { get; init; }
    public required double EmissionPerSecond { get; init; }
    public required double DepositPerSecond { get; init; }
    public required double AdvectionCellsPerSecond { get; init; }
    public required double DoseFactor { get; init; }
    public required double VegetationFixation { get; init; }
    public required double CaptureBoost { get; init; }
    public required double MaxFixation { get; init; }
}

public sealed record WindConfig
{
    public required double MinSpeed { get; init; }
    public required double MaxSpeed { get; init; }
    public required double MinHoldSeconds { get; init; }
    public required double MaxHoldSeconds { get; init; }
    public required double TurnPerSecond { get; init; }
}

public sealed record VegetationConfig
{
    public required double GrowthPerSecond { get; init; }
    public required double WitherPerSecond { get; init; }
    public required double WitherAboveGround { get; init; }
}

public sealed record ToolsConfig
{
    public required int MeasureRadius { get; init; }
    public required double MeasureCooldownSeconds { get; init; }
    public required double ManualCleanPower { get; init; }
    public required double ManualCleanIntervalSeconds { get; init; }
    /// <summary>Below this the colonists are not bothered: it is only a bit of settled dust.</summary>
    public required double MinGroundToMark { get; init; }
    public required double SourceRemovalFactor { get; init; }
    public required double DemolishRefund { get; init; }
}

public sealed record WasteConfig
{
    public required double WastePerContamination { get; init; }
    public required double ColonistsStopAtFill { get; init; }
    public required double ManualStopsAtFill { get; init; }
    public required double LeakPerSecond { get; init; }
    public required int LeakRadius { get; init; }
}

public sealed record SalvageConfig
{
    public required double ScrapPerCell { get; init; }
    public required double ScrapPerDebris { get; init; }
}

public sealed record ColonistsConfig
{
    public required double WaterPerMinute { get; init; }
    public required double FoodPerMinute { get; init; }
    public required double SpeedCellsPerSecond { get; init; }
    public required double CorridorSpeedFactor { get; init; }
    public required double CleanPerSecond { get; init; }
    public required double ThirstSeconds { get; init; }
    public required double HungerSeconds { get; init; }
    public required double StarvingHealthPerMinute { get; init; }
    public required double HealthRegenPerMinute { get; init; }
    public required double AwakeSeconds { get; init; }
    public required double SleepSeconds { get; init; }
    public required double TiredBelow { get; init; }
    public required double DosePerMicrosievertSecond { get; init; }
    public required double DoseRecoveryPerMinute { get; init; }
    public required double DoseRecoveryBelow { get; init; }
    public required double DoseWeakFrom { get; init; }
    public required double DoseSickFrom { get; init; }
    public required double DoseHealedAt { get; init; }
    public required double DoseLethalAt { get; init; }
    public required double SickHealthPerMinute { get; init; }
    public required double MinEfficiency { get; init; }
    public required double CautionShiftSeconds { get; init; }
    public required double DangerShiftSeconds { get; init; }
    public required double ShiftRecoverySeconds { get; init; }
    public required int BuildersPerSite { get; init; }
    public required double DecisionSeconds { get; init; }
    public required double ReviewSeconds { get; init; }
}

public sealed record ArrivalsConfig
{
    public required int GroupSize { get; init; }
    public required double WarningSeconds { get; init; }
    public required double CooldownSeconds { get; init; }
    /// <summary>Reserve needed for everyone, newcomers included, before a group comes.</summary>
    public required double WaterPerPerson { get; init; }
    public required double FoodPerPerson { get; init; }
}

public sealed record StartConfig
{
    public required int Colonists { get; init; }
    public required Dictionary<ResourceType, double> Resources { get; init; }
}

public sealed record BuildingDef
{
    public required string Id { get; init; }
    public required string Category { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public bool Buildable { get; init; } = true;
    public bool Demolishable { get; init; } = true;
    public Dictionary<ResourceType, double> Cost { get; init; } = [];
    public double CostGrowth { get; init; } = 1;
    public double BuildSeconds { get; init; }
    public int Workers { get; init; }
    /// <summary>Units per minute at full efficiency.</summary>
    public Dictionary<ResourceType, double> Produces { get; init; } = [];
    /// <summary>Units per minute at full efficiency.</summary>
    public Dictionary<ResourceType, double> Consumes { get; init; } = [];
    public Dictionary<ResourceType, double> Storage { get; init; } = [];
    public int Beds { get; init; }
    /// <summary>Dose removed for whoever is inside.</summary>
    public double InteriorShielding { get; init; }
    /// <summary>Dose removed from the cells around, whoever is there.</summary>
    public double AreaShielding { get; init; }
    public double AreaShieldingRadius { get; init; }
    public double Fixation { get; init; }
    public double FixationRadius { get; init; }
    /// <summary>Source strength in µSv/h when the waste storage is full.</summary>
    public double WasteEmission { get; init; }
    /// <summary>Highest radiation level of the terrain where it can be built.</summary>
    public required RadiationLevel MaxLevel { get; init; }
    public bool Corridor { get; init; }
    /// <summary>Placed by dragging a line instead of one by one.</summary>
    public bool DragPlace { get; init; }
    /// <summary>With DragPlace: fills the whole rectangle instead of a line.</summary>
    public bool DragArea { get; init; }
    public bool NeedsConnection { get; init; } = true;
    /// <summary>Covers the ground: no dust settles on it or leaves it, and nothing grows.</summary>
    public bool Seals { get; init; } = true;

    public double StorageOf(ResourceType type) => Storage.GetValueOrDefault(type);
}

public sealed record SectorDef
{
    public required string Id { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required int StartX { get; init; }
    public required int StartY { get; init; }
    public required double SafeRadius { get; init; }
    public required double BaseGround { get; init; }
    public required double GroundPerCell { get; init; }
    public required double NoiseAmplitude { get; init; }
    public required double NoiseScaleCells { get; init; }
    public required double MaxGround { get; init; }
    public required double DebrisChance { get; init; }
    public required double TreeChance { get; init; }
    public required int InitialMeasuredRadius { get; init; }
    public required List<StartBuildingDef> StartBuildings { get; init; }
    public required List<HotspotDef> Hotspots { get; init; }
}

public sealed record StartBuildingDef
{
    public required string Id { get; init; }
    public required int Dx { get; init; }
    public required int Dy { get; init; }
}

public sealed record HotspotDef
{
    public required int Dx { get; init; }
    public required int Dy { get; init; }
    public required double Strength { get; init; }
}

public enum ObjectiveTrack { Short, Medium, Long }

public enum ObjectiveCondition
{
    MeasuredCells,
    CleanedCells,
    ColonistCleanedCells,
    BuildingBuilt,
    BuildingWorking,
    Population,
    ReclaimedPercent,
    HotspotsRemoved,
}

public sealed record ObjectiveDef
{
    public required string Id { get; init; }
    public required ObjectiveTrack Track { get; init; }
    public required ObjectiveCondition Condition { get; init; }
    public string? Subject { get; init; }
    public required double Target { get; init; }
    public Dictionary<ResourceType, double> Reward { get; init; } = [];
}
