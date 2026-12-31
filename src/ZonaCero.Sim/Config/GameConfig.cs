namespace ZonaCero.Sim.Config;

/// <summary>All tunable data. Loaded once from the JSON files in game/data and never modified.</summary>
public sealed class GameConfig
{
    private readonly Dictionary<string, BuildingDef> _buildingsById;
    private readonly Dictionary<string, FurnitureDef> _furnitureById;

    public GameConfig(
        BalanceConfig balance,
        IReadOnlyList<BuildingDef> buildings,
        IReadOnlyList<FurnitureDef> furniture,
        IReadOnlyList<SectorDef> sectors,
        IReadOnlyList<ObjectiveDef> objectives,
        IReadOnlyList<MilestoneDef> milestones,
        SuppliesConfig supplies,
        IReadOnlyList<string> colonistNames)
    {
        Balance = balance;
        Buildings = buildings;
        Furniture = furniture;
        Sectors = sectors;
        Objectives = objectives;
        Milestones = milestones;
        Supplies = supplies;
        ColonistNames = colonistNames;
        Mine = buildings.Single(b => b.Mine);
        _buildingsById = buildings.ToDictionary(b => b.Id);
        _furnitureById = furniture.ToDictionary(f => f.Id);
    }

    public BalanceConfig Balance { get; }
    public IReadOnlyList<BuildingDef> Buildings { get; }
    public IReadOnlyList<FurnitureDef> Furniture { get; }
    public IReadOnlyList<SectorDef> Sectors { get; }
    public IReadOnlyList<ObjectiveDef> Objectives { get; }
    public IReadOnlyList<MilestoneDef> Milestones { get; }
    public SuppliesConfig Supplies { get; }
    public IReadOnlyList<string> ColonistNames { get; }

    /// <summary>What a miners' post opens in a mountain.</summary>
    public BuildingDef Mine { get; }

    public BuildingDef Building(string id) => _buildingsById[id];
    public bool HasBuilding(string id) => _buildingsById.ContainsKey(id);
    public FurnitureDef FurnitureOf(string id) => _furnitureById[id];
    public bool HasFurniture(string id) => _furnitureById.ContainsKey(id);
}

public sealed record BalanceConfig
{
    public required int TicksPerSecond { get; init; }
    /// <summary>Length of a day of the game.</summary>
    public required double DaySeconds { get; init; }
    public required SunConfig Sun { get; init; }
    public required TurbineConfig Turbine { get; init; }
    public required CablesConfig Cables { get; init; }
    public required DistributionConfig Distribution { get; init; }
    public required BridgesConfig Bridges { get; init; }
    public required DrumsConfig Drums { get; init; }
    public required RadiationConfig Radiation { get; init; }
    public required DustConfig Dust { get; init; }
    public required WindConfig Wind { get; init; }
    public required VegetationConfig Vegetation { get; init; }
    public required ToolsConfig Tools { get; init; }
    public required SurveyConfig Survey { get; init; }
    public required RainConfig Rain { get; init; }
    public required WearConfig Wear { get; init; }
    public required MiningConfig Mining { get; init; }
    public required HealthConfig Health { get; init; }
    public required StabilityConfig Stability { get; init; }
    public required RaidsConfig Raids { get; init; }
    public required WasteConfig Waste { get; init; }
    public required SalvageConfig Salvage { get; init; }
    public required ColonistsConfig Colonists { get; init; }
    public required ArrivalsConfig Arrivals { get; init; }
    public required StartConfig Start { get; init; }
    public required TutorialConfig Tutorial { get; init; }
    public required MissionsConfig Missions { get; init; }
    public required AlarmConfig Alarm { get; init; }

    /// <summary>Real seconds of an hour of the game. Power is in kW and stored energy in kWh, so this is what turns one into the other.</summary>
    public double HourSeconds => DaySeconds / 24;
}

public sealed record SunConfig
{
    /// <summary>Hours at which the light begins and ends.</summary>
    public required double Sunrise { get; init; }
    public required double Sunset { get; init; }
    /// <summary>Over 1, the panels reach their maximum before noon and keep it for a while.</summary>
    public required double Strength { get; init; }
    /// <summary>What is left of the light under the clouds of a rainfall.</summary>
    public required double RainFactor { get; init; }
}

/// <summary>Wind that a turbine needs, in km/h.</summary>
public sealed record TurbineConfig
{
    public required double StartsAt { get; init; }
    public required double FullAt { get; init; }
}

