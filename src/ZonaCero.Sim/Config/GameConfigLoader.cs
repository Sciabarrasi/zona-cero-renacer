using System.Text.Json;
using System.Text.Json.Serialization;

namespace ZonaCero.Sim.Config;

/// <summary>Turns the JSON texts into a validated configuration. It never touches the disk: the caller supplies the texts.</summary>
public static class GameConfigLoader
{
    public static readonly IReadOnlyList<string> FileNames =
        ["balance.json", "buildings.json", "furniture.json", "sectors.json", "objectives.json", "milestones.json", "supplies.json", "names.json"];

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
        var furniture = Parse<FurnitureFile>(readFile, "furniture.json").Furniture;
        var sectors = Parse<SectorsFile>(readFile, "sectors.json").Sectors;
        var objectives = Parse<ObjectivesFile>(readFile, "objectives.json").Objectives;
        var milestones = Parse<MilestonesFile>(readFile, "milestones.json").Milestones;
        var supplies = Parse<SuppliesFile>(readFile, "supplies.json").Supplies;
        var names = Parse<NamesFile>(readFile, "names.json").Names;

        var errors = Validate(balance, buildings, furniture, sectors, objectives, milestones, supplies, names);
        if (errors.Count > 0)
            throw new InvalidDataException("Invalid game data:\n" + string.Join('\n', errors));

