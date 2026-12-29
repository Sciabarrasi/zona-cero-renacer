namespace ZonaCero.Sim.Colony;

public enum AlertType { NoWater, LowWater, NoFood, LowFood, LowPower, WasteOverflow, WasteHigh, Sick, Disconnected, NoWorkers }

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
        var sick = state.Colonists.Count(c => c.Sick);
        if (sick > 0) alerts.Add(new Alert(AlertType.Sick, true, sick));
        if (waste is > 0.8 and <= 1) alerts.Add(new Alert(AlertType.WasteHigh, false));

        CountStatus(AlertType.LowPower, BuildingStatus.LowPower, BuildingStatus.NoPower);
        CountStatus(AlertType.Disconnected, BuildingStatus.Disconnected);
        CountStatus(AlertType.NoWorkers, BuildingStatus.NoWorkers);

        alerts.Sort((a, b) => b.Critical.CompareTo(a.Critical) is var c and not 0 ? c : a.Type.CompareTo(b.Type));
        return alerts;

        void Supplies(ResourceType type, double perColonist, AlertType empty, AlertType low)
        {
            var stock = economy.Stock(type);
            if (stock <= 0.01) alerts.Add(new Alert(empty, true));
            else if (stock < perColonist * state.Colonists.Count * WarnMinutes && economy.Flows.PerMinute(type) < 0)
                alerts.Add(new Alert(low, false));
        }

        void CountStatus(AlertType type, params BuildingStatus[] statuses)
        {
            var count = state.Buildings.Count(b => statuses.Contains(b.Status));
            if (count > 0) alerts.Add(new Alert(type, false, count));
        }
    }
}