/// <summary>What the energy and the water lose on their way.</summary>
public sealed record DistributionConfig
{
    /// <summary>Cells around the place where the expedition landed that need no station.</summary>
    public required double StartReach { get; init; }
    /// <summary>Cells around a distribution station with full service.</summary>
    public required double StationReach { get; init; }
    /// <summary>Share lost with every cell farther than that.</summary>
    public required double LossPerCell { get; init; }
    /// <summary>What always arrives, however far.</summary>
    public required double MinService { get; init; }
    /// <summary>Below this service the player is warned.</summary>
    public required double WarnBelow { get; init; }
}

public sealed record BridgesConfig
{
    /// <summary>Longest one, in cells.</summary>
    public required int MaxLength { get; init; }
}

/// <summary>The buried drums, and what it takes to get rid of one.</summary>
public sealed record DrumsConfig
{
    public required double SecondsToUnearth { get; init; }
    /// <summary>What each one takes up in the waste stores.</summary>
    public required double Waste { get; init; }
    /// <summary>What the rain washes out of each one into the ground around it.</summary>
    public required double RainGroundPerSecond { get; init; }
    public required double RainRadius { get; init; }
}

public sealed record CablesConfig
{
    public required double ScrapPerCell { get; init; }
    /// <summary>Longest gap between two buildings that a cable can cross.</summary>
    public required double MaxCells { get; init; }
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
    /// <summary>Real speed of a wind of 1, the strongest.</summary>
    public required double KmhAtOne { get; init; }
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
    /// <summary>Below this the colonists are not bothered: it is only a bit of settled dust.</summary>
    public required double MinGroundToMark { get; init; }
    public required double SourceRemovalFactor { get; init; }
    public required double DemolishRefund { get; init; }
}

/// <summary>Measuring unknown ground, block by block. Several dosimetrists share a block.</summary>
public sealed record SurveyConfig
{
    /// <summary>Side of a block, in cells.</summary>
    public required int BlockCells { get; init; }
    /// <summary>Time one person needs for a whole block.</summary>
    public required double SecondsPerBlock { get; init; }
    /// <summary>Extra speed of the whole team per additional member.</summary>
    public required double GroupBonus { get; init; }
    public required int MaxTeam { get; init; }
}

/// <summary>Radioactive rain: dirties the ground, irradiates whoever is outdoors and damages electrical equipment.</summary>
public sealed record RainConfig
{
    public required double FirstAfterSeconds { get; init; }
    public required double MinGapSeconds { get; init; }
    public required double MaxGapSeconds { get; init; }
    public required double DurationSeconds { get; init; }
    public required double WarningSeconds { get; init; }
    public required double Dose { get; init; }
    public required double GroundPerSecond { get; init; }
    public required double WearPerSecond { get; init; }
}

/// <summary>Deterioration of electrical buildings. Condition goes from 1 (new) to 0 (broken).</summary>
public sealed record WearConfig
{
    public required double BasePerMinute { get; init; }
    public required double PerDosePerMinute { get; init; }
    /// <summary>Technicians repair from this condition down.</summary>
    public required double RepairBelow { get; init; }
    /// <summary>Under this it performs worse and worse.</summary>
    public required double WeakBelow { get; init; }
    public required double RepairSeconds { get; init; }
    /// <summary>Performance of the equipment that cannot be built again when it is completely worn out.</summary>
    public required double EssentialMinimum { get; init; }
}

public sealed record MiningConfig
{
    /// <summary>Whole units carried back to the base on each trip.</summary>
    public required int LoadSize { get; init; }
    public required double SecondsPerUnit { get; init; }
    /// <summary>Cells between a miners' post and the entrance of its mine, at most.</summary>
    public required double PostReach { get; init; }
    /// <summary>Cells of mountain between two mines that still have ore, at least.</summary>
    public required double EntranceGap { get; init; }
    /// <summary>Cells around the entrance that a vein spreads over, and what each one of mountain adds to it.</summary>
    public required double VeinRadius { get; init; }
    public required double OrePerCell { get; init; }
    /// <summary>Ore of the poorest vein. Thanks to it there is always something left to dig, however old the game.</summary>
    public required double MinOre { get; init; }
    /// <summary>Share left at which the player is warned.</summary>
    public required double WarnBelow { get; init; }
    public required double AccidentPerMinute { get; init; }
}

