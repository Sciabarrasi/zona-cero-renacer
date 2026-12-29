using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Needs, decisions and work of the colonists.</summary>
public sealed class ColonistSystem
{
    private const int WanderRadius = 4;
    private const double WanderPauseSeconds = 4;
    /// <summary>How many cells of distance an empty store is worth when choosing where to work.</summary>
    private const double UrgencyWeight = 25;

    private static readonly JobType[] AssignableJobs = [JobType.Build, JobType.Operate, JobType.Clean];

    private readonly Pathfinder _pathfinder = new();
    private readonly HashSet<int> _reservedCells = [];

    public void Step(GameState state, double dt, List<SimEvent> events)
    {
        var config = state.Config.Balance.Colonists;
        for (var i = state.Colonists.Count - 1; i >= 0; i--)
        {
            var c = state.Colonists[i];
            var cause = UpdateBody(state, c, dt);
            if (cause is null) continue;
            state.Colonists.RemoveAt(i);
            state.Stats.Deaths++;
            events.Add(new SimEvent(SimEventType.ColonistDied, Text: c.Name, Detail: cause));
        }

        foreach (var c in state.Colonists)
        {
            c.DecisionTimer -= dt;
            c.ReviewTimer -= dt;
            if (c.DecisionTimer <= 0)
            {
                c.DecisionTimer += config.DecisionSeconds;
                Decide(state, c);
            }
            if (!c.Arrived) Walk(state, c, dt);
            else Work(state, c, dt, events);
        }
    }

    public static int CellOf(GameState state, Colonist c) =>
        state.Grid.Index((int)Math.Round(c.X), (int)Math.Round(c.Y));

    /// <summary>Work speed: from 1 (in good shape) down to a minimum when irradiated, thirsty or hungry.</summary>
    public static double Efficiency(GameState state, Colonist c)
    {
        var config = state.Config.Balance.Colonists;
        var dose = 1 - Math.Clamp((c.Dose - config.DoseWeakFrom) / (config.DoseLethalAt - config.DoseWeakFrom), 0, 1);
        var supplies = 0.5 + 0.5 * Math.Min(1, 2 * Math.Min(c.Hydration, c.Nutrition));
        return Math.Max(config.MinEfficiency, dose * supplies * (0.5 + c.Health / 200));
    }

    /// <summary>Accumulates dose and spends water, food and rest. Returns the cause of death, if any.</summary>
    private static string? UpdateBody(GameState state, Colonist c, double dt)
    {
        var config = state.Config.Balance.Colonists;
        var economy = state.Economy;
        var minutes = dt / 60;

        var water = config.WaterPerMinute * minutes;
        c.Hydration = economy.Take(ResourceType.Water, water, "colonists") >= water * 0.999
            ? Math.Min(1, c.Hydration + dt / 20)
            : Math.Max(0, c.Hydration - dt / config.ThirstSeconds);
        var food = config.FoodPerMinute * minutes;
        c.Nutrition = economy.Take(ResourceType.Food, food, "colonists") >= food * 0.999
            ? Math.Min(1, c.Nutrition + dt / 20)
            : Math.Max(0, c.Nutrition - dt / config.HungerSeconds);

        var dose = RadiationSystem.DoseInside(state, CellOf(state, c));
        c.Dose += dose * config.DosePerMicrosievertSecond * dt;
        if (dose < config.DoseRecoveryBelow) c.Dose = Math.Max(0, c.Dose - config.DoseRecoveryPerMinute * minutes);

        var level = state.Config.Balance.Radiation.LevelOf(dose);
        c.ShiftUsed = level switch
        {
            RadiationLevel.Safe => Math.Max(0, c.ShiftUsed - dt / config.ShiftRecoverySeconds),
            RadiationLevel.Caution => Math.Min(1, c.ShiftUsed + dt / config.CautionShiftSeconds),
            RadiationLevel.Danger => Math.Min(1, c.ShiftUsed + dt / config.DangerShiftSeconds),
            _ => 1,
        };

        var sleeping = c is { Job: JobType.Rest, Arrived: true };
        c.Rest = sleeping
            ? Math.Min(1, c.Rest + dt / config.SleepSeconds)
            : Math.Max(0, c.Rest - dt / config.AwakeSeconds);

        if (c.Rest < config.TiredBelow) c.Tired = true; else if (c.Rest >= 1) c.Tired = false;
        if (c.Dose >= config.DoseSickFrom) c.Sick = true; else if (c.Dose <= config.DoseHealedAt) c.Sick = false;
        if (c.ShiftUsed >= 1) c.ShiftOver = true; else if (c.ShiftUsed <= 0) c.ShiftOver = false;

        var starving = (c.Hydration <= 0 ? 1 : 0) + (c.Nutrition <= 0 ? 1 : 0);
        if (starving > 0) c.Health -= starving * config.StarvingHealthPerMinute * minutes;
        else if (c.Sick) c.Health -= config.SickHealthPerMinute * minutes * (sleeping ? 0 : 1);
        else c.Health = Math.Min(100, c.Health + config.HealthRegenPerMinute * minutes);

        if (c.Dose >= config.DoseLethalAt) return "radiation";
        if (c.Health > 0) return null;
        return c.Hydration <= 0 ? "thirst" : c.Nutrition <= 0 ? "hunger" : "radiation";
    }

