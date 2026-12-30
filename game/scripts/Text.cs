using System.Globalization;
using Godot;

namespace ZonaCero.Game;

/// <summary>Translated texts and numbers as the player reads them.</summary>
public static class Text
{
    public static string T(string key) => TranslationServer.Translate(key);
    public static string T(string key, params object[] args) => string.Format(T(key), args);

    public static string BuildingName(string id) => T("BUILDING_" + id.ToUpperInvariant());
    public static string BuildingDescription(string id) => T("BUILDING_" + id.ToUpperInvariant() + "_DESC");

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