/// <summary>Radiation of the body, illnesses and diet. Radiation and protein go from 0 to 1.</summary>
public sealed record HealthConfig
{
    public required double RadiationPerMicrosievertSecond { get; init; }
    /// <summary>What anyone outdoors gains just by breathing through the filters of the suit, in a sector with nothing reclaimed.</summary>
    public required double AirPerMinute { get; init; }
    public required double IndoorRecoveryPerMinute { get; init; }
    /// <summary>Added to the previous one when there is pure oxygen for everyone.</summary>
    public required double PureOxygenRecoveryPerMinute { get; init; }
    /// <summary>From here on they work worse and worse.</summary>
    public required double WeakFrom { get; init; }
    public required double WarnFrom { get; init; }
    public required double WithdrawAt { get; init; }
    public required double WithdrawAtWithSecurity { get; init; }
    /// <summary>How much it has to drop before they go back to work.</summary>
    public required double ReturnMargin { get; init; }

    public required double ColdPerMinute { get; init; }
    public required double ColdPerMinuteInRain { get; init; }
    public required double SprainPerMinute { get; init; }
    public required double InfectionFrom { get; init; }
    /// <summary>Outdoors, multiplied by the radiation of the body.</summary>
    public required double InfectionPerMinute { get; init; }

    /// <summary>Days in a row without tasting meat after which malnutrition appears, and those after which the player is warned.</summary>
    public required double MeatlessDays { get; init; }
    public required double MeatlessWarnDays { get; init; }
    /// <summary>A whole portion starts the count again.</summary>
    public required double MeatPerMeal { get; init; }

    public required double TreatmentSeconds { get; init; }
    public required Dictionary<Illness, IllnessDef> Illnesses { get; init; }
}

public sealed record IllnessDef
{
    /// <summary>Supplies that the cure takes. 0 = a medic is of no use.</summary>
    public int Medicine { get; init; }
    public bool Bedridden { get; init; }
    /// <summary>They stay on their feet until there is a free bed in an infirmary and supplies for the cure, and then they go there to wait for a medic.</summary>
    public bool TreatedInBed { get; init; }
    /// <summary>Speed at work, for those who can still work.</summary>
    public double WorkFactor { get; init; } = 1;
    /// <summary>Health lost as soon as it happens.</summary>
    public double HealthAtOnce { get; init; }
    public double HealthPerMinute { get; init; }
    /// <summary>It does not take the health below this. 0 = deadly.</summary>
    public double MinHealth { get; init; }
    /// <summary>Time to heal without a medic, half of it in bed. 0 = it never does.</summary>
    public double HealSeconds { get; init; }
    public bool HealNeedsPureOxygen { get; init; }
    /// <summary>Whole days in bed after the treatment.</summary>
    public double ConvalescenceDays { get; init; }
}

public sealed record StabilityConfig
{
    public required double Start { get; init; }
    /// <summary>Points at which each level begins, from the second one on.</summary>
    public required List<double> Levels { get; init; }
    public required double ChangePerMinute { get; init; }
    /// <summary>Points that each factor is worth. They add up to 100.</summary>
    public required Dictionary<Colony.StabilityFactor, double> Weights { get; init; }
    /// <summary>Minutes of water and food in store that count as a full reserve.</summary>
    public required double ReserveMinutes { get; init; }
    public required double MedicinePerPerson { get; init; }
    public required double ShockPerDeath { get; init; }
    public required double ShockPerRobbery { get; init; }
    public required double ShockFadePerMinute { get; init; }
}

public sealed record RaidsConfig
{
    public required double FirstAfterSeconds { get; init; }
    public required double MinGapSeconds { get; init; }
    public required double MaxGapSeconds { get; init; }
    public required double SpeedCellsPerSecond { get; init; }
    public required int PeoplePerLooter { get; init; }
    public required double MaxSize { get; init; }
    public required double LootersPerGuard { get; init; }
    /// <summary>Distance to the store at which the guards face them.</summary>
    public required double WatchCells { get; init; }
    public required double WeaponWear { get; init; }
    public required List<ResourceType> Steals { get; init; }
    public required double StealShare { get; init; }
}

