using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

/// <summary>Supplies that the State sends by helicopter in exchange for its points.</summary>
public static class SupplySystem
{
    /// <summary>With several pads, one that the reinforcements do not use.</summary>
    public static Building? Pad(GameState state)
    {
        var people = ArrivalSystem.Pad(state);
        Building? shared = null;
        foreach (var b in state.Buildings)
            if (b is { Def.LandingPad: true, Completed: true, Connected: true, Enabled: true, AcceptsTrade: true })
            {
                if (b != people) return b;
                shared = b;
            }
        return shared;
    }

    public static double FlightSeconds(GameState state) => ArrivalSystem.WithRadio(state, state.Config.Supplies.FlightSeconds);

    public static int CratesOrdered(GameState state) => state.Order.Values.Sum();

    public static double PriceOf(GameState state, SupplyCrateDef crate) => crate.Price * state.Config.Supplies.Sizes[state.OrderSize].Price;

    /// <summary>Points that the order as it stands costs.</summary>
    public static int Price(GameState state) => (int)state.Config.Supplies.Crates.Sum(c => state.Order.GetValueOrDefault(c.Id) * PriceOf(state, c));

    /// <summary>Everything that the order as it stands brings.</summary>
    public static Dictionary<ResourceType, double> Contents(GameState state)
    {
        var contents = new Dictionary<ResourceType, double>();
        foreach (var crate in state.Config.Supplies.Crates)
            foreach (var (type, amount) in crate.Contents)
                if (state.Order.GetValueOrDefault(crate.Id) is var count and > 0)
                    contents[type] = contents.GetValueOrDefault(type) + count * amount * state.Config.Supplies.Sizes[state.OrderSize].Contents;
        return contents;
    }

    /// <summary>Why the order cannot be sent right now.</summary>
    public static Refusal Blocker(GameState state)
    {
        if (state.GameOver) return Refusal.GameOver;
        if (Pad(state) is not { } pad) return state.Buildings.Any(b => b is { Def.LandingPad: true, Completed: true, AcceptsTrade: false }) ? Refusal.PadClosedToSupplies : Refusal.NoLandingPad;
        if (state.SupplyIn >= 0) return Refusal.SuppliesComing;
        if (state.SupplyCooldown > 0) return Refusal.SuppliesCooldown;
        if (state.ArrivalIn >= 0 && ArrivalSystem.Pad(state) == pad) return Refusal.PadBusy;
        if (CratesOrdered(state) == 0) return Refusal.EmptyOrder;
        return state.StatePoints < Price(state) ? Refusal.NotEnoughPoints : Refusal.None;
    }

    public static void Step(GameState state, double dt, List<SimEvent> events)
    {
        state.SupplyCooldown = Math.Max(0, state.SupplyCooldown - dt);
        if (state.SupplyIn < 0) return;
        state.SupplyIn -= dt;
        if (state.SupplyIn > 0) return;
        state.SupplyIn = -1;
        if (Pad(state) is { } pad)
        {
            state.SupplyCooldown = state.Config.Supplies.CooldownSeconds;
            // Nothing is thrown away: what does not fit is kept until it is used.
            state.Economy.Grant(state.Cargo);
            state.Stats.SupplyFlights++;
            events.Add(new SimEvent(SimEventType.SuppliesArrived, Cell: state.Grid.Index((int)pad.CenterX, (int)pad.CenterY)));
        }
        else
        {
            state.StatePoints += state.CargoPrice;
            events.Add(new SimEvent(SimEventType.SuppliesCancelled, Amount: state.CargoPrice));
        }
        state.Cargo.Clear();
        state.CargoPrice = 0;
    }
}