        return new GameConfig(balance, buildings, furniture, sectors, objectives, milestones, supplies, names);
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
        BalanceConfig balance, List<BuildingDef> buildings, List<FurnitureDef> furniture, List<SectorDef> sectors,
        List<ObjectiveDef> objectives, List<MilestoneDef> milestones, SuppliesConfig supplies, List<string> names)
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

        foreach (var b in buildings)
        {
            Check(b.Blueprint >= 0 && (b.Blueprint == 0 || b.Buildable), $"buildings: '{b.Id}' has a blueprint that is of no use");
            Check(b.Improves is null || ids.Contains(b.Improves) && b.Improves != b.Id && b.Blueprint > 0, $"buildings: '{b.Id}' improves nothing known, or has no blueprint");
        }

        var pieces = new Dictionary<string, FurnitureDef>();
        foreach (var f in furniture)
        {
            Check(pieces.TryAdd(f.Id, f), $"furniture: duplicated id '{f.Id}'");
            Check(f.Width > 0 && f.Height > 0 && f.Cost.Count > 0, $"furniture: '{f.Id}' needs a size and a cost");
            Check(f.Rooms.Count > 0 && f.Rooms.All(r => buildings.Any(b => b.Id == r && b.Interior)), $"furniture: '{f.Id}' has no building to go in");
            Check(f.CycleSeconds == 0 || f.Care > 0, $"furniture: '{f.Id}' is a crop that nobody looks after");
        }
        foreach (var b in buildings)
        {
            Check(b.Interior || b.Starter.Count == 0, $"buildings: '{b.Id}' has furniture but no interior");
            var taken = new HashSet<(int, int)>();
            foreach (var s in b.Starter)
            {
                if (!pieces.TryGetValue(s.Id, out var piece) || !piece.Rooms.Contains(b.Id)) { errors.Add($"buildings: '{b.Id}' starts with '{s.Id}', which does not go there"); continue; }
                foreach (var tile in Colony.Interior.Tiles(piece, s.X, s.Y, s.Turn))
                    Check(Colony.Interior.Contains(b.Width, b.Height, tile.X, tile.Y) && taken.Add(tile), $"buildings: '{s.Id}' does not fit in '{b.Id}'");
            }
        }
        Check(0 <= balance.Sun.Sunrise && balance.Sun.Sunrise < balance.Sun.Sunset && balance.Sun.Sunset <= 24, "balance: the sun must rise before it sets");
        Check(balance.Mining is { LoadSize: > 0, SecondsPerUnit: > 0, PostReach: >= 1, EntranceGap: >= 0 }, "balance: miners need a load, a time per unit and a reach for their post");
        Check(buildings.Count(b => b.Mine) == 1 && buildings.Any(b => b is { MinerPost: true, Buildable: true }), "buildings: there must be a mine, and a miners' post to open it");
        Check(buildings.All(b => !b.Mine || b.Width == b.Height && b.Width % 2 == 1), "buildings: the mine must be square, with a middle");
        Check(balance.Mining is { VeinRadius: > 0, OrePerCell: > 0, MinOre: > 0, WarnBelow: > 0 and < 1 }, "balance: veins need a size and a warning");
        Check(balance.Distribution is { StartReach: > 0, StationReach: > 0, LossPerCell: > 0, MinService: > 0 and < 1 }, "balance: the distribution needs a reach, a loss and a minimum");
        Check(balance.Bridges.MaxLength > 2 && balance.Drums is { SecondsToUnearth: > 0, Waste: > 0 }, "balance: bridges need a length, and the drums a time and a waste");
        Check(buildings.All(b => !b.Bridge || b is { Width: 2, Height: 2, NeedsConnection: false, Seals: false }), "buildings: a bridge is two cells wide, and is not part of the base");
        Check(buildings.All(b => !b.Riverside || b.Width == b.Height), "buildings: what goes on the bank must be square, to be turned towards the river");
        Check(balance.Turbine.StartsAt < balance.Turbine.FullAt, "balance: turbines must start before they reach their maximum");

        Check(sectors.Count > 0, "sectors: at least one is needed");
        foreach (var s in sectors)
        {
            foreach (var start in s.StartBuildings)
                Check(ids.Contains(start.Id), $"sectors: '{s.Id}' starts with unknown building '{start.Id}'");
            Check(s.Mountains.Layouts.Count > 0 && s.Mountains.Layouts.All(l => l.Weight > 0), $"sectors: '{s.Id}' needs layouts for its mountains");
            Check(new[] { s.Mountains.Share, s.Mountains.NearOpen, s.Mountains.CragRadius }.Concat(s.Mountains.Layouts.SelectMany(l => new[] { l.Share, l.Length, l.Thickness, l.MassifRadius }))
                .All(r => r.Length == 2 && r[0] > 0 && r[0] <= r[1]), $"sectors: the mountains of '{s.Id}' need pairs of a minimum and a maximum");
            Check(new[] { s.Waters.RiverWidth, s.Waters.RiverDistance, s.Waters.RiverSwing, s.Waters.SwampRadius, s.Dumps.Strength, s.Dumps.Nearest, [.. s.Waters.Swamps], [.. s.Dumps.Count], [.. s.Dumps.Drums] }
                .All(r => r.Length == 2 && r[0] >= 0 && r[0] <= r[1]), $"sectors: the waters and the dumps of '{s.Id}' need pairs of a minimum and a maximum");
        }

        Check(objectives.Any(o => o.Essential) && objectives.All(o => !o.Essential || o.Track == ObjectiveTrack.Tutorial), "objectives: what is essential belongs to the tutorial, and there must be something");
        var objectiveIds = new HashSet<string>();
        foreach (var o in objectives)
        {
            Check(objectiveIds.Add(o.Id), $"objectives: duplicated id '{o.Id}'");
            CheckGoal("objectives", o.Id, o.Condition, o.Subject, o.Target);
        }
        var milestoneIds = new HashSet<string>();
        foreach (var m in milestones)
        {
            Check(milestoneIds.Add(m.Id), $"milestones: duplicated id '{m.Id}'");
            Check(m.Points > 0 && m.Stage is >= 1 and <= 5, $"milestones: '{m.Id}' needs points and a stage from 1 to 5");
            CheckGoal("milestones", m.Id, m.Condition, m.Subject, m.Target);
        }
        Check(supplies.CratesPerFlight > 0 && supplies.Sizes.Count > 0 && supplies.Sizes.All(s => s is { Contents: > 0, Price: > 0 }), "supplies: a flight needs crates and sizes");
        Check(supplies.Crates.Count > 0 && supplies.Crates.All(c => c.Price > 0 && c.Contents.Count > 0) && supplies.Crates.DistinctBy(c => c.Id).Count() == supplies.Crates.Count,
            "supplies: every crate needs its own id, a price and contents");

        return errors;

        void CheckGoal(string file, string id, ObjectiveCondition condition, string? subject, double target)
        {
            Check(target > 0, $"{file}: '{id}' has no target");
            var needsBuilding = condition is ObjectiveCondition.BuildingBuilt or ObjectiveCondition.BuildingWorking;
            Check(!needsBuilding || (subject is not null && ids.Contains(subject)),
                $"{file}: '{id}' needs a known building as subject");
            Check(condition != ObjectiveCondition.Furnished || (subject is not null && pieces.ContainsKey(subject)),
                $"{file}: '{id}' needs a known piece of furniture as subject");
            Check(condition != ObjectiveCondition.ResourceProduced || Enum.TryParse<ResourceType>(subject, true, out _),
                $"{file}: '{id}' needs a known resource as subject");
        }
    }

    private sealed record BuildingsFile { public required List<BuildingDef> Buildings { get; init; } }
    private sealed record FurnitureFile { public required List<FurnitureDef> Furniture { get; init; } }
    private sealed record SectorsFile { public required List<SectorDef> Sectors { get; init; } }
    private sealed record ObjectivesFile { public required List<ObjectiveDef> Objectives { get; init; } }
    private sealed record MilestonesFile { public required List<MilestoneDef> Milestones { get; init; } }
    private sealed record SuppliesFile { public required SuppliesConfig Supplies { get; init; } }
    private sealed record NamesFile { public required List<string> Names { get; init; } }
}