    private void Decide(GameState state, Colonist c)
    {
        var config = state.Config.Balance.Colonists;

        if (c.MustRest)
        {
            if (c.Job != JobType.Rest) GoToRest(state, c);
            return;
        }
        if (c.Job == JobType.Rest) c.Job = JobType.None;
        if (!IsJobStillValid(state, c)) Assign(state, c, JobType.None, -1);

        var hasWork = c.Job is JobType.Build or JobType.Operate or JobType.Clean;
        if (hasWork && c.ReviewTimer > 0) return;
        c.ReviewTimer = config.ReviewSeconds;

        // Only something of a strictly higher priority is worth dropping the current task for.
        var minimum = hasWork ? state.Priorities[c.Job] + 1 : 1;
        for (var priority = 3; priority >= minimum; priority--)
            foreach (var job in AssignableJobs)
                if (state.Priorities[job] == priority && FindTarget(state, c, job) is var target and >= 0)
                {
                    Assign(state, c, job, target);
                    return;
                }

        if (!hasWork && c.Arrived) Wander(state, c);
    }

    private static bool IsJobStillValid(GameState state, Colonist c) => c.Job switch
    {
        JobType.Build => state.Priorities[c.Job] > 0 && state.BuildingById(c.Target) is { Completed: false },
        JobType.Operate => state.Priorities[c.Job] > 0 && state.BuildingById(c.Target) is { WantsWorkers: true },
        JobType.Clean => state.Priorities[c.Job] > 0 && CanBeCleaned(state, c.Target),
        _ => true,
    };

    private static bool CanBeCleaned(GameState state, int cell) =>
        state.Grid.Marked[cell]
        && state.Economy.Fill(ResourceType.Waste) < state.Config.Balance.Waste.ColonistsStopAtFill
        && state.Config.Balance.Radiation.LevelOf(RadiationSystem.DoseInside(state, cell)) < RadiationLevel.Lethal;

    private int FindTarget(GameState state, Colonist c, JobType job)
    {
        int best = -1;
        var bestScore = double.MaxValue;
        void Consider(int target, double x, double y, double extra)
        {
            var score = Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) + extra;
            if (score >= bestScore) return;
            bestScore = score;
            best = target;
        }

