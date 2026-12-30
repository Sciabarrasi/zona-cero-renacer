using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZonaCero.Sim.Config;

/// <summary>Turns the JSON texts into a validated configuration. It never touches the disk: the caller supplies the texts.</summary>
public static class GameConfigLoader
{
    public static readonly IReadOnlyList<string> FileNames =
        ["balance.json", "buildings.json", "sectors.json", "objectives.json", "names.json"];

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // A typo in a data file must fail loudly instead of being ignored.
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public static GameConfig Load(Func<string, string> readFile)
    {
        var balance = Parse<BalanceConfig>(readFile, "balance.json");
        var buildings = Parse<BuildingsFile>(readFile, "buildings.json").Buildings;
        var sectors = Parse<SectorsFile>(readFile, "sectors.json").Sectors;
        var objectives = Parse<ObjectivesFile>(readFile, "objectives.json").Objectives;
        var names = Parse<NamesFile>(readFile, "names.json").Names;

        var errors = Validate(balance, buildings, sectors, objectives, names);
        if (errors.Count > 0)
            throw new InvalidDataException("Invalid game data:\n" + string.Join('\n', errors));

        return new GameConfig(balance, buildings, sectors, objectives, names);
    }

    private static T Parse<T>(Func<string, string> readFile, string name)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(readFile(name), Options)
                ?? throw new InvalidDataException($"{name} is empty.");
        }
        catch (JsonException e)
        {
            throw new InvalidDataException($"{name}: {e.Message}", e);
        }
    }

    internal static List<string> Validate(
        BalanceConfig balance, List<BuildingDef> buildings, List<SectorDef> sectors,
        List<ObjectiveDef> objectives, List<string> names)
    {
        var errors = new List<string>();
        void Check(bool ok, string message) { if (!ok) errors.Add(message); }

        var r = balance.Radiation;
        Check(balance.TicksPerSecond is > 0 and <= 60, "balance: ticksPerSecond must be between 1 and 60");
        Check(0 < r.CautionFrom && r.CautionFrom < r.DangerFrom && r.DangerFrom < r.LethalFrom,
            "balance: radiation levels must increase");
        Check(r.ReclaimedBelow < r.LostAbove, "balance: reclaimedBelow must be lower than lostAbove");
        Check(balance.Dust.AdvectionCellsPerSecond * balance.Dust.StepSeconds * Math.Sqrt(2) <= 1.2,
            "balance: dust would skip cells; lower the advection or the step");
        Check(Enum.GetValues<Difficulty>().All(d => balance.Start.Colonists.GetValueOrDefault(d)?.Values.Sum() > 0) && names.Count > 0,
            "balance: every difficulty needs at least one colonist, and there must be names");

        Check(balance.DaySeconds > 0, "balance: a day needs a length");
        Check(Enum.GetValues<Illness>().All(i => i == Illness.None || balance.Health.Illnesses.ContainsKey(i)), "balance: some illness has no data");
        Check(Math.Abs(balance.Stability.Weights.Values.Sum() - 100) < 1e-9, "balance: the weights of the stability must add up to 100");
        Check(balance.Stability.Levels.Count == Enum.GetValues<StabilityLevel>().Length - 1 && balance.Stability.Levels.Order().SequenceEqual(balance.Stability.Levels),
            "balance: each level of stability needs its beginning, in order");
        Check(buildings.Count(b => b.Crate) <= 1, "buildings: there can only be one supply crate");

        var ids = new HashSet<string>();
        foreach (var b in buildings)
        {
            Check(ids.Add(b.Id), $"buildings: duplicated id '{b.Id}'");
            Check(b.Width > 0 && b.Height > 0, $"buildings: '{b.Id}' has no size");
            Check(!b.Buildable || b.Cost.Count > 0, $"buildings: '{b.Id}' has no cost");
            Check(b.CostGrowth is 1 or (>= 1.10 and <= 1.18),
                $"buildings: '{b.Id}' cost growth must be 1 (infrastructure) or between 1.10 and 1.18");
            Check(!b.Buildable || b.BuildSeconds > 0, $"buildings: '{b.Id}' has no build time");
        }

        Check(sectors.Count > 0, "sectors: at least one is needed");
        foreach (var s in sectors)
            foreach (var start in s.StartBuildings)
                Check(ids.Contains(start.Id), $"sectors: '{s.Id}' starts with unknown building '{start.Id}'");

        var objectiveIds = new HashSet<string>();
        foreach (var o in objectives)
        {
            Check(objectiveIds.Add(o.Id), $"objectives: duplicated id '{o.Id}'");
            Check(o.Target > 0, $"objectives: '{o.Id}' has no target");
            var needsBuilding = o.Condition is ObjectiveCondition.BuildingBuilt or ObjectiveCondition.BuildingWorking;
            Check(!needsBuilding || (o.Subject is not null && ids.Contains(o.Subject)),
                $"objectives: '{o.Id}' needs a known building as subject");
            Check(o.Condition != ObjectiveCondition.ResourceProduced || Enum.TryParse<ResourceType>(o.Subject, true, out _),
                $"objectives: '{o.Id}' needs a known resource as subject");
        }

        return errors;
    }

    private sealed record BuildingsFile { public required List<BuildingDef> Buildings { get; init; } }
    private sealed record SectorsFile { public required List<SectorDef> Sectors { get; init; } }
    private sealed record ObjectivesFile { public required List<ObjectiveDef> Objectives { get; init; } }
    private sealed record NamesFile { public required List<string> Names { get; init; } }
}
