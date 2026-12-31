using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>What happens inside each body: thirst, hunger, tiredness, radiation, oxygen and illnesses.</summary>
public static class HealthSystem
{
    public static IllnessDef? DefOf(GameState state, Colonist c) =>
        c.Illness == Illness.None ? null : state.Config.Balance.Health.Illnesses[c.Illness];

    /// <summary>Only a medic with supplies can cure them.</summary>
    public static bool NeedsMedic(GameState state, Colonist c) => DefOf(state, c) is { Medicine: > 0 };

    /// <summary>Cannot get up: seriously ill or recovering from a treatment.</summary>
    public static bool Bedridden(GameState state, Colonist c) => c.Convalescence > 0 || DefOf(state, c) is { Bedridden: true };

    /// <summary>In a bed for patients, waiting for a medic, although they could stand.</summary>
    public static bool AwaitsMedicInBed(GameState state, Colonist c) =>
        c.Job == JobType.Rest && DefOf(state, c) is { TreatedInBed: true } && state.BuildingById(c.Target) is { Completed: true, Patients: > 0 };

    /// <summary>Takes up a bed for patients.</summary>
    public static bool IsPatient(GameState state, Colonist c) => Bedridden(state, c) || AwaitsMedicInBed(state, c);

    public static double DaysWithoutMeat(GameState state, Colonist c) => (1 - c.Protein) * state.Config.Balance.Health.MeatlessDays;

    public static bool MustRest(GameState state, Colonist c) => c.Tired || c.OutOfOxygen || c.Withdrawn || Bedridden(state, c);

    /// <summary>Inside the sealed part of the base, where the air is filtered.</summary>
    public static bool IsIndoors(GameState state, int cell) =>
        state.BuildingAt(cell) is { Completed: true, Connected: true, Def: { NeedsConnection: true, InteriorShielding: > 0 } };

    /// <summary>Radiation at which people are told to stay in. The security centre enforces a stricter limit.</summary>
    public static double WithdrawAt(GameState state) =>
        state.GuardsOnDuty > 0 ? state.Config.Balance.Health.WithdrawAtWithSecurity : state.Config.Balance.Health.WithdrawAt;

    /// <summary>Returns the cause of death, if any.</summary>
    public static string? Step(GameState state, Colonist c, double dt, List<SimEvent> events)
    {
        var cell = ColonistSystem.CellOf(state, c);
        var indoors = IsIndoors(state, cell);
        Needs(state, c, dt);
        Exposure(state, c, dt, cell, indoors);
        // Everyone's luck is checked once per second, spread among the ticks.
        var ticks = state.Config.Balance.TicksPerSecond;
        if (c.Illness == Illness.None && c.Convalescence <= 0 && state.Tick % ticks == c.Id % ticks) Risks(state, c, 1.0 / 60, indoors, events);
        if (c.Radiation >= 1 && c.Illness != Illness.AcuteRadiation && c.Convalescence <= 0) FallIll(state, c, Illness.AcuteRadiation, events);
        return Consequences(state, c, dt, indoors);
    }

    public static void FallIll(GameState state, Colonist c, Illness illness, List<SimEvent> events)
    {
        c.Illness = illness;
        c.Healing = c.TreatmentProgress = 0;
        c.DecisionTimer = 0;
        c.Health = Math.Max(1, c.Health - state.Config.Balance.Health.Illnesses[illness].HealthAtOnce);
        state.Stats.Illnesses++;
        events.Add(new SimEvent(SimEventType.ColonistFellIll, Cell: ColonistSystem.CellOf(state, c), Text: c.Name, Detail: illness.ToString()));
    }

    /// <summary>The treatment is over. After the most serious ones there is still time in bed.</summary>
    public static void Cure(GameState state, Colonist c)
    {
        if (DefOf(state, c) is { ConvalescenceDays: > 0 } def) c.Convalescence = def.ConvalescenceDays * state.Config.Balance.DaySeconds;
        if (c.Illness == Illness.AcuteRadiation) c.Radiation = 0;
        // The count of days without meat starts again.
        if (c.Illness == Illness.Malnutrition) c.Protein = 1;
        c.Illness = Illness.None;
        c.Healing = c.TreatmentProgress = 0;
    }

    private static void Needs(GameState state, Colonist c, double dt)
    {
        var config = state.Config.Balance.Colonists;
        var economy = state.Economy;
        var minutes = dt / 60;

        var water = config.WaterPerMinute * minutes;
        c.Hydration = economy.Take(ResourceType.Water, water, "colonists") >= water * 0.999
            ? Math.Min(1, c.Hydration + dt / 20)
            : Math.Max(0, c.Hydration - dt / config.ThirstSeconds);
        c.Nutrition = Math.Max(0, c.Nutrition - dt / config.HungerSeconds);
        if (c.Nutrition < config.HungryBelow) c.Hungry = true;
        // Meals are eaten in bursts; the balance shows their average instead.
        if (economy.Stock(ResourceType.Food) > 0) economy.Flows.Record(ResourceType.Food, "colonists", -config.FoodPerMinute * minutes);
        c.Protein = Math.Max(0, c.Protein - dt / (state.Config.Balance.Health.MeatlessDays * state.Config.Balance.DaySeconds));

        c.Rest = c is { Job: JobType.Rest, Arrived: true }
            ? Math.Min(1, c.Rest + dt / config.SleepSeconds * (state.BuildingById(c.Target) is { Beds: > 0 } or { Patients: > 0 } ? 1 : config.CampFactor))
            : Math.Max(0, c.Rest - dt / config.AwakeSeconds);
        if (c.Rest < config.TiredBelow) c.Tired = true; else if (c.Rest >= 1) c.Tired = false;
    }

