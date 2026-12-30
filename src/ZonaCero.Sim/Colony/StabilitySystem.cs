using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

public enum StabilityFactor { Water, Food, Health, Power, Radiation, Equipment, Housing, Medicine }

/// <summary>
/// How well the colony is doing, from 0 to 100. It moves little by little towards what its situation deserves,
/// and deaths and robberies leave a mark that fades with time.
/// </summary>
public static class StabilitySystem
{
    public static StabilityLevel LevelOf(GameState state)
    {
        var levels = state.Config.Balance.Stability.Levels;
        var level = 0;
        while (level < levels.Count && state.Stability >= levels[level]) level++;
        return (StabilityLevel)level;
    }

    /// <summary>State of each factor, from 0 to 1.</summary>
    public static double ValueOf(GameState state, StabilityFactor factor)
    {
        var people = Math.Max(1, state.Colonists.Count);
        var balance = state.Config.Balance;
        double Reserve(ResourceType type, double perPerson) =>
            Math.Clamp(state.Economy.Stock(type) / (people * perPerson * balance.Stability.ReserveMinutes), 0, 1);
        switch (factor)
        {
            case StabilityFactor.Water: return Reserve(ResourceType.Water, balance.Colonists.WaterPerMinute);
            case StabilityFactor.Food: return Reserve(ResourceType.Food, balance.Colonists.FoodPerMinute);
            case StabilityFactor.Power: return state.PowerSupply;
            case StabilityFactor.Health:
                return state.Colonists.Sum(c => c.Health / 100 * (HealthSystem.Bedridden(state, c) ? 0.3 : 1)) / people;
            case StabilityFactor.Radiation: return Math.Clamp(1.2 - state.Colonists.Sum(c => c.Radiation) / people * 2, 0, 1);
            case StabilityFactor.Housing: return Math.Min(1, (double)state.Beds / people);
            case StabilityFactor.Medicine: return Math.Clamp(state.Economy.Stock(ResourceType.Medicine) / (people * balance.Stability.MedicinePerPerson), 0, 1);
            case StabilityFactor.Equipment:
                var machines = state.Buildings.Where(b => b.Def.Electrical && b.Completed).ToList();
                return machines.Count == 0 ? 1 : Math.Min(1, machines.Average(b => b.Condition) / balance.Wear.RepairBelow);
            default: throw new ArgumentOutOfRangeException(nameof(factor));
        }
    }

    /// <summary>Where the stability is heading.</summary>
    public static double Target(GameState state) => Math.Clamp(
        state.Config.Balance.Stability.Weights.Sum(w => w.Value * ValueOf(state, w.Key)) - state.Shock, 0, 100);

    public static void Step(GameState state, double dt)
    {
        var config = state.Config.Balance.Stability;
        state.Shock = Math.Max(0, state.Shock - config.ShockFadePerMinute * dt / 60);
        var step = config.ChangePerMinute * dt / 60;
        state.Stability += Math.Clamp(Target(state) - state.Stability, -step, step);
    }
}
