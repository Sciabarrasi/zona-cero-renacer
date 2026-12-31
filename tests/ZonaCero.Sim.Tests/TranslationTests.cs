using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Everything the game can show has a text: a missing one would appear as a raw key.</summary>
public partial class TranslationTests
{
    private static readonly string Game = Path.Combine(Path.GetDirectoryName(ThisFile())!, "..", "..", "game");
    private static readonly Dictionary<string, string> Texts = ReadTexts();

    [Fact]
    public void Every_key_used_in_the_interface_is_translated()
    {
        var used = Directory.EnumerateFiles(Path.Combine(Game, "scripts"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.EndsWith("DevTools.cs") && !file.EndsWith("Main.cs")) // Only messages for the console.
            .SelectMany(file => KeyPattern().Matches(File.ReadAllText(file)))
            .Select(match => match.Groups[1].Value)
            .Where(key => !key.EndsWith('_'));
        AssertTranslated(used);
    }

    [Fact]
    public void Everything_in_the_data_files_is_translated()
    {
        AssertTranslated(TestGame.Config.Buildings.Select(b => "BUILDING_" + b.Id.ToUpperInvariant()).SelectMany(k => new[] { k, k + "_DESC" }));
        AssertTranslated(TestGame.Config.Objectives.Select(o => "OBJECTIVE_" + o.Id).SelectMany(k => new[] { k, k + "_HINT" }));
        AssertTranslated(TestGame.Config.Milestones.Select(m => "MILESTONE_" + m.Id).SelectMany(k => new[] { k, k + "_HINT" }));
        AssertTranslated(TestGame.Config.Milestones.Select(m => "STAGE_" + m.Stage));
        AssertTranslated(TestGame.Config.Supplies.Crates.Select(c => "SUPPLY_" + c.Id));
        AssertTranslated(TestGame.Config.Supplies.Sizes.Select(s => "SUPPLY_SIZE_" + s.Id));
        AssertTranslated(TestGame.Config.Buildings.Select(b => $"CATEGORY_{b.Category}_HINT").Where(k => k != "CATEGORY_HINT"));
    }

    [Fact]
    public void Every_state_of_the_simulation_is_translated()
    {
        AssertTranslated(Keys<ResourceType>("RESOURCE_"));
        AssertTranslated(Keys<RadiationLevel>("LEVEL_"));
        AssertTranslated(Keys<RadiationLevel>("LEVEL_SHIFT_"));
        AssertTranslated(Keys<DoseSource>("SOURCE_"));
        AssertTranslated(Keys<ResourceType>("UNIT_"));
        AssertTranslated(Keys<Config.PowerSource>("BUILDING_SOURCE_"));
        AssertTranslated(Keys<BuildingStatus>("STATUS_"));
        AssertTranslated(Keys<BuildingStatus>("SHORT_STATUS_"));
        AssertTranslated(Keys<AlertType>("ALERT_"));
        AssertTranslated(Keys<StabilityLevel>("STABILITY_"));
        AssertTranslated(Keys<Difficulty>("DIFFICULTY_").SelectMany(k => new[] { k, k + "_DESC" }));
        AssertTranslated(Keys<StabilityFactor>("FACTOR_"));
        AssertTranslated(Keys<Illness>("ILLNESS_").Where(k => k != "ILLNESS_None").SelectMany(k => new[] { k, k + "_DESC" }));
        AssertTranslated(Keys<Illness>("CAUSE_").Where(k => k != "CAUSE_None"));
        AssertTranslated(Keys<Refusal>("REASON_").Where(k => k != "REASON_None"));
        AssertTranslated(Keys<Config.ObjectiveTrack>("TRACK_"));
        AssertTranslated(Keys<JobType>("DOING_"));
        AssertTranslated(Keys<AlarmLevel>("ALARM_").SelectMany(k => new[] { k, k + "_DESC" }));
        AssertTranslated(["JOB_Build", "JOB_Operate", "JOB_Repair", "PRIORITY_0", "PRIORITY_1", "PRIORITY_2", "PRIORITY_3"]);
        AssertTranslated(["CAUSE_thirst", "CAUSE_hunger"]);
        AssertTranslated(TestGame.Config.Furniture.Select(f => "FURNITURE_" + f.Id).SelectMany(k => new[] { k, k + "_DESC" }));
        AssertTranslated(Keys<Role>("ROLE_").SelectMany(k => new[] { k, k + "_DESC" }));
        AssertTranslated(TestGame.Config.Buildings.Select(b => "CATEGORY_" + b.Category));
    }

    [Fact]
    public void No_text_is_empty() => Assert.DoesNotContain(Texts, t => t.Key != "" && t.Value == "");

    private static IEnumerable<string> Keys<T>(string prefix) where T : struct, Enum => Enum.GetNames<T>().Select(name => prefix + name);

    private static void AssertTranslated(IEnumerable<string> keys) =>
        Assert.All(keys.Distinct(), key => Assert.Contains(key, Texts.Keys));

    private static Dictionary<string, string> ReadTexts()
    {
        var texts = new Dictionary<string, string>();
        string key = "", current = "";
        foreach (var line in File.ReadLines(Path.Combine(Game, "locale", "es.po")))
        {
            var quoted = line.IndexOf('"') is var start and >= 0 ? line[(start + 1)..line.LastIndexOf('"')] : "";
            if (line.StartsWith("msgid ")) { key = quoted; current = "id"; texts.Add(key, ""); }
            else if (line.StartsWith("msgstr ")) { texts[key] = quoted; current = "str"; }
            else if (line.StartsWith('"') && current == "str") texts[key] += quoted;
        }
        return texts;
    }

    private static string ThisFile([CallerFilePath] string path = "") => path;

    /// <summary>T("KEY"...), and the strings passed on as keys to other methods, which are always upper case with underscores.</summary>
    [GeneratedRegex("""
        "([A-Z]+[0-9]*(?:_[A-Za-z0-9]+)+_?)"
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex KeyPattern();
}
