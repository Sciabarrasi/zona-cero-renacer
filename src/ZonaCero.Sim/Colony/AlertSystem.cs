using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

public enum AlertType { NoWater, LowWater, NoFood, LowFood, LowPower, NightReserve, WasteOverflow, WasteHigh, Raid, Ill, NoMedicine, HighRadiation, LowProtein, Rain, Broken, NoSpares, NoWeapons, NoBeds, NoPureOxygen, Disconnected, WeakService, NoWorkers, NoMinerPost, MineExhausted, MineRunningOut, NoContainers }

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
        var weak = state.Colonists.Count(c => c.Illness != Illness.Malnutrition && HealthSystem.DaysWithoutMeat(state, c) >= state.Config.Balance.Health.MeatlessWarnDays);
        if (weak > 0) alerts.Add(new Alert(AlertType.LowProtein, false, weak));
        if (state.GuardsOnDuty > 0 && RaidSystem.ArmedGuards(state) < Math.Min(state.GuardsOnDuty, RaidSystem.GuardsNeeded(state, RaidSystem.SizeFor(state))))
            alerts.Add(new Alert(AlertType.NoWeapons, false));
        if (state.Rain.Active) alerts.Add(new Alert(AlertType.Rain, true));
        var worn = state.Buildings.Count(b => b.Def.Electrical && b.Completed && b.Condition < state.Config.Balance.Wear.WeakBelow);
        if (worn > 0) alerts.Add(new Alert(AlertType.Broken, false, worn));
        if (worn > 0 && economy.Stock(ResourceType.Spares) < 1) alerts.Add(new Alert(AlertType.NoSpares, false));
        if (state.Colonists.Count > state.Beds) alerts.Add(new Alert(AlertType.NoBeds, false, state.Colonists.Count - state.Beds));
        // While they camp they breathe from the bottles they brought.
        var breathless = (int)Math.Ceiling(state.Colonists.Count * (1 - state.OxygenCoverage) - 0.01);
        if (breathless > 0 && ColonistSystem.HasRooms(state)) alerts.Add(new Alert(AlertType.NoPureOxygen, state.OxygenCoverage < 0.5, breathless));
        if (waste is > 0.8 and <= 1) alerts.Add(new Alert(AlertType.WasteHigh, false));

        if (NightIsShort(state)) alerts.Add(new Alert(AlertType.NightReserve, false));
        CountStatus(AlertType.LowPower, BuildingStatus.LowPower, BuildingStatus.NoPower);
        CountStatus(AlertType.Disconnected, BuildingStatus.Disconnected);
        var idle = state.Buildings.Count(b => b.Status == BuildingStatus.NoWorkers && !b.Def.Mine);
        if (idle > 0) alerts.Add(new Alert(AlertType.NoWorkers, false, idle));

        var weakly = state.Buildings.Count(b => DistributionSystem.IsWeak(state, b));
        if (weakly > 0) alerts.Add(new Alert(AlertType.WeakService, false, weakly));
        var useless = state.Buildings.Count(b => MiningSystem.IsUseless(state, b));
        if (useless > 0) alerts.Add(new Alert(AlertType.MineExhausted, false, useless));
        var poor = state.Buildings.Count(b => MiningSystem.IsRunningOut(state, b) && MiningSystem.CanBeWorked(state, b));
        if (poor > 0) alerts.Add(new Alert(AlertType.MineRunningOut, false, poor));
        // The drums that wait for a container, unless they are being made.
        var drums = economy.Stock(ResourceType.Container) >= 1 || state.Buildings.Any(b => b.Efficiency > 0 && b.Makes(ResourceType.Container)) ? 0 : state.Grid.Drums.Count(d => state.Grid.Marked[d.Cell]);
        if (drums > 0) alerts.Add(new Alert(AlertType.NoContainers, false, drums));

        if (MiningSystem.NeedsPost(state)) alerts.Add(new Alert(AlertType.NoMinerPost, false));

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

        /// Night is near or here, and at this rate the energy stored will not last until dawn.
        static bool NightIsShort(GameState state)
        {
            var hours = Daylight.IsDay(state) ? Daylight.HoursLeft(state) : 0;
            if (hours > 2 || !state.Buildings.Any(b => b.Completed && b.Def.PowerSource == Config.PowerSource.Sun)) return false;
            var sun = state.Config.Balance.Sun;
            var night = Daylight.IsDay(state) ? 24 - sun.Sunset + sun.Sunrise : Daylight.HoursLeft(state);
            // The panels do not count; the turbines and the generators, with the wind there is now.
            var others = state.Buildings.Where(b => b.Def.PowerSource != Config.PowerSource.Sun)
                .Sum(b => b.Stations.Sum(s => s.Efficiency * s.Produces.GetValueOrDefault(ResourceType.Energy)));
            return state.Economy.Stock(ResourceType.Energy) < (state.PowerDemand - others) * night;
        }

        void CountStatus(AlertType type, params BuildingStatus[] statuses)
        {
            var count = state.Buildings.Count(b => statuses.Contains(b.Status));
            if (count > 0) alerts.Add(new Alert(type, false, count));
        }
    }
}
