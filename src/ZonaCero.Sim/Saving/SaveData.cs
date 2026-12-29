using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Saving;

/// <summary>
/// Copy of a game, ready to be written. Capturing it is quick and is done between ticks;
/// turning it into text and writing it can then happen on another thread.
/// </summary>
public sealed record SaveData
{
    /// <summary>Raise it when the format changes, and add the conversion in <see cref="SaveSerializer"/>.</summary>
    public const int CurrentFormat = 1;

    public required int Format { get; init; }
    public required DateTime SavedAtUtc { get; init; }
    public required string SectorId { get; init; }
    public required long Tick { get; init; }
    public required ulong RngState { get; init; }
    public required double[] Wind { get; init; }

    public required int Width { get; init; }
    public required int Height { get; init; }
    public required double[] Ground { get; init; }
    public required double[] Dust { get; init; }
    public required double[] Vegetation { get; init; }
    public required double[] SourceField { get; init; }
    public required double[] Dose { get; init; }
    /// <summary>One bit per true/false map of the cell.</summary>
    public required byte[] Flags { get; init; }
    public required List<HotspotData> Hotspots { get; init; }

    public required Dictionary<ResourceType, double> Resources { get; init; }
    public required List<BuildingData> Buildings { get; init; }
    public required List<ColonistData> Colonists { get; init; }
    public required int NextBuildingId { get; init; }
    public required int NextColonistId { get; init; }
    public required Dictionary<JobType, int> Priorities { get; init; }
    public required Stats Stats { get; init; }
    public required List<string> CompletedObjectives { get; init; }
    public required double MeasureCooldown { get; init; }
    public required double CleanCooldown { get; init; }
    public required double ArrivalIn { get; init; }
    public required double ArrivalCooldown { get; init; }
    public required bool GameOver { get; init; }

    public static SaveData Capture(GameState s, DateTime savedAtUtc)
    {
        var g = s.Grid;
        var flags = new byte[g.Count];
        for (var i = 0; i < flags.Length; i++)
            flags[i] = (byte)((g.Measured[i] ? 1 : 0) | (g.Reclaimed[i] ? 2 : 0) | (g.Salvaged[i] ? 4 : 0)
                | (g.Debris[i] ? 8 : 0) | (g.Tree[i] ? 16 : 0) | (g.Marked[i] ? 32 : 0));

        return new SaveData
        {
            Format = CurrentFormat,
            SavedAtUtc = savedAtUtc,
            SectorId = s.Sector.Id,
            Tick = s.Tick,
            RngState = s.Rng.State,
            Wind = [s.Wind.Angle, s.Wind.Speed, s.Wind.TargetAngle, s.Wind.TargetSpeed, s.Wind.HoldSeconds],
            Width = g.Width,
            Height = g.Height,
            Ground = [.. g.Ground],
            Dust = [.. g.Dust],
            Vegetation = [.. g.Vegetation],
            SourceField = [.. g.SourceField],
            Dose = [.. g.Dose],
            Flags = flags,
            Hotspots = [.. g.Hotspots.Select(h => new HotspotData(h.Cell, h.InitialStrength, h.Strength))],
            Resources = Economy.Types.ToDictionary(t => t, s.Economy.Stock),
            Buildings = [.. s.Buildings.Select(b => new BuildingData(
                b.Id, b.Def.Id, b.X, b.Y, b.BuiltSeconds, b.Enabled, b.OutputBlocked, new(b.Paid)))],
            Colonists = [.. s.Colonists.Select(c => new ColonistData(
                c.Id, c.Name, c.X, c.Y, c.Job, c.Target, [.. c.Path.Skip(c.PathStep)], c.Health, c.Hydration, c.Nutrition,
                c.Rest, c.Dose, c.ShiftUsed, c.Tired, c.Sick, c.ShiftOver, c.DecisionTimer, c.ReviewTimer))],
            NextBuildingId = s.NextBuildingId,
            NextColonistId = s.NextColonistId,
            Priorities = new(s.Priorities),
            Stats = new Stats
            {
                CleanedCells = s.Stats.CleanedCells,
                ColonistCleanedCells = s.Stats.ColonistCleanedCells,
                HotspotsRemoved = s.Stats.HotspotsRemoved,
                Deaths = s.Stats.Deaths,
                Arrivals = s.Stats.Arrivals,
                ContaminationRemoved = s.Stats.ContaminationRemoved,
            },
            CompletedObjectives = [.. s.CompletedObjectives.Order(StringComparer.Ordinal)],
            MeasureCooldown = s.MeasureCooldown,
            CleanCooldown = s.CleanCooldown,
            ArrivalIn = s.ArrivalIn,
            ArrivalCooldown = s.ArrivalCooldown,
            GameOver = s.GameOver,
        };
    }

