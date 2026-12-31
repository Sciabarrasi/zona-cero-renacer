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
    public const int CurrentFormat = 10;

    public required int Format { get; init; }
    public required DateTime SavedAtUtc { get; init; }
    public required string SectorId { get; init; }
    public required Difficulty Difficulty { get; init; }
    public required long Tick { get; init; }
    public required ulong RngState { get; init; }
    public required double[] Wind { get; init; }
    public required RainData Rain { get; init; }

    public required int Width { get; init; }
    public required int Height { get; init; }
    public required double[] Ground { get; init; }
    public required double[] Dust { get; init; }
    public required double[] Vegetation { get; init; }
    public required double[] SourceField { get; init; }
    public required double[] Dose { get; init; }
    /// <summary>One bit per true/false map of the cell.</summary>
    public required byte[] Flags { get; init; }
    /// <summary>What covers each cell: see <see cref="WaterKind"/>.</summary>
    public required byte[] Water { get; init; }
    public required List<HotspotData> Hotspots { get; init; }
    public required List<DrumData> Drums { get; init; }

    public required Dictionary<ResourceType, double> Resources { get; init; }
    public required List<BuildingData> Buildings { get; init; }
    public required List<Cable> Cables { get; init; }
    public required List<ColonistData> Colonists { get; init; }
    public required int NextBuildingId { get; init; }
    public required int NextColonistId { get; init; }
    public required List<SurveyData> Surveys { get; init; }
    public required int NextSurveyId { get; init; }
    public required Dictionary<Role, int> Request { get; init; }
    public required RaidData Raid { get; init; }
    public required double Stability { get; init; }
    public required double Shock { get; init; }
    public required bool IntroPending { get; init; }
    public required bool Tutorial { get; init; }
    public required AlarmLevel Alarm { get; init; }
    public required bool AlarmServed { get; init; }
    public required Dictionary<JobType, int> Priorities { get; init; }
    public required Stats Stats { get; init; }
    public required List<string> CompletedObjectives { get; init; }
    public required double ArrivalIn { get; init; }
    public required double ArrivalCooldown { get; init; }
    public required int StatePoints { get; init; }
    public required List<string> CompletedMilestones { get; init; }
    public required List<string> Blueprints { get; init; }
    public required Dictionary<string, int> Order { get; init; }
    public required int OrderSize { get; init; }
    public required double SupplyIn { get; init; }
    public required double SupplyCooldown { get; init; }
    public required Dictionary<ResourceType, double> Cargo { get; init; }
    public required int CargoPrice { get; init; }
    public required bool GameOver { get; init; }

    public static SaveData Capture(GameState s, DateTime savedAtUtc)
    {
        var g = s.Grid;
        var flags = new byte[g.Count];
        for (var i = 0; i < flags.Length; i++)
            flags[i] = (byte)((g.Measured[i] ? 1 : 0) | (g.Reclaimed[i] ? 2 : 0) | (g.Salvaged[i] ? 4 : 0)
                | (g.Debris[i] ? 8 : 0) | (g.Tree[i] ? 16 : 0) | (g.Marked[i] ? 32 : 0) | (g.Rock[i] ? 64 : 0));

        return new SaveData
        {
            Format = CurrentFormat,
            SavedAtUtc = savedAtUtc,
            SectorId = s.Sector.Id,
            Difficulty = s.Difficulty,
            Tick = s.Tick,
            RngState = s.Rng.State,
            Wind = [s.Wind.Angle, s.Wind.Speed, s.Wind.TargetAngle, s.Wind.TargetSpeed, s.Wind.HoldSeconds],
            Rain = new RainData(s.Rain.NextIn, s.Rain.Left, s.Rain.Announced),
            Width = g.Width,
            Height = g.Height,
            Ground = [.. g.Ground],
            Dust = [.. g.Dust],
            Vegetation = [.. g.Vegetation],
            SourceField = [.. g.SourceField],
            Dose = [.. g.Dose],
            Flags = flags,
            Water = [.. g.Water.Select(w => (byte)w)],
            Drums = [.. g.Drums.Select(d => new DrumData(d.Cell, d.Strength, d.Progress))],
            Hotspots = [.. g.Hotspots.Select(h => new HotspotData(h.Cell, h.InitialStrength, h.Strength))],
            Resources = Economy.Types.ToDictionary(t => t, s.Economy.Stock),
            Buildings = [.. s.Buildings.Select(b => new BuildingData(
                b.Id, b.Def.Id, b.X, b.Y, b.Width, b.Height, b.BuiltSeconds, b.Enabled, b.OutputBlocked, new(b.Paid),
                b.Condition, b.RepairProgress, b.Opened, b.AcceptsPeople, b.AcceptsTrade,
                [.. b.Furniture.Select(f => new FurnitureData(f.Id, f.Def.Id, f.X, f.Y, f.Turn, new(f.Paid), f.Enabled, f.OutputBlocked, f.Attended, f.Growth))], b.Turn, b.MineId, b.OreTotal, b.OreLeft))],
            Cables = [.. s.Cables],
            Colonists = [.. s.Colonists.Select(c => new ColonistData(
                c.Id, c.Name, c.X, c.Y, c.Job, c.Target, [.. c.Path.Skip(c.PathStep)], c.Health, c.Hydration, c.Nutrition,
                c.Protein, c.Rest, c.Radiation, c.Oxygen, c.Illness, c.Healing, c.TreatmentProgress, c.Convalescence,
                c.Tired, c.OutOfOxygen, c.Hungry, c.Withdrawn, c.EatingInBed, c.DecisionTimer, c.ReviewTimer, c.Role, c.Load, c.HasDrum))],
            NextBuildingId = s.NextBuildingId,
            NextColonistId = s.NextColonistId,
            Surveys = [.. s.Surveys.Select(v => new SurveyData(v.Id, v.X, v.Y, v.Width, v.Height, v.Progress))],
            NextSurveyId = s.NextSurveyId,
            Request = new(s.Request),
            Raid = new RaidData(s.Raid.NextIn, s.Raid.Size, [.. s.Raid.Path], s.Raid.Progress, s.Raid.Leaving),
            Stability = s.Stability,
            Shock = s.Shock,
            IntroPending = s.IntroPending,
            Tutorial = s.Tutorial,
            Alarm = s.Alarm,
            AlarmServed = s.AlarmServed,
            Priorities = new(s.Priorities),
            Stats = s.Stats.Copy(),
            CompletedObjectives = [.. s.CompletedObjectives.Order(StringComparer.Ordinal)],
            ArrivalIn = s.ArrivalIn,
            ArrivalCooldown = s.ArrivalCooldown,
            StatePoints = s.StatePoints,
            CompletedMilestones = [.. s.CompletedMilestones.Order(StringComparer.Ordinal)],
            Blueprints = [.. s.Blueprints.Order(StringComparer.Ordinal)],
            Order = new(s.Order),
            OrderSize = s.OrderSize,
            SupplyIn = s.SupplyIn,
            SupplyCooldown = s.SupplyCooldown,
            Cargo = new(s.Cargo),
            CargoPrice = s.CargoPrice,
            GameOver = s.GameOver,
        };
    }

    public Simulation Restore(GameConfig config)
    {
        var sector = config.Sectors.FirstOrDefault(x => x.Id == SectorId)
            ?? throw new SaveException($"Unknown sector '{SectorId}'.");
        var cells = Width * Height;
        if (Width <= 0 || Height <= 0 || Wind.Length != 5 || Flags.Length != cells || Water.Length != cells || Drums.Any(d => d.Cell < 0 || d.Cell >= cells)
            || new[] { Ground, Dust, Vegetation, SourceField, Dose }.Any(a => a.Length != cells))
            throw new SaveException("The map does not have the expected size.");

        var state = new GameState
        {
            Config = config, Sector = sector, Grid = new WorldGrid(Width, Height), Rng = new Rng(RngState), Difficulty = Difficulty,
            Tick = Tick, NextBuildingId = NextBuildingId, NextColonistId = NextColonistId,
            NextSurveyId = NextSurveyId, Stats = Stats.Copy(),
            ArrivalIn = ArrivalIn, ArrivalCooldown = ArrivalCooldown, GameOver = GameOver,
            Stability = Stability, Shock = Shock, IntroPending = IntroPending,
            Tutorial = Tutorial, Alarm = Alarm, AlarmServed = AlarmServed,
            StatePoints = StatePoints, SupplyIn = SupplyIn, SupplyCooldown = SupplyCooldown, CargoPrice = CargoPrice,
            OrderSize = Math.Clamp(OrderSize, 0, config.Supplies.Sizes.Count - 1),
        };
        (state.Raid.NextIn, state.Raid.Size, state.Raid.Path) = (Raid.NextIn, Raid.Size, [.. Raid.Path]);
        (state.Raid.Progress, state.Raid.Leaving) = (Raid.Progress, Raid.Leaving);
        (state.Wind.Angle, state.Wind.Speed) = (Wind[0], Wind[1]);
        (state.Wind.TargetAngle, state.Wind.TargetSpeed, state.Wind.HoldSeconds) = (Wind[2], Wind[3], Wind[4]);
        (state.Rain.NextIn, state.Rain.Left, state.Rain.Announced) = (Rain.NextIn, Rain.Left, Rain.Announced);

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
            g.Rock[i] = (Flags[i] & 64) != 0;
            g.Water[i] = (WaterKind)Water[i];
        }
        foreach (var d in Drums) g.Bury(new Drum { Cell = d.Cell, Strength = d.Strength, Progress = d.Progress });
        g.Recount();
        foreach (var h in Hotspots)
            g.Hotspots.Add(new Hotspot { Cell = h.Cell, InitialStrength = h.InitialStrength, Strength = h.Strength });

        foreach (var b in Buildings)
        {
            if (!config.HasBuilding(b.Def)) throw new SaveException($"Unknown building '{b.Def}'.");
            var building = new Building
            {
                Id = b.Id, Def = config.Building(b.Def), X = b.X, Y = b.Y, Width = b.Width, Height = b.Height, Turn = b.Turn & 3, Paid = new(b.Paid),
                BuiltSeconds = b.BuiltSeconds, Enabled = b.Enabled, OutputBlocked = b.OutputBlocked,
                Condition = b.Condition, RepairProgress = b.RepairProgress, Opened = b.Opened,
                AcceptsPeople = b.AcceptsPeople, AcceptsTrade = b.AcceptsTrade, MineId = b.Mine, OreTotal = b.OreTotal, OreLeft = b.OreLeft,
            };
            state.Buildings.Add(building);
            // From before there was anything inside the buildings.
            if (b.Furniture is null)
            {
                Interior.AddStarter(building, config);
                // Buildings used to do everything they could: they keep a machine of each kind, as long as it fits.
                foreach (var machine in config.Furniture.Where(f => f.Workers > 0 && !f.Produces.ContainsKey(ResourceType.Container) && f.Rooms.Contains(b.Def) && building.Furniture.All(x => x.Def != f)))
                    if (Interior.FindSpot(building, machine) is { } spot) Interior.Add(building, machine, spot.X, spot.Y, spot.Turn, []);
            }
            else
                foreach (var f in b.Furniture)
                {
                    if (!config.HasFurniture(f.Def)) throw new SaveException($"Unknown furniture '{f.Def}'.");
                    building.Furniture.Add(new Furniture
                    {
                        Id = f.Id, Def = config.FurnitureOf(f.Def), X = f.X, Y = f.Y, Turn = f.Turn, Paid = new(f.Paid),
                        Enabled = f.Enabled, OutputBlocked = f.OutputBlocked, Attended = f.Attended, Growth = f.Growth,
                    });
                }
        }
        // From when mines never ended: each one gets now the vein that its mountain would have.
        foreach (var mine in state.Buildings.Where(b => b.Def.Mine && b.OreTotal < 0))
            mine.OreTotal = mine.OreLeft = MiningSystem.OreAround(state, g.Index((int)mine.CenterX, (int)mine.CenterY), mine);
        state.Cables.AddRange(Cables);
        foreach (var c in Colonists)
            state.Colonists.Add(new Colonist
            {
                Id = c.Id, Name = c.Name, X = c.X, Y = c.Y, Job = c.Job, Target = c.Target, Path = [.. c.Path],
                Health = c.Health, Hydration = c.Hydration, Nutrition = c.Nutrition, Protein = c.Protein, Rest = c.Rest,
                Radiation = c.Radiation, Oxygen = c.Oxygen, Illness = c.Illness, Healing = c.Healing,
                TreatmentProgress = c.TreatmentProgress, Convalescence = c.Convalescence, Tired = c.Tired,
                OutOfOxygen = c.OutOfOxygen, Hungry = c.Hungry, Withdrawn = c.Withdrawn, EatingInBed = c.EatingInBed,
                DecisionTimer = c.DecisionTimer, ReviewTimer = c.ReviewTimer, Role = c.Role, Load = c.Load, HasDrum = c.HasDrum,
            });

        foreach (var (type, amount) in Resources) state.Economy.SetStock(type, amount);
        foreach (var (job, priority) in Priorities) state.Priorities[job] = priority;
        foreach (var v in Surveys)
            state.Surveys.Add(new Survey { Id = v.Id, X = v.X, Y = v.Y, Width = v.Width, Height = v.Height, Progress = v.Progress });
        foreach (var (role, count) in Request) state.Request[role] = count;
        state.CompletedObjectives.UnionWith(CompletedObjectives);
        state.CompletedMilestones.UnionWith(CompletedMilestones);
        state.Blueprints.UnionWith(Blueprints);
        foreach (var (crate, count) in Order) if (config.Supplies.Crates.Any(c => c.Id == crate)) state.Order[crate] = count;
        foreach (var (type, amount) in Cargo) state.Cargo[type] = amount;

        state.OnBuildingsChanged();
        // The dose is refreshed every few ticks, so the one in force is restored instead of recalculated.
        SourceField.CopyTo(g.SourceField, 0);
        Dose.CopyTo(g.Dose, 0);
        return new Simulation(state);
    }
}