        switch (job)
        {
            case JobType.Build:
                foreach (var b in state.Buildings)
                    if (!b.Completed && Assigned(state, c, job, b.Id) < state.Config.Balance.Colonists.BuildersPerSite)
                        Consider(b.Id, b.CenterX, b.CenterY, 0);
                break;
            case JobType.Operate:
                foreach (var b in state.Buildings)
                    if (b.WantsWorkers && Assigned(state, c, job, b.Id) < b.Def.Workers)
                        Consider(b.Id, b.CenterX, b.CenterY, Abundance(state, b) * UrgencyWeight);
                break;
            case JobType.Clean:
                _reservedCells.Clear();
                foreach (var other in state.Colonists)
                    if (other != c && other.Job == JobType.Clean) _reservedCells.Add(other.Target);
                for (var cell = 0; cell < state.Grid.Count; cell++)
                    if (state.Grid.Marked[cell] && !_reservedCells.Contains(cell) && CanBeCleaned(state, cell))
                        Consider(cell, state.Grid.X(cell), state.Grid.Y(cell), 0);
                break;
        }
        return best;
    }

    /// <summary>0 = what this building makes is urgently needed, 1 = there is plenty.</summary>
    private static double Abundance(GameState state, Building b)
    {
        if (b.Def.Consumes.ContainsKey(ResourceType.Waste))
            return 1 - Math.Min(1, state.Economy.Fill(ResourceType.Waste));
        var abundance = 1.0;
        foreach (var type in b.Def.Produces.Keys)
            abundance = Math.Min(abundance, state.Economy.Fill(type));
        return abundance;
    }

    private static int Assigned(GameState state, Colonist except, JobType job, int target)
    {
        var count = 0;
        foreach (var other in state.Colonists)
            if (other != except && other.Job == job && other.Target == target)
                count++;
        return count;
    }

    private void Assign(GameState state, Colonist c, JobType job, int target)
    {
        c.Job = job;
        c.Target = target;
        c.Path = [];
        c.PathStep = 0;
        var destination = job switch
        {
            JobType.Build or JobType.Operate or JobType.Rest when state.BuildingById(target) is { } b =>
                state.Grid.Index((int)b.CenterX, (int)b.CenterY),
            JobType.Clean or JobType.Wander => target,
            _ => -1,
        };
        if (destination >= 0) c.Path = _pathfinder.Find(state, CellOf(state, c), destination);
    }

    private void GoToRest(GameState state, Colonist c)
    {
        Building? best = null;
        var bestDistance = double.MaxValue;
        foreach (var b in state.Buildings)
        {
            if (!b.Completed || b.Def.Beds == 0) continue;
            var distance = Math.Max(Math.Abs(b.CenterX - c.X), Math.Abs(b.CenterY - c.Y));
            if (distance >= bestDistance) continue;
            best = b;
            bestDistance = distance;
        }
        if (best is not null) Assign(state, c, JobType.Rest, best.Id);
    }

    /// <summary>With nothing to do they stroll near the shelter, only where it is safe.</summary>
    private void Wander(GameState state, Colonist c)
    {
        c.ReviewTimer = 0;
        c.DecisionTimer = WanderPauseSeconds * (0.5 + state.Rng.NextDouble());
        var shelter = state.Buildings[0];
        for (var attempt = 0; attempt < 8; attempt++)
        {
            var x = (int)shelter.CenterX + state.Rng.Range(-WanderRadius, WanderRadius + 1);
            var y = (int)shelter.CenterY + state.Rng.Range(-WanderRadius, WanderRadius + 1);
            if (!state.Grid.Contains(x, y)) continue;
            var cell = state.Grid.Index(x, y);
            if (state.Grid.BuildingAt[cell] >= 0) continue;
            if (state.Config.Balance.Radiation.LevelOf(state.Grid.Dose[cell]) != RadiationLevel.Safe) continue;
            Assign(state, c, JobType.Wander, cell);
            return;
        }
        // Nowhere safe outside: better indoors.
        if (state.BuildingAt(CellOf(state, c)) is not { Def.Beds: > 0 })
            Assign(state, c, JobType.Wander, state.Grid.Index((int)shelter.CenterX, (int)shelter.CenterY));
    }

    private static void Walk(GameState state, Colonist c, double dt)
    {
        var config = state.Config.Balance.Colonists;
        var onCorridor = state.BuildingAt(CellOf(state, c)) is { Def.Corridor: true };
        var left = config.SpeedCellsPerSecond * (onCorridor ? config.CorridorSpeedFactor : 1) * dt;
        while (left > 0 && !c.Arrived)
        {
            var next = c.Path[c.PathStep];
            double dx = state.Grid.X(next) - c.X, dy = state.Grid.Y(next) - c.Y;
            var distance = Math.Sqrt(dx * dx + dy * dy);
            if (distance <= left)
            {
                c.X = state.Grid.X(next);
                c.Y = state.Grid.Y(next);
                c.PathStep++;
                left -= distance;
            }
            else
            {
                c.X += dx / distance * left;
                c.Y += dy / distance * left;
                left = 0;
            }
        }
    }

    private void Work(GameState state, Colonist c, double dt, List<SimEvent> events)
    {
        var amount = Efficiency(state, c) * dt;
        switch (c.Job)
        {
            case JobType.Build when state.BuildingById(c.Target) is { Completed: false } site:
                site.BuiltSeconds += amount;
                if (!site.Completed) break;
                state.OnBuildingsChanged();
                events.Add(new SimEvent(SimEventType.BuildingCompleted, Cell: state.Grid.Index(site.X, site.Y), Text: site.Def.Id));
                break;
            case JobType.Clean when CanBeCleaned(state, c.Target):
                var wasReclaimed = state.Grid.Reclaimed[c.Target];
                Decontamination.Clean(state, c.Target, amount * state.Config.Balance.Colonists.CleanPerSecond, byColonist: true);
                if (state.Grid.Reclaimed[c.Target] && !wasReclaimed)
                    events.Add(new SimEvent(SimEventType.CellReclaimed, Cell: c.Target));
                if (Decontamination.IsDirty(state, c.Target)) break;
                state.Grid.Marked[c.Target] = false;
                Assign(state, c, JobType.None, -1);
                c.DecisionTimer = 0;
                break;
        }
    }
}
