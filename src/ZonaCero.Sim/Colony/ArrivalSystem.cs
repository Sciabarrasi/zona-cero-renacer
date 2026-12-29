using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Groups of settlers come when there are free beds and supplies.</summary>
public static class ArrivalSystem
{
    public static void Step(GameState state, double dt, List<SimEvent> events)
    {
        var config = state.Config.Balance.Arrivals;
        state.ArrivalCooldown = Math.Max(0, state.ArrivalCooldown - dt);

        if (state.ArrivalIn < 0)
        {
            if (state.ArrivalCooldown > 0 || Blocker(state) != ArrivalBlocker.None) return;
            state.ArrivalIn = config.WarningSeconds;
            events.Add(new SimEvent(SimEventType.ArrivalAnnounced, Amount: config.WarningSeconds));
            return;
        }

        state.ArrivalIn -= dt;
        if (state.ArrivalIn > 0) return;
        state.ArrivalIn = -1;
        state.ArrivalCooldown = config.CooldownSeconds;
        // The beds may have been demolished in the meantime.
        var count = Math.Min(config.GroupSize, state.Beds - state.Colonists.Count);
        if (count <= 0) return;
        for (var i = 0; i < count; i++) AddColonist(state, 0, state.Sector.StartY + i);
        state.Stats.Arrivals += count;
        events.Add(new SimEvent(SimEventType.ColonistsArrived, Amount: count));
    }

    public static ArrivalBlocker Blocker(GameState state)
    {
        if (state.Beds <= state.Colonists.Count) return ArrivalBlocker.Beds;
        if (state.Economy.Stock(ResourceType.Water) < Reserve(state, ResourceType.Water)) return ArrivalBlocker.Water;
        if (state.Economy.Stock(ResourceType.Food) < Reserve(state, ResourceType.Food)) return ArrivalBlocker.Food;
        return ArrivalBlocker.None;
    }

    /// <summary>Stock needed to receive the next group. It grows with the colony so that arrivals do not condemn it.</summary>
    public static double Reserve(GameState state, ResourceType type)
    {
        var config = state.Config.Balance.Arrivals;
        var people = state.Colonists.Count + Math.Min(config.GroupSize, Math.Max(0, state.Beds - state.Colonists.Count));
        return people * (type == ResourceType.Water ? config.WaterPerPerson : config.FoodPerPerson);
    }

    public static Colonist AddColonist(GameState state, int x, int y)
    {
        var names = state.Config.ColonistNames;
        var used = state.Colonists.Select(c => c.Name).ToHashSet();
        var offset = state.Rng.Range(0, names.Count);
        var name = names[offset];
        for (var i = 0; i < names.Count && used.Contains(name); i++) name = names[(offset + i) % names.Count];

        var colonist = new Colonist
        {
            Id = state.NextColonistId++,
            Name = name,
            X = x,
            Y = y,
            // Not all of them get sleepy at once.
            Rest = state.Rng.Range(0.55, 1.0),
            DecisionTimer = state.Rng.NextDouble(),
        };
        state.Colonists.Add(colonist);
        return colonist;
    }
}

public enum ArrivalBlocker { None, Beds, Water, Food }