    /// <summary>Radiation of the body and oxygen of the suit.</summary>
    private static void Exposure(GameState state, Colonist c, double dt, int cell, bool indoors)
    {
        var health = state.Config.Balance.Health;
        var config = state.Config.Balance.Colonists;
        var minutes = dt / 60;
        var dose = RadiationSystem.DoseInside(state, cell);
        var gained = dose * health.RadiationPerMicrosievertSecond * dt;
        if (indoors)
            gained -= (health.IndoorRecoveryPerMinute + health.PureOxygenRecoveryPerMinute * state.OxygenCoverage) * minutes;
        else
            // The air itself gets cleaner as the sector recovers.
            gained += health.AirPerMinute * (1 - state.Grid.ReclaimedPercent / 100) * minutes;
        c.Radiation = Math.Clamp(c.Radiation + gained, 0, 1);

        // Indoors it is the pumps that fill the suits: with too few of them it takes longer, and they do not get full.
        var (pure, full) = (state.OxygenCoverage, 1.0);
        if (indoors) full = config.StuffyOxygenLimit + (1 - config.StuffyOxygenLimit) * pure;
        // Without a base they use the spare bottles they brought, which takes longer.
        c.Oxygen = indoors ? Math.Max(c.Oxygen, Math.Min(full, c.Oxygen + dt / config.RefillSeconds * RefillSpeed(state, cell) * (config.StuffyRefillFactor + (1 - config.StuffyRefillFactor) * pure)))
            : ColonistSystem.IsCamping(c) ? Math.Min(1, c.Oxygen + dt / config.RefillSeconds * config.CampFactor)
            : state.Config.Balance.Radiation.LevelOf(dose) switch
            {
                // The dirtier the air, the sooner the filters clog.
                RadiationLevel.Safe => Math.Max(0, c.Oxygen - dt / config.SafeOxygenSeconds),
                RadiationLevel.Caution => Math.Max(0, c.Oxygen - dt / config.CautionOxygenSeconds),
                RadiationLevel.Danger => Math.Max(0, c.Oxygen - dt / config.DangerOxygenSeconds),
                _ => 0,
            };
        if (c.Oxygen <= 0) c.OutOfOxygen = true; else if (c.Oxygen >= full - 1e-6) c.OutOfOxygen = false;

        var limit = WithdrawAt(state);
        if (c.Radiation >= limit) c.Withdrawn = true; else if (c.Radiation <= limit - health.ReturnMargin) c.Withdrawn = false;
    }

    /// <summary>An airlock without power is just another door.</summary>
    private static double RefillSpeed(GameState state, int cell) =>
        state.BuildingAt(cell) is { Def.RefillSpeed: > 1 } b ? 1 + (b.Def.RefillSpeed - 1) * b.Efficiency : 1;

    private static void Risks(GameState state, Colonist c, double minutes, bool indoors, List<SimEvent> events)
    {
        var health = state.Config.Balance.Health;
        if (c.Protein <= 0) { FallIll(state, c, Illness.Malnutrition, events); return; }

        var active = !c.Arrived || c.Job is JobType.Build or JobType.Mine or JobType.Clean or JobType.Repair;
        var cold = !indoors && state.Rain.Active ? health.ColdPerMinuteInRain : health.ColdPerMinute * (c.Tired ? 4 : 1);
        var sprain = active && !indoors ? health.SprainPerMinute : 0;
        var infection = !indoors && c.Radiation >= health.InfectionFrom ? health.InfectionPerMinute * c.Radiation : 0;

        var luck = state.Rng.NextDouble();
        if ((luck -= cold * minutes) < 0) FallIll(state, c, Illness.Cold, events);
        else if ((luck -= sprain * minutes) < 0) FallIll(state, c, Illness.Sprain, events);
        else if ((luck -= infection * minutes / 2) < 0) FallIll(state, c, Illness.LungInfection, events);
        else if (luck - infection * minutes / 2 < 0) FallIll(state, c, Illness.SkinInfection, events);
    }

    private static string? Consequences(GameState state, Colonist c, double dt, bool indoors)
    {
        var config = state.Config.Balance.Colonists;
        var minutes = dt / 60;
        c.Convalescence = Math.Max(0, c.Convalescence - dt);

        var def = DefOf(state, c);
        if (def is { HealSeconds: > 0 } && (!def.HealNeedsPureOxygen || indoors && state.OxygenCoverage >= 0.99))
        {
            // In bed, twice as fast.
            c.Healing += dt / def.HealSeconds * (c is { Job: JobType.Rest, Arrived: true } ? 2 : 1);
            if (c.Healing >= 1) Cure(state, c);
        }

        var starving = (c.Hydration <= 0 ? 1 : 0) + (c.Nutrition <= 0 ? 1 : 0);
        if (starving > 0) c.Health -= starving * config.StarvingHealthPerMinute * minutes;
        else if (def is not { HealthPerMinute: > 0 }) c.Health = Math.Min(100, c.Health + config.HealthRegenPerMinute * minutes);
        if (def is { HealthPerMinute: > 0 } && c.Health > def.MinHealth) c.Health -= def.HealthPerMinute * minutes;

        if (c.Health > 0) return null;
        return c.Hydration <= 0 ? "thirst" : c.Nutrition <= 0 ? "hunger" : c.Illness.ToString();
    }
}
