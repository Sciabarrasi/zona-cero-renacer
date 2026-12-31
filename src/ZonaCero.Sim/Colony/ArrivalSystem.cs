using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Reinforcements that the player asks for and a helicopter brings to the landing pad.</summary>
public static class ArrivalSystem
{
    /// <summary>Seats on the next flight: a colony that works very well is trusted with more people.</summary>
    public static int Seats(GameState state) => StabilitySystem.LevelOf(state) == StabilityLevel.Excellent
        ? state.Config.Balance.Arrivals.GroupSizeExcellent : state.Config.Balance.Arrivals.GroupSize;

    public static Building? Pad(GameState state) => state.Buildings.Find(b => b.Def.LandingPad && b is { Completed: true, Connected: true, Enabled: true, AcceptsPeople: true });

    /// <summary>With a radio in the security centre they do not have to look for the colony.</summary>
    public static double FlightSeconds(GameState state) => WithRadio(state, state.Config.Balance.Arrivals.FlightSeconds);

    public static double WithRadio(GameState state, double seconds) =>
        seconds * (state.Buildings.Any(b => b.HasRadio) ? state.Config.Balance.Arrivals.RadioFlightFactor : 1);

    /// <summary>Why a group cannot be asked for right now.</summary>
    public static Refusal Blocker(GameState state)
    {
        var count = state.Request.Values.Sum();
        if (state.GameOver) return Refusal.GameOver;
        if (Pad(state) is null) return state.Buildings.Any(b => b is { Def.LandingPad: true, Completed: true, AcceptsPeople: false }) ? Refusal.PadClosed : Refusal.NoLandingPad;
        if (state.ArrivalIn >= 0) return Refusal.FlightComing;
        if (state.ArrivalCooldown > 0) return Refusal.FlightCooldown;
        if (state.SupplyIn >= 0 && SupplySystem.Pad(state) == Pad(state)) return Refusal.PadBusy;
        if (count == 0) return Refusal.EmptyRequest;
        if (count > Seats(state)) return Refusal.TooManyRequested;
        if (StabilitySystem.LevelOf(state) < StabilityLevel.Good) return Refusal.LowStability;
        if (state.Beds < state.Colonists.Count + count) return Refusal.NoBeds;
        if (state.Economy.Stock(ResourceType.Water) < Reserve(state, ResourceType.Water)) return Refusal.LowWater;
        if (state.Economy.Stock(ResourceType.Food) < Reserve(state, ResourceType.Food)) return Refusal.LowFood;
        return Refusal.None;
    }

    /// <summary>
    /// Stock needed to receive the requested group. It does not depend on those who are already here: the stability looks after
    /// that, and a colony short of food has to be able to ask for whoever grows it.
    /// </summary>
    public static double Reserve(GameState state, ResourceType type)
    {
        var config = state.Config.Balance.Arrivals;
        return state.Request.Values.Sum() * (type == ResourceType.Water ? config.WaterPerPerson : config.FoodPerPerson);
    }

    public static void Step(GameState state, double dt, List<SimEvent> events)
    {
        state.ArrivalCooldown = Math.Max(0, state.ArrivalCooldown - dt);
        if (state.ArrivalIn < 0) return;
        state.ArrivalIn -= dt;
        if (state.ArrivalIn > 0) return;
        state.ArrivalIn = -1;
        if (Pad(state) is not { } pad)
        {
            events.Add(new SimEvent(SimEventType.ArrivalCancelled));
            return;
        }
        state.ArrivalCooldown = state.Config.Balance.Arrivals.CooldownSeconds;
        var count = 0;
        foreach (var role in Enum.GetValues<Role>())
            for (var i = 0; i < state.Request.GetValueOrDefault(role); i++, count++)
                AddColonist(state, (int)pad.CenterX + count % 3 - 1, (int)pad.CenterY + 1, role);
        state.Stats.Arrivals += count;
        events.Add(new SimEvent(SimEventType.ColonistsArrived, Amount: count));
    }

    /// <summary>Cells of the west border from where the base can be reached on foot.</summary>
    public static IEnumerable<int> Entrances(GameState state) =>
        Enumerable.Range(0, state.Grid.Height).Select(y => state.Grid.Index(0, y)).Where(cell => state.Grid.Zone[cell] >= 0 && state.Grid.Zone[cell] == state.HomeZone);

    public static Colonist AddColonist(GameState state, int x, int y, Role role)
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
            Role = role,
            X = x,
            Y = y,
            // Not all of them get sleepy at once.
            Rest = state.Rng.Range(0.55, 1.0),
            Nutrition = state.Rng.Range(0.7, 1.0),
            Protein = state.Rng.Range(0.8, 1.0),
            DecisionTimer = state.Rng.NextDouble(),
        };
        state.Colonists.Add(colonist);
        return colonist;
    }
}
