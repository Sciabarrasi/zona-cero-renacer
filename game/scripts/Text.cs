using System.Globalization;
using Godot;
using ZonaCero.Sim;

namespace ZonaCero.Game;

/// <summary>Translated texts and numbers as the player reads them.</summary>
public static class Text
{
    public static string T(string key) => TranslationServer.Translate(key);
    public static string T(string key, params object[] args) => string.Format(T(key), args);

    public static string BuildingName(string id) => T("BUILDING_" + id.ToUpperInvariant());
    public static string BuildingDescription(string id) => T("BUILDING_" + id.ToUpperInvariant() + "_DESC");

    /// <summary>Real seconds of an hour of the game. It turns the energy of a minute into power.</summary>
    public static double HourSeconds { get; set; } = 20;

    /// <summary>What is kept or paid, with its unit: 40 L, 120 kWh.</summary>
    public static string Amount(ResourceType type, double value, int decimals = 1) => $"{Number(value, decimals)} {T("UNIT_" + type)}";

    /// <summary>"40 kg de chatarra", or "3 repuestos" for what is counted by pieces.</summary>
    public static string AmountOf(ResourceType type, double value)
    {
        var name = T("RESOURCE_" + type).ToLower();
        return IsCounted(type) ? $"{Number(value)} {name}" : T("AMOUNT_OF", Amount(type, value), name);
    }

    private static bool IsCounted(ResourceType type) => type is ResourceType.Spares or ResourceType.Weapons or ResourceType.Medicine or ResourceType.Container;

    /// <summary>What a machine makes or uses, as written in its data: power in kW for energy, and amounts per minute for the rest.</summary>
    public static string Rate(ResourceType type, double value, bool signed = false)
    {
        var number = signed ? Signed(value) : Number(value);
        return type == ResourceType.Energy ? T("POWER_VALUE", number) : T("RATE_VALUE", number, T("UNIT_" + type));
    }

    public static string RateOf(ResourceType type, double value) =>
        type == ResourceType.Energy ? Rate(type, value) : T("AMOUNT_OF", Rate(type, value), T("RESOURCE_" + type).ToLower());

    /// <summary>What comes in or goes out in a real minute, as the economy counts it.</summary>
    public static string Flow(ResourceType type, double perMinute) =>
        Rate(type, type == ResourceType.Energy ? perMinute * HourSeconds / 60 : perMinute, signed: true);

    /// <summary>The same where there is little room, next to an amount that already says its unit.</summary>
    public static string ShortFlow(ResourceType type, double perMinute)
    {
        if (type == ResourceType.Energy) return Flow(type, perMinute);
        return T("PER_MINUTE", Signed(Math.Abs(perMinute) >= 10 ? Math.Round(perMinute) : perMinute));
    }

    public static string FurnitureName(string id) => T("FURNITURE_" + id);

    /// <summary>Who produces or consumes: a building or one of the other flows.</summary>
    public static string FlowName(string source)
    {
        var key = "FLOW_" + source;
        var name = T(key);
        return name != key ? name : BuildingName(source);
    }

    /// <summary>Short amount: 7.5, 340, 1.2K, 3.4M.</summary>
    public static string Number(double value, int decimals = 1)
    {
        var size = Math.Abs(value);
        // Rounding must not show "1000.0K" instead of "1.0M".
        foreach (var (limit, suffix) in Suffixes)
            if (size >= limit * 0.99995)
                return (value / limit).ToString("0.0", CultureInfo.InvariantCulture) + suffix;
        var format = size >= 100 || decimals == 0 ? "0" : decimals == 1 ? "0.#" : "0.##";
        var text = value.ToString(format, CultureInfo.InvariantCulture);
        return text is "-0" ? "0" : text;
    }

    public static string Signed(double value) => (value > 0.049 ? "+" : "") + Number(value);
    public static string Dose(double value) => T("DOSE_VALUE", value < 0.05 ? "0" : Number(value, value < 1 ? 2 : 1));
    public static string Whole(double value) => Math.Floor(value + 1e-6).ToString("0", CultureInfo.InvariantCulture);

    /// <summary>In steps of ten minutes: faster than that nobody can read it.</summary>
    public static string HourOfDay(double hour) => $"{(int)hour:00}:{(int)(hour % 1 * 6) * 10:00}";

    public static string Clock(double seconds)
    {
        var span = TimeSpan.FromSeconds(seconds);
        return span.TotalHours >= 1 ? $"{(int)span.TotalHours}:{span.Minutes:00}:{span.Seconds:00}" : $"{span.Minutes}:{span.Seconds:00}";
    }

    private static readonly (double, string)[] Suffixes = [(1e12, "T"), (1e9, "B"), (1e6, "M"), (1e3, "K")];
}