public sealed record WasteConfig
{
    public required double WastePerContamination { get; init; }
    public required double ColonistsStopAtFill { get; init; }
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
    public required double SpeedCellsPerSecond { get; init; }
    public required double CorridorSpeedFactor { get; init; }
    /// <summary>Contamination removed per second from each marked cell within reach.</summary>
    public required double CleanPerSecond { get; init; }
    public required double CleanRadius { get; init; }
    public required double ThirstSeconds { get; init; }
    /// <summary>Time from a full stomach to starving.</summary>
    public required double HungerSeconds { get; init; }
    public required double HungryBelow { get; init; }
    /// <summary>Food of a meal that starts at HungryBelow.</summary>
    public required double MealFood { get; init; }
    public required double MealSeconds { get; init; }
    public required double StarvingHealthPerMinute { get; init; }
    public required double HealthRegenPerMinute { get; init; }
    public required double AwakeSeconds { get; init; }
    public required double SleepSeconds { get; init; }
    public required double TiredBelow { get; init; }
    public required double MinEfficiency { get; init; }
    /// <summary>How long the oxygen of the suit lasts outdoors, by radiation level.</summary>
    public required double SafeOxygenSeconds { get; init; }
    public required double CautionOxygenSeconds { get; init; }
    public required double DangerOxygenSeconds { get; init; }
    public required double RefillSeconds { get; init; }
    /// <summary>Indoors without any pure oxygen: speed at which the suits are refilled, and how full they get, from 0 to 1.</summary>
    public required double StuffyRefillFactor { get; init; }
    public required double StuffyOxygenLimit { get; init; }
    /// <summary>How well they sleep and refill their suits without a bed or a roof, compared with doing it at home.</summary>
    public required double CampFactor { get; init; }
    public required int BuildersPerSite { get; init; }
    /// <summary>Speed of those who build without being technicians, and of a technician who covers for a missing trade.</summary>
    public required double HelperEfficiency { get; init; }
    public required double DecisionSeconds { get; init; }
    public required double ReviewSeconds { get; init; }
    /// <summary>How often whoever has nothing to do goes out for a stroll instead of staying in a room, from 0 to 1.</summary>
    public required double StrollChance { get; init; }

    /// <summary>Average consumption of each person.</summary>
    public double FoodPerMinute => MealFood / ((1 - HungryBelow) * HungerSeconds / 60);
}

public sealed record ArrivalsConfig
{
    /// <summary>Seats on the helicopter.</summary>
    public required int GroupSize { get; init; }
    public required int GroupSizeExcellent { get; init; }
    public required double FlightSeconds { get; init; }
    public required double CooldownSeconds { get; init; }
    /// <summary>Length of the flight when a radio guides it, compared with one without.</summary>
    public required double RadioFlightFactor { get; init; }
    /// <summary>Reserve needed for everyone, newcomers included, before a group comes.</summary>
    public required double WaterPerPerson { get; init; }
    public required double FoodPerPerson { get; init; }
    public required Dictionary<Role, int> DefaultRequest { get; init; }
}

public sealed record StartConfig
{
    public required Dictionary<Difficulty, Dictionary<Role, int>> Colonists { get; init; }
    /// <summary>What they carry on them.</summary>
    public required Dictionary<ResourceType, double> Resources { get; init; }
    /// <summary>What the helicopter leaves them.</summary>
    public required Dictionary<ResourceType, double> Crate { get; init; }
}

public sealed record TutorialConfig
{
    /// <summary>What they already know of the ground around them: less than usual, so that there is something to measure.</summary>
    public required double MeasuredRadius { get; init; }
    /// <summary>Nothing falls from the sky while the player learns.</summary>
    public required double RainAfterSeconds { get; init; }
}

public sealed record MissionsConfig
{
    /// <summary>Short missions to choose from at the same time.</summary>
    public required int ShortAtOnce { get; init; }
}

/// <summary>The alarm of the security centre.</summary>
public sealed record AlarmConfig
{
    /// <summary>How much faster than usual people run to take shelter.</summary>
    public required double RunFactor { get; init; }
    /// <summary>What looters take from a base that was warned, with the stores locked.</summary>
    public required double LockedStealShare { get; init; }
    /// <summary>The red alarm makes sense when this share of the people is over that radiation, and it is lifted when nobody is over the other one.</summary>
    public required double RadiationShare { get; init; }
    public required double RadiationFrom { get; init; }
    public required double RadiationUntil { get; init; }
}

