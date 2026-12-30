using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.World;

/// <summary>Light of the sun and what panels and turbines get from the weather.</summary>
public static class Daylight
{
    public static bool IsDay(GameState state) => state.Hour >= state.Config.Balance.Sun.Sunrise && state.Hour < state.Config.Balance.Sun.Sunset;

    /// <summary>0 at night, 1 at noon.</summary>
    public static double Height(GameState state)
    {
        var sun = state.Config.Balance.Sun;
        return IsDay(state) ? Math.Sin(Math.PI * (state.Hour - sun.Sunrise) / (sun.Sunset - sun.Sunrise)) : 0;
    }

    /// <summary>Hours left until the next dawn or dusk.</summary>
    public static double HoursLeft(GameState state)
    {
        var sun = state.Config.Balance.Sun;
        return IsDay(state) ? sun.Sunset - state.Hour : (sun.Sunrise - state.Hour + 24) % 24;
    }

    /// <summary>0 to 1: share of its maximum that a panel gives.</summary>
    public static double SolarOutput(GameState state) =>
        Math.Min(1, Height(state) * state.Config.Balance.Sun.Strength) * (state.Rain.Active ? state.Config.Balance.Sun.RainFactor : 1);

    public static double WindKmh(GameState state) => state.Wind.Speed * state.Config.Balance.Wind.KmhAtOne;

    /// <summary>0 to 1: share of its maximum that a turbine gives.</summary>
    public static double WindOutput(GameState state) => WindOutputAt(state.Config.Balance.Turbine, WindKmh(state));

    public static double WindOutputAt(TurbineConfig turbine, double kmh) =>
        Math.Clamp((kmh - turbine.StartsAt) / (turbine.FullAt - turbine.StartsAt), 0, 1);

    public static double OutputOf(GameState state, PowerSource source) => source switch
    {
        PowerSource.Sun => SolarOutput(state),
        PowerSource.Wind => WindOutput(state),
        _ => 1,
    };
}