public sealed record HotspotData(int Cell, double InitialStrength, double Strength);

public sealed record DrumData(int Cell, double Strength, double Progress);

public sealed record BuildingData(
    int Id, string Def, int X, int Y, int Width, int Height, double BuiltSeconds, bool Enabled, bool OutputBlocked,
    Dictionary<ResourceType, double> Paid, double Condition, double RepairProgress, bool Opened,
    bool AcceptsPeople, bool AcceptsTrade, List<FurnitureData>? Furniture,
    int Turn = 0, // Without it, it is from before buildings could be turned.
    int Mine = -1,
    double OreTotal = -1, // Without it, it is from before the veins ended.
    double OreLeft = -1);

public sealed record FurnitureData(
    int Id, string Def, int X, int Y, int Turn, Dictionary<ResourceType, double> Paid, bool Enabled, bool OutputBlocked, bool Attended, double Growth);

public sealed record RaidData(double NextIn, int Size, int[] Path, double Progress, bool Leaving);

public sealed record RainData(double NextIn, double Left, bool Announced);

public sealed record SurveyData(int Id, int X, int Y, int Width, int Height, double Progress);

public sealed record ColonistData(
    int Id, string Name, double X, double Y, JobType Job, int Target, int[] Path, double Health, double Hydration,
    double Nutrition, double Protein, double Rest, double Radiation, double Oxygen, Illness Illness, double Healing,
    double TreatmentProgress, double Convalescence, bool Tired, bool OutOfOxygen, bool Hungry, bool Withdrawn,
    bool EatingInBed, double DecisionTimer, double ReviewTimer, Role Role, double Load, bool HasDrum = false);

/// <summary>A game of an old version that cannot be converted.</summary>
public sealed class OutdatedSaveException() : SaveException("The format is no longer supported.");

/// <summary>The file exists but cannot be used.</summary>
public class SaveException(string message, Exception? inner = null) : Exception(message, inner);