public sealed record BuildingDef
{
    public required string Id { get; init; }
    public required string Category { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>Other sizes to choose from, in cells. The cost grows with the area.</summary>
    public List<SizeDef> Bigger { get; init; } = [];
    /// <summary>It can be furnished: what it does depends on what is inside.</summary>
    public bool Interior { get; init; }
    /// <summary>From here everybody can be told to take shelter.</summary>
    public bool Alarm { get; init; }
    /// <summary>What it already has inside when it is finished.</summary>
    public List<StarterDef> Starter { get; init; } = [];
    public bool Buildable { get; init; } = true;
    /// <summary>Points of the State that its blueprint costs. 0 = everybody knows how to build it.</summary>
    public int Blueprint { get; init; }
    /// <summary>Building that this one takes further. If it has a blueprint too, that one comes first.</summary>
    public string? Improves { get; init; }
    public bool Demolishable { get; init; } = true;
    public Dictionary<ResourceType, double> Cost { get; init; } = [];
    public double CostGrowth { get; init; } = 1;
    public double BuildSeconds { get; init; }
    public int Workers { get; init; }
    /// <summary>Who works here.</summary>
    public Role Role { get; init; }
    /// <summary>Natural mine: it comes with the map and needs only to be explored.</summary>
    public bool Mine { get; init; }
    /// <summary>Miners work the closest mine from here.</summary>
    public bool MinerPost { get; init; }
    /// <summary>Keeps up the strength of the energy and the water around it.</summary>
    public bool Distribution { get; init; }
    /// <summary>It goes on the bank of a river.</summary>
    public bool Riverside { get; init; }
    /// <summary>From one bank to the other, over a river or a swamp. Its cost is per cell of length.</summary>
    public bool Bridge { get; init; }
    /// <summary>Radiation and rain damage it, and it needs spare parts.</summary>
    public bool Electrical { get; init; }
    public PowerSource PowerSource { get; init; }
    /// <summary>Units per minute at full efficiency; kW for the energy.</summary>
    public Dictionary<ResourceType, double> Produces { get; init; } = [];
    /// <summary>Units per minute at full efficiency; kW for the energy.</summary>
    public Dictionary<ResourceType, double> Consumes { get; init; } = [];
    /// <summary>kWh for the energy.</summary>
    public Dictionary<ResourceType, double> Storage { get; init; } = [];
    /// <summary>The supplies of the expedition, to be opened by the player.</summary>
    public bool Crate { get; init; }
    public bool LandingPad { get; init; }
    /// <summary>People who breathe pure oxygen indoors thanks to it.</summary>
    public double OxygenFor { get; init; }
    /// <summary>How fast the suits are refilled, compared with any other place indoors.</summary>
    public double RefillSpeed { get; init; } = 1;
    public int Beds { get; init; }
    public int Seats { get; init; }
    /// <summary>People who live better thanks to it.</summary>
    public double Comfort { get; init; }
    /// <summary>Food needed per meal, compared with eating a cold ration.</summary>
    public double MealFactor { get; init; } = 1;
    /// <summary>Stretchers for the sick and injured.</summary>
    public int Patients { get; init; }
    public double TreatmentSpeed { get; init; } = 1;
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
    /// <summary>When built away from the rest, a cable to the closest building is laid with it.</summary>
    public bool AutoCable { get; init; }
    /// <summary>Covers the ground: no dust settles on it or leaves it, and nothing grows.</summary>
    public bool Seals { get; init; } = true;

    public double StorageOf(ResourceType type) => Storage.GetValueOrDefault(type);

    /// <summary>The one by default is the first.</summary>
    public int SizeCount => 1 + Bigger.Count;
    public SizeDef SizeAt(int index) => index <= 0 ? new SizeDef { Width = Width, Height = Height } : Bigger[Math.Min(index, Bigger.Count) - 1];

    /// <summary>What comes one by one can be turned. What is dragged by the dozen is one cell and looks the same from every side.</summary>
    public bool Turnable => Buildable && !DragPlace && !Riverside;
    /// <summary>Cells it takes up with one of its sizes, after some quarter turns.</summary>
    public SizeDef Footprint(int size, int turn) =>
        SizeAt(size) is var s && turn % 2 == 0 ? s : new SizeDef { Width = s.Height, Height = s.Width };
}

public enum PowerSource { Constant, Sun, Wind }

public sealed record SizeDef
{
    public required int Width { get; init; }
    public required int Height { get; init; }
}

/// <summary>A piece of furniture in its place, in tiles of the interior.</summary>
public sealed record StarterDef
{
    public required string Id { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public int Turn { get; init; }
}

/// <summary>Something that goes inside a building. Its size is in tiles of the interior, half a cell each.</summary>
public sealed record FurnitureDef
{
    public required string Id { get; init; }
    /// <summary>Buildings where it can be placed.</summary>
    public required List<string> Rooms { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    public required Dictionary<ResourceType, double> Cost { get; init; }
    public int Beds { get; init; }
    public int Seats { get; init; }
    public int Patients { get; init; }
    /// <summary>People who live better thanks to it.</summary>
    public double Comfort { get; init; }
    public Dictionary<ResourceType, double> Storage { get; init; } = [];
    /// <summary>People that it takes to run it.</summary>
    public int Workers { get; init; }
    /// <summary>Share of the time of one person that a crop needs.</summary>
    public double Care { get; init; }
    public Role Role { get; init; }
    /// <summary>Units per minute with all its workers, on average for the crops; kW for the energy.</summary>
    public Dictionary<ResourceType, double> Produces { get; init; } = [];
    public Dictionary<ResourceType, double> Consumes { get; init; } = [];
    /// <summary>From sowing to harvest. Only for crops: they give everything at the end.</summary>
    public double CycleSeconds { get; init; }
    /// <summary>Guards on duty here turn looters back and call back whoever has too much radiation.</summary>
    public bool Security { get; init; }
    /// <summary>Guides the helicopters.</summary>
    public bool Radio { get; init; }

    public bool Works => Workers > 0 || Produces.Count > 0 || Consumes.Count > 0;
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
    /// <summary>Where the tutorial suggests to put the first buildings.</summary>
    public required SiteDef Site { get; init; }
    public required List<StartBuildingDef> StartBuildings { get; init; }
    public required MountainsDef Mountains { get; init; }
    public required WatersDef Waters { get; init; }
    public required DumpsDef Dumps { get; init; }
    public required List<HotspotDef> Hotspots { get; init; }
}

/// <summary>Rectangle of cells measured from the starting point.</summary>
public sealed record SiteDef
{
    public required int Dx { get; init; }
    public required int Dy { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
}

public sealed record StartBuildingDef
{
    public required string Id { get; init; }
    public required int Dx { get; init; }
    public required int Dy { get; init; }
}

/// <summary>One river that crosses the whole map, and a few swamps. Pairs are a minimum and a maximum.</summary>
public sealed record WatersDef
{
    /// <summary>Of the river, in cells.</summary>
    public required double[] RiverWidth { get; init; }
    /// <summary>Cells from the first building site to the closest stretch of the river, more or less.</summary>
    public required double[] RiverDistance { get; init; }
    /// <summary>Degrees that it swings to each side of its way.</summary>
    public required double[] RiverSwing { get; init; }
    public required int[] Swamps { get; init; }
    public required double[] SwampRadius { get; init; }
    /// <summary>Cells around the first building site without swamps.</summary>
    public required double SwampClear { get; init; }
    /// <summary>Smaller pieces of land cut off by the water disappear.</summary>
    public required int MinIsland { get; init; }
    /// <summary>Share of the land that can be reached from the camp without any bridge, at least.</summary>
    public required double HomeShare { get; init; }
    /// <summary>Cells of bank and of foot of a mountain that can be reached without any bridge, closer to the camp than <see cref="NearRadius"/>.</summary>
    public required int NearBank { get; init; }
    public required int NearFoot { get; init; }
    public required double NearRadius { get; init; }
}

/// <summary>Places where drums were buried. Pairs are a minimum and a maximum.</summary>
public sealed record DumpsDef
{
    public required int[] Count { get; init; }
    public required int[] Drums { get; init; }
    public required double Radius { get; init; }
    public required double[] Strength { get; init; }
    /// <summary>Cells from the camp to the first one; the others are farther than its minimum.</summary>
    public required double[] Nearest { get; init; }
    /// <summary>Cells between two of them.</summary>
    public required double Gap { get; init; }
}

/// <summary>What all the maps of a sector have in common. Pairs are a minimum and a maximum, and shares go from 0 to 1.</summary>
public sealed record MountainsDef
{
    /// <summary>Cells around the middle of the first building site that no mountain reaches.</summary>
    public required double ClearRadius { get; init; }
    /// <summary>Share of the map that they take up.</summary>
    public required double[] Share { get; init; }
    /// <summary>Open share of the cells closer to the camp than <see cref="NearRadius"/>: room to begin with, and something to mine.</summary>
    public required double[] NearOpen { get; init; }
    public required double NearRadius { get; init; }
    public required double[] CragRadius { get; init; }
    /// <summary>Each game takes one.</summary>
    public required List<LayoutDef> Layouts { get; init; }
}

/// <summary>A way of spreading the mountains. What is neither a range nor a massif is a lone crag.</summary>
public sealed record LayoutDef
{
    public required string Id { get; init; }
    public double Weight { get; init; } = 1;
    public required double[] Share { get; init; }
    /// <summary>Odds that each piece is a range or a massif.</summary>
    public required double Ranges { get; init; }
    public required double Massifs { get; init; }
    /// <summary>Of the ranges, in cells. The thickness is half of the real one.</summary>
    public required double[] Length { get; init; }
    public required double[] Thickness { get; init; }
    /// <summary>Degrees that a range may turn at each cell.</summary>
    public required double Bend { get; init; }
    public required double[] MassifRadius { get; init; }
    /// <summary>All the ranges follow the same way, with long valleys between them.</summary>
    public bool Parallel { get; init; }
    /// <summary>Almost everything is on one side of the camp.</summary>
    public bool OneSide { get; init; }
}

public sealed record HotspotDef
{
    public required int Dx { get; init; }
    public required int Dy { get; init; }
    public required double Strength { get; init; }
}

/// <summary>The tutorial comes first. The other three are the missions, which wait until the base stands; Long is the main story.</summary>
public enum ObjectiveTrack { Tutorial, Short, Medium, Long }

public enum ObjectiveCondition
{
    BuildingBuilt,
    BuildingWorking,
    Population,
    ReclaimedPercent,
    Beds,
    /// <summary>People who came by helicopter.</summary>
    Arrivals,
    CrateOpened,
    Stability,
    HotspotsRemoved,
    DrumsRemoved,
    /// <summary>Mines with their entrance open and their post, or already exhausted.</summary>
    MinesOpened,
    OreDelivered,
    /// <summary>Percentage of the building site of the sector.</summary>
    SiteMeasured,
    SiteCleaned,
    /// <summary>Anything that gives energy.</summary>
    PowerSourceBuilt,
    /// <summary>Subject = resource.</summary>
    ResourceProduced,
    /// <summary>Subject = piece of furniture.</summary>
    Furnished,
    Day,
    RaidsRepelled,
    /// <summary>Whatever the player has built, except what is placed by dragging.</summary>
    Buildings,
    /// <summary>Different buildings with a blueprint.</summary>
    AdvancedBuilt,
}

/// <summary>Something that the State recognises with its points.</summary>
public sealed record MilestoneDef
{
    public required string Id { get; init; }
    /// <summary>Part of the game that it belongs to, from 1 to 5.</summary>
    public required int Stage { get; init; }
    public required ObjectiveCondition Condition { get; init; }
    public string? Subject { get; init; }
    public required double Target { get; init; }
    public required int Points { get; init; }
}

public sealed record SuppliesConfig
{
    public required double FlightSeconds { get; init; }
    public required double CooldownSeconds { get; init; }
    public required int CratesPerFlight { get; init; }
    /// <summary>Every crate of a flight has the same size.</summary>
    public required List<SupplySizeDef> Sizes { get; init; }
    public required List<SupplyCrateDef> Crates { get; init; }
}

/// <summary>How many times the contents and the price of a small crate.</summary>
public sealed record SupplySizeDef
{
    public required string Id { get; init; }
    public required double Contents { get; init; }
    public required int Price { get; init; }
}

public sealed record SupplyCrateDef
{
    public required string Id { get; init; }
    public required int Price { get; init; }
    public required Dictionary<ResourceType, double> Contents { get; init; }
}

public sealed record ObjectiveDef
{
    public required string Id { get; init; }
    public required ObjectiveTrack Track { get; init; }
    public required ObjectiveCondition Condition { get; init; }
    public string? Subject { get; init; }
    public required double Target { get; init; }
    public Dictionary<ResourceType, double> Reward { get; init; } = [];
    /// <summary>Without this the base does not stand on its own: the missions wait for it, with the tutorial or without it.</summary>
    public bool Essential { get; init; }
}