    public Simulation Restore(GameConfig config)
    {
        var sector = config.Sectors.FirstOrDefault(x => x.Id == SectorId)
            ?? throw new SaveException($"Unknown sector '{SectorId}'.");
        var cells = Width * Height;
        if (Width <= 0 || Height <= 0 || Wind.Length != 5 || Flags.Length != cells
            || new[] { Ground, Dust, Vegetation, SourceField, Dose }.Any(a => a.Length != cells))
            throw new SaveException("The map does not have the expected size.");

        var state = new GameState
        {
            Config = config, Sector = sector, Grid = new WorldGrid(Width, Height), Rng = new Rng(RngState),
            Tick = Tick, NextBuildingId = NextBuildingId, NextColonistId = NextColonistId,
            MeasureCooldown = MeasureCooldown, CleanCooldown = CleanCooldown,
            ArrivalIn = ArrivalIn, ArrivalCooldown = ArrivalCooldown, GameOver = GameOver,
        };
        (state.Wind.Angle, state.Wind.Speed) = (Wind[0], Wind[1]);
        (state.Wind.TargetAngle, state.Wind.TargetSpeed, state.Wind.HoldSeconds) = (Wind[2], Wind[3], Wind[4]);

        var g = state.Grid;
        Ground.CopyTo(g.Ground, 0);
        Dust.CopyTo(g.Dust, 0);
        Vegetation.CopyTo(g.Vegetation, 0);
        for (var i = 0; i < cells; i++)
        {
            g.Measured[i] = (Flags[i] & 1) != 0;
            g.Reclaimed[i] = (Flags[i] & 2) != 0;
            g.Salvaged[i] = (Flags[i] & 4) != 0;
            g.Debris[i] = (Flags[i] & 8) != 0;
            g.Tree[i] = (Flags[i] & 16) != 0;
            g.Marked[i] = (Flags[i] & 32) != 0;
        }
        g.MeasuredCount = g.Measured.Count(m => m);
        g.ReclaimedCount = g.Reclaimed.Count(r => r);
        foreach (var h in Hotspots)
            g.Hotspots.Add(new Hotspot { Cell = h.Cell, InitialStrength = h.InitialStrength, Strength = h.Strength });

        foreach (var b in Buildings)
        {
            if (!config.HasBuilding(b.Def)) throw new SaveException($"Unknown building '{b.Def}'.");
            state.Buildings.Add(new Building
            {
                Id = b.Id, Def = config.Building(b.Def), X = b.X, Y = b.Y, Paid = new(b.Paid),
                BuiltSeconds = b.BuiltSeconds, Enabled = b.Enabled, OutputBlocked = b.OutputBlocked,
            });
        }
        foreach (var c in Colonists)
            state.Colonists.Add(new Colonist
            {
                Id = c.Id, Name = c.Name, X = c.X, Y = c.Y, Job = c.Job, Target = c.Target, Path = [.. c.Path],
                Health = c.Health, Hydration = c.Hydration, Nutrition = c.Nutrition, Rest = c.Rest, Dose = c.Dose,
                ShiftUsed = c.ShiftUsed, Tired = c.Tired, Sick = c.Sick, ShiftOver = c.ShiftOver,
                DecisionTimer = c.DecisionTimer, ReviewTimer = c.ReviewTimer,
            });

        foreach (var (type, amount) in Resources) state.Economy.SetStock(type, amount);
        foreach (var (job, priority) in Priorities) state.Priorities[job] = priority;
        state.Stats.CleanedCells = Stats.CleanedCells;
        state.Stats.ColonistCleanedCells = Stats.ColonistCleanedCells;
        state.Stats.HotspotsRemoved = Stats.HotspotsRemoved;
        state.Stats.Deaths = Stats.Deaths;
        state.Stats.Arrivals = Stats.Arrivals;
        state.Stats.ContaminationRemoved = Stats.ContaminationRemoved;
        state.CompletedObjectives.UnionWith(CompletedObjectives);

        state.OnBuildingsChanged();
        // The dose is refreshed every few ticks, so the one in force is restored instead of recalculated.
        SourceField.CopyTo(g.SourceField, 0);
        Dose.CopyTo(g.Dose, 0);
        return new Simulation(state);
    }
}

public sealed record HotspotData(int Cell, double InitialStrength, double Strength);

public sealed record BuildingData(
    int Id, string Def, int X, int Y, double BuiltSeconds, bool Enabled, bool OutputBlocked,
    Dictionary<ResourceType, double> Paid);

public sealed record ColonistData(
    int Id, string Name, double X, double Y, JobType Job, int Target, int[] Path, double Health, double Hydration,
    double Nutrition, double Rest, double Dose, double ShiftUsed, bool Tired, bool Sick, bool ShiftOver,
    double DecisionTimer, double ReviewTimer);

/// <summary>The file exists but cannot be used.</summary>
public sealed class SaveException(string message, Exception? inner = null) : Exception(message, inner);
