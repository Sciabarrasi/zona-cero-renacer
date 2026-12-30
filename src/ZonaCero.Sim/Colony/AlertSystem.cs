namespace ZonaCero.Sim.Colony;

public enum AlertType { NoWater, LowWater, NoFood, LowFood, LowPower, WasteOverflow, WasteHigh, Raid, Ill, NoMedicine, HighRadiation, LowProtein, Rain, Broken, NoSpares, NoWeapons, NoBeds, Disconnected, NoWorkers }

public readonly record struct Alert(AlertType Type, bool Critical, int Count = 0);

/// <summary>Problems that are happening right now, most serious first.</summary>
public static class AlertSystem
{
    /// <summary>Minutes of supplies under which the player is warned.</summary>
    private const double WarnMinutes = 3;

    public static List<Alert> Evaluate(GameState state)
    {
        var alerts = new List<Alert>();
        var economy = state.Economy;
        var colonists = state.Config.Balance.Colonists;

        Supplies(ResourceType.Water, colonists.WaterPerMinute, AlertType.NoWater, AlertType.LowWater);
        Supplies(ResourceType.Food, colonists.FoodPerMinute, AlertType.NoFood, AlertType.LowFood);

        var waste = economy.Fill(ResourceType.Waste);
        if (waste > 1) alerts.Add(new Alert(AlertType.WasteOverflow, true));
        if (state.Raid is { Active: true, Leaving: false }) alerts.Add(new Alert(AlertType.Raid, true, state.Raid.Size));
        var ill = state.Colonists.Where(c => HealthSystem.NeedsMedic(state, c)).ToList();
        if (ill.Count > 0) alerts.Add(new Alert(AlertType.Ill, true, ill.Count));
        if (ill.Any(c => HealthSystem.DefOf(state, c)!.Medicine > economy.Stock(ResourceType.Medicine))) alerts.Add(new Alert(AlertType.NoMedicine, true));
        var irradiated = state.Colonists.Count(c => c.Radiation >= state.Config.Balance.Health.WarnFrom && c.Illness != Illness.AcuteRadiation);
        if (irradiated > 0) alerts.Add(new Alert(AlertType.HighRadiation, false, irradiated));
        var weak = state.Colonists.Count(c => c.Protein < 0.2);
        if (weak > 0) alerts.Add(new Alert(AlertType.LowProtein, false, weak));
        if (state.GuardsOnDuty > 0 && RaidSystem.ArmedGuards(state) < Math.Min(state.GuardsOnDuty, RaidSystem.GuardsNeeded(state, RaidSystem.SizeFor(state))))
            alerts.Add(new Alert(AlertType.NoWeapons, false));
        if (state.Rain.Active) alerts.Add(new Alert(AlertType.Rain, true));
        var worn = state.Buildings.Count(b => b.Def.Electrical && b.Completed && b.Condition < state.Config.Balance.Wear.WeakBelow);
        if (worn > 0) alerts.Add(new Alert(AlertType.Broken, false, worn));
        if (worn > 0 && economy.Stock(ResourceType.Spares) < 1) alerts.Add(new Alert(AlertType.NoSpares, false));
        if (state.Colonists.Count > state.Beds) alerts.Add(new Alert(AlertType.NoBeds, false, state.Colonists.Count - state.Beds));
        if (waste is > 0.8 and <= 1) alerts.Add(new Alert(AlertType.WasteHigh, false));

        CountStatus(AlertType.LowPower, BuildingStatus.LowPower, BuildingStatus.NoPower);
        CountStatus(AlertType.Disconnected, BuildingStatus.Disconnected);
        var idle = state.Buildings.Count(b => b.Status == BuildingStatus.NoWorkers && !b.Def.Mine);
        if (idle > 0) alerts.Add(new Alert(AlertType.NoWorkers, false, idle));

        alerts.Sort((a, b) => b.Critical.CompareTo(a.Critical) is var c and not 0 ? c : a.Type.CompareTo(b.Type));
        return alerts;

        void Supplies(ResourceType type, double perColonist, AlertType empty, AlertType low)
        {
            var stock = economy.Stock(type);
            if (stock <= 0.01) alerts.Add(new Alert(empty, true));
            // At the reserve the machines have already stopped, and that keeps the stock still.
            else if (stock < perColonist * state.Colonists.Count * WarnMinutes && economy.Flows.PerMinute(type) < 0 || stock <= ProductionSystem.ReserveFor(state, type) * 1.1)
                alerts.Add(new Alert(low, false));
        }

        void CountStatus(AlertType type, params BuildingStatus[] statuses)
        {
            var count = state.Buildings.Count(b => statuses.Contains(b.Status));
            if (count > 0) alerts.Add(new Alert(type, false, count));
        }
    }
}
