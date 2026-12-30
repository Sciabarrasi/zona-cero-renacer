using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>Decisions and work of the colonists. What happens inside their bodies is in <see cref="HealthSystem"/>.</summary>
public sealed class ColonistSystem
{
    /// <summary>Target of whoever eats or sleeps in the open, for lack of a building for it.</summary>
    private const int Camp = -1;
    private const int WanderRadius = 7;
    private const double WanderPauseSeconds = 4;
    /// <summary>How many cells of distance an empty store is worth when choosing where to work.</summary>
    private const double UrgencyWeight = 25;

    /// <summary>Distance that a team mate already at work is worth: dosimetrists prefer to go together.</summary>
    private const double CompanyWeight = 10;
    private const double CrowdPenalty = 6;
    /// <summary>Hungry enough to leave the shelter for a meal.</summary>
    private const double StarvingBelow = 0.15;

    /// <summary>What each speciality does, the most important first. Technicians follow the priorities of the player.</summary>
    private static readonly Dictionary<Role, JobType[]> Jobs = new()
    {
        // The last two, only when nobody else in the colony knows how to do them.
        [Role.Technician] = [JobType.Repair, JobType.Build, JobType.Operate, JobType.Treat, JobType.Mine],
        [Role.Dosimetrist] = [JobType.Measure, JobType.Build],
        [Role.Decontaminator] = [JobType.Clean, JobType.Build],
        [Role.Botanist] = [JobType.Operate, JobType.Build],
        [Role.Miner] = [JobType.Mine, JobType.Build],
        [Role.Medic] = [JobType.Treat, JobType.Operate, JobType.Build],
        [Role.Guard] = [JobType.Operate, JobType.Build],
    };

    private readonly Pathfinder _pathfinder = new();

    public void Step(GameState state, double dt, List<SimEvent> events)
    {
        var config = state.Config.Balance.Colonists;
        for (var i = state.Colonists.Count - 1; i >= 0; i--)
        {
            var c = state.Colonists[i];
            var cause = HealthSystem.Step(state, c, dt, events);
            if (cause is null) continue;
            state.Colonists.RemoveAt(i);
            state.Stats.Deaths++;
            state.Shock += state.Config.Balance.Stability.ShockPerDeath;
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

    /// <summary>Resting on the ground of the camp.</summary>
    public static bool IsCamping(Colonist c) => c is { Job: JobType.Rest, Target: Camp, Arrived: true };

    public static int CellOf(GameState state, Colonist c) =>
        state.Grid.Index((int)Math.Round(c.X), (int)Math.Round(c.Y));

    /// <summary>Work speed: from 1 (in good shape) down to a minimum when irradiated, ill, thirsty or hungry.</summary>
    public static double Efficiency(GameState state, Colonist c)
    {
        var config = state.Config.Balance.Colonists;
        var weakFrom = state.Config.Balance.Health.WeakFrom;
        var radiation = 1 - Math.Clamp((c.Radiation - weakFrom) / (1 - weakFrom), 0, 1);
        var illness = HealthSystem.DefOf(state, c)?.WorkFactor ?? 1;
        var supplies = 0.5 + 0.5 * Math.Min(1, 2 * Math.Min(c.Hydration, c.Nutrition));
        return Math.Max(config.MinEfficiency, radiation * illness * supplies * (0.5 + c.Health / 200));
    }

    /// <summary>Technicians step in, slowly, for a trade that nobody in the colony has. Without this, losing the only botanist would end the game.</summary>
    public static bool CanDo(GameState state, Colonist c, Role role) =>
        c.Role == role || c.Role == Role.Technician && !state.Colonists.Any(o => o.Role == role);

    /// <summary>Speed at a trade, which may not be theirs.</summary>
    public static double EfficiencyAs(GameState state, Colonist c, Role role) =>
        Efficiency(state, c) * (c.Role == role ? 1 : state.Config.Balance.Colonists.HelperEfficiency);

    private void Decide(GameState state, Colonist c)
    {
        var config = state.Config.Balance.Colonists;

        if (HealthSystem.MustRest(state, c))
        {
            if (c.Job != JobType.Rest || ShouldMoveToBed(state, c) || ShouldMoveToInfirmary(state, c)) GoToRest(state, c);
            return;
        }
        if (c.Job == JobType.Rest) c.Job = JobType.None;
        if (state.Alarm != AlarmLevel.None)
        {
            ObeyAlarm(state, c);
            return;
        }
        if (c.Job == JobType.Shelter) c.Job = JobType.None;
        if (!IsJobStillValid(state, c)) Assign(state, c, JobType.None, -1);

        // Whoever is carrying something or attending someone finishes first.
        if (c.Job is JobType.Haul or JobType.Treat or JobType.Eat) return;
        if (c.Hungry && state.Economy.Stock(ResourceType.Food) >= 1 && FindSeat(state, c) is { } seat)
        {
            Assign(state, c, JobType.Eat, seat);
            return;
        }
        if (c.Load > 0 && c.Job != JobType.Mine && FindStore(state, c) is var store and >= 0)
        {
            Assign(state, c, JobType.Haul, store);
            return;
        }

        var hasWork = c.Job is not (JobType.None or JobType.Wander);
        if (hasWork && c.ReviewTimer > 0) return;
        c.ReviewTimer = config.ReviewSeconds;

        // Only something of a strictly higher priority is worth dropping the current task for.
        var minimum = hasWork ? PriorityOf(state, c, c.Job) + 1 : 1;
        for (var priority = 3; priority >= minimum; priority--)
            foreach (var job in Jobs[c.Role])
                if (PriorityOf(state, c, job) == priority && FindTarget(state, c, job) is var target and >= 0)
                {
                    Assign(state, c, job, target);
                    return;
                }

        if (!hasWork && c.Arrived) Wander(state, c);
    }

    /// <summary>Everybody to a roof, except whoever is useful under one. What they had in hand waits.</summary>
    private void ObeyAlarm(GameState state, Colonist c)
    {
        var working = IsJobStillValid(state, c);
        if (c.Job == JobType.Eat && working) return;
        // An alarm can be long: nobody starves because of it.
        if (c.Nutrition < StarvingBelow && state.Economy.Stock(ResourceType.Food) >= 1 && FindSeat(state, c) is { } seat)
        {
            Assign(state, c, JobType.Eat, seat);
            return;
        }
        if (c.Role == Role.Guard && state.Alarm == AlarmLevel.Orange)
        {
            if (c.Job == JobType.Operate && working) return;
            if (FindTarget(state, c, JobType.Operate) is var post and >= 0)
            {
                Assign(state, c, JobType.Operate, post);
                return;
            }
        }
        if (state.Alarm != AlarmLevel.Red && working && c is { Arrived: true, Job: JobType.Operate or JobType.Treat } && HealthSystem.IsIndoors(state, CellOf(state, c))) return;
        if (c.Job == JobType.Shelter && (c.Target == Camp || state.BuildingById(c.Target) is { } b && IsRoom(b))) return;
        var here = state.BuildingAt(CellOf(state, c));
        // Where they already are or the closest one, without all of them crowding into the same airlock.
        var place = Closest(state, c, IsRoom, r => r == here ? -100 : 4 * Math.Max(0, Assigned(state, c, JobType.Shelter, r.Id) - r.Width * r.Height / 3));
        Assign(state, c, JobType.Shelter, place >= 0 ? place : Camp);
    }

    private static int PriorityOf(GameState state, Colonist c, JobType job) => c.Role != Role.Technician
        ? 3 - Array.IndexOf(Jobs[c.Role], job)
        : job switch
        {
            JobType.Treat => CanDo(state, c, Role.Medic) ? 3 : 0,
            JobType.Mine => CanDo(state, c, Role.Miner) ? 1 : 0,
            _ => state.Priorities.GetValueOrDefault(job),
        };

    private static bool IsJobStillValid(GameState state, Colonist c)
    {
        if (c.Job is JobType.Build or JobType.Operate or JobType.Repair or JobType.Mine && PriorityOf(state, c, c.Job) == 0) return false;
        return c.Job switch
        {
            JobType.Build => state.BuildingById(c.Target) is { Completed: false },
            JobType.Operate => state.BuildingById(c.Target) is { } b && WorkFor(state, c, b, c.Id) < double.MaxValue,
            JobType.Repair => state.BuildingById(c.Target) is { } b && CanBeRepaired(state, b),
            JobType.Clean => CanBeCleaned(state, c.Target),
            JobType.Measure => state.SurveyById(c.Target) is not null,
            JobType.Mine => state.BuildingById(c.Target) is { } b && CanBeMined(state, b),
            JobType.Haul => c.Load > 0 && state.BuildingById(c.Target) is { Completed: true },
            JobType.Treat => state.ColonistById(c.Target) is { } patient && CanBeTreated(state, patient),
            JobType.Eat => c.Hungry && state.Economy.Stock(ResourceType.Food) > 0 && (c.Target == Camp || state.BuildingById(c.Target) is not null),
            _ => true,
        };
    }

    private static bool CanBeCleaned(GameState state, int cell) =>
        state.Grid.Marked[cell]
        && state.Economy.Fill(ResourceType.Waste) < state.Config.Balance.Waste.ColonistsStopAtFill
        && state.Config.Balance.Radiation.LevelOf(RadiationSystem.DoseInside(state, cell)) < RadiationLevel.Lethal;

    private static bool CanBeRepaired(GameState state, Building b) =>
        b.Def.Electrical && b.Completed && state.Economy.Stock(ResourceType.Spares) >= 1
        && (b.Condition < state.Config.Balance.Wear.RepairBelow || b.RepairProgress > 0);

    private static bool CanBeMined(GameState state, Building b) =>
        b.Def.Mine && b.Enabled && state.IsExplored(b) && state.Economy.Capacity(ResourceType.Ore) > 0 && state.Economy.Fill(ResourceType.Ore) < 0.98;

    private static bool CanBeTreated(GameState state, Colonist patient) =>
        patient is { Job: JobType.Rest, Arrived: true } && HealthSystem.DefOf(state, patient) is { Medicine: > 0 } illness
        && state.Economy.Stock(ResourceType.Medicine) >= illness.Medicine;

    private static int FindTarget(GameState state, Colonist c, JobType job)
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
                    if (WorkFor(state, c, b, int.MaxValue) is var abundance and < double.MaxValue)
                        Consider(b.Id, b.CenterX, b.CenterY, abundance * UrgencyWeight);
                break;
            case JobType.Repair:
                foreach (var b in state.Buildings)
                    if (CanBeRepaired(state, b) && Assigned(state, c, job, b.Id) == 0)
                        Consider(b.Id, b.CenterX, b.CenterY, b.Condition * UrgencyWeight);
                break;
            case JobType.Mine:
                foreach (var b in state.Buildings)
                    if (CanBeMined(state, b) && Assigned(state, c, job, b.Id) < b.Def.Workers)
                        Consider(b.Id, b.CenterX, b.CenterY, 0);
                break;
            case JobType.Treat:
                foreach (var patient in state.Colonists)
                    if (patient != c && CanBeTreated(state, patient) && Assigned(state, c, job, patient.Id) == 0)
                        Consider(patient.Id, patient.X, patient.Y, patient.Health / 10);
                break;
            case JobType.Measure:
                foreach (var survey in state.Surveys)
                    if (Assigned(state, c, job, survey.Id) is var team && team < state.Config.Balance.Survey.MaxTeam)
                        Consider(survey.Id, survey.CenterX, survey.CenterY, -CompanyWeight * team);
                break;
            case JobType.Clean:
                var others = state.Colonists.Where(o => o != c && o.Job == JobType.Clean).Select(o => (X: state.Grid.X(o.Target), Y: state.Grid.Y(o.Target))).ToList();
                for (var cell = 0; cell < state.Grid.Count; cell++)
                {
                    if (!state.Grid.Marked[cell]) continue;
                    int x = state.Grid.X(cell), y = state.Grid.Y(cell);
                    if (Math.Max(Math.Abs(x - c.X), Math.Abs(y - c.Y)) >= bestScore || !CanBeCleaned(state, cell)) continue;
                    // Everyone cleans around them, so it is better to keep some distance.
                    Consider(cell, x, y, others.Any(o => Math.Max(Math.Abs(o.X - x), Math.Abs(o.Y - y)) <= 2) ? CrowdPenalty : 0);
                }
                break;
        }
        return best;
    }

    /// <summary>Closest dining room with a free seat; a proper canteen is worth a walk. With no dining room, the camp. Null = wait.</summary>
    private static int? FindSeat(GameState state, Colonist c)
    {
        if (!state.Buildings.Any(b => b.Seats > 0 && b.Connected && b.Completed)) return Camp;
        var seat = Closest(state, c, b => b.Seats > 0 && b.Connected && Assigned(state, c, JobType.Eat, b.Id) < b.Seats, b => b.Def.MealFactor * 20);
        return seat >= 0 ? seat : null;
    }

    private static int FindStore(GameState state, Colonist c) =>
        // The workshop first: it is where the ore is used.
        Closest(state, c, b => b.StorageOf(ResourceType.Ore) > 0, b => b.Stations.Any(s => s.Consumes.ContainsKey(ResourceType.Ore)) ? 0 : 15);

    private static int Closest(GameState state, Colonist c, Func<Building, bool> suits, Func<Building, double> extra)
    {
        int best = -1;
        var bestDistance = double.MaxValue;
        foreach (var b in state.Buildings)
        {
            if (!b.Completed || !suits(b)) continue;
            var distance = Math.Max(Math.Abs(b.CenterX - c.X), Math.Abs(b.CenterY - c.Y)) + extra(b);
            if (distance >= bestDistance) continue;
            best = b.Id;
            bestDistance = distance;
        }
        return best;
    }

    /// <summary>
    /// How badly a building needs this person: 0 = what they would make there is urgent, 1 = there is plenty, and the
    /// maximum value when there is no free post for them.
    /// </summary>
    /// <param name="before">Only colleagues with a lower id than this one take posts away.</param>
    private static double WorkFor(GameState state, Colonist c, Building b, int before)
    {
        var best = double.MaxValue;
        foreach (var role in Trades)
        {
            if (!CanDo(state, c, role) || b.PostsFor(role) is var posts && posts == 0) continue;
            var taken = state.Colonists.Count(o => o != c && o.Id < before && o.Job == JobType.Operate && o.Target == b.Id && CanDo(state, o, role));
            if (taken >= posts) continue;
            foreach (var s in b.Stations)
                if (s.Role == role && s.IsOpen && s.NeedsPeople)
                    best = Math.Min(best, ProductionSystem.LacksInput(state, s) ? 1.5 : s.Produces.Keys.Select(state.Economy.Fill).Append(1).Min());
        }
        return best;
    }

    private static readonly Role[] Trades = Enum.GetValues<Role>();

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
            JobType.Clean or JobType.Wander => target,
            JobType.Rest or JobType.Eat or JobType.Shelter when target == Camp => CampSpot(state, c),
            JobType.Measure when state.SurveyById(target) is { } survey => SurveySystem.StandingCell(state, survey, Assigned(state, c, job, target)),
            JobType.Treat when state.ColonistById(target) is { } patient => CellOf(state, patient),
            // Spread over the floor.
            JobType.Shelter when state.BuildingById(target) is { } room => state.Grid.Index(room.X + c.Id % room.Width, room.Y + c.Id / room.Width % room.Height),
            _ when job != JobType.None && state.BuildingById(target) is { } b => state.Grid.Index((int)b.CenterX, (int)b.CenterY),
            _ => -1,
        };
        if (destination >= 0) c.Path = _pathfinder.Find(state, CellOf(state, c), destination);
    }

    private void GoToRest(GameState state, Colonist c)
    {
        var place = -1;
        if (HealthSystem.Bedridden(state, c))
            // The infirmary first, wherever it is.
            place = Closest(state, c, b => b.Patients > 0 && PatientsIn(state, c, b.Id) < b.Patients, b => -1000 * b.Def.TreatmentSpeed);
        else if (OnlyNeedsOxygen(c))
            // An airlock on the way fills the tank much sooner than any other place.
            place = Closest(state, c, b => b.Connected && (b.Beds > 0 || b.Def.RefillSpeed > 1), _ => 0);
        if (place < 0) place = Closest(state, c, b => HasFreeBed(state, c, b), _ => 0);
        // Better the floor of any room than the open air.
        if (place < 0) place = Closest(state, c, IsRoom, _ => 0);
        Assign(state, c, JobType.Rest, place >= 0 ? place : Camp);
    }

    private static bool HasFreeBed(GameState state, Colonist c, Building b) =>
        b.Beds > 0 && Assigned(state, c, JobType.Rest, b.Id) < b.Beds + b.Patients;

    /// <summary>Somewhere sealed with room to lie down.</summary>
    private static bool IsRoom(Building b) =>
        b is { Connected: true, Def: { NeedsConnection: true, InteriorShielding: > 0, Corridor: false, Electrical: false, WasteEmission: 0 } };

    /// <summary>A free cell around the camp, a different one for each person when possible.</summary>
    private static int CampSpot(GameState state, Colonist c)
    {
        var free = state.Grid.CellsWithin(state.CampCell, 4)
            .Where(cell => state.Grid.BuildingAt[cell] < 0 && !state.Grid.Rock[cell] && state.Grid.Distance(cell, state.CampCell) >= 2).ToList();
        return free.Count == 0 ? state.CampCell : free[c.Id * 7 % free.Count];
    }

    private static bool OnlyNeedsOxygen(Colonist c) => c.OutOfOxygen && !c.Tired && !c.Withdrawn;

    /// <summary>They are on the floor and a bed became free, or at least a roof.</summary>
    private static bool ShouldMoveToBed(GameState state, Colonist c)
    {
        if (!c.Arrived || state.BuildingById(c.Target) is { Beds: > 0 } or { Patients: > 0 }) return false;
        // An airlock is not a place to sleep.
        if (!OnlyNeedsOxygen(c) && state.Buildings.Any(b => b.Completed && HasFreeBed(state, c, b))) return true;
        return c.Target == Camp && state.Buildings.Any(b => b.Completed && IsRoom(b));
    }

    /// <summary>A bed in the infirmary became free, or whoever was only resting fell ill.</summary>
    private static bool ShouldMoveToInfirmary(GameState state, Colonist c) =>
        HealthSystem.Bedridden(state, c) && c.Arrived && c.TreatmentProgress <= 0 && state.BuildingById(c.Target) is not { Def.TreatmentSpeed: > 1 }
        && state.Buildings.Any(b => b.Completed && b is { Patients: > 0, Def.TreatmentSpeed: > 1 } && PatientsIn(state, c, b.Id) < b.Patients);

    private static int PatientsIn(GameState state, Colonist except, int building) =>
        state.Colonists.Count(o => o != except && o.Job == JobType.Rest && o.Target == building && HealthSystem.Bedridden(state, o));

    /// <summary>With nothing to do they stroll near home, only where it is safe and with plenty of oxygen.</summary>
    private void Wander(GameState state, Colonist c)
    {
        c.ReviewTimer = 0;
        c.DecisionTimer = WanderPauseSeconds * (0.5 + state.Rng.NextDouble());
        var home = Closest(state, c, b => b.Beds > 0 && b.Connected, _ => 0);
        if (home < 0) home = Closest(state, c, IsRoom, _ => 0);
        var center = state.BuildingById(home) is { } house ? state.Grid.Index((int)house.CenterX, (int)house.CenterY) : state.CampCell;
        for (var attempt = 0; attempt < 8 && c.Oxygen > 0.6 && c.Radiation < 0.2 && !state.Rain.Active; attempt++)
        {
            var x = state.Grid.X(center) + state.Rng.Range(-WanderRadius, WanderRadius + 1);
            var y = state.Grid.Y(center) + state.Rng.Range(-WanderRadius, WanderRadius + 1);
            if (!state.Grid.Contains(x, y)) continue;
            var cell = state.Grid.Index(x, y);
            if (state.Grid.BuildingAt[cell] >= 0 || state.Grid.Rock[cell]) continue;
            if (state.Config.Balance.Radiation.LevelOf(state.Grid.Dose[cell]) != RadiationLevel.Safe) continue;
            Assign(state, c, JobType.Wander, cell);
            return;
        }
        // Nowhere safe outside: better indoors, or all together at the camp.
        if (home < 0) center = CampSpot(state, c);
        if (home < 0 ? CellOf(state, c) != center : !HealthSystem.IsIndoors(state, CellOf(state, c))) Assign(state, c, JobType.Wander, center);
    }

    private static void Walk(GameState state, Colonist c, double dt)
    {
        var config = state.Config.Balance.Colonists;
        var onCorridor = state.BuildingAt(CellOf(state, c)) is { Def.Corridor: true };
        var running = state.Alarm != AlarmLevel.None && !HealthSystem.IsIndoors(state, CellOf(state, c));
        var left = config.SpeedCellsPerSecond * (onCorridor ? config.CorridorSpeedFactor : 1) * (running ? state.Config.Balance.Alarm.RunFactor : 1) * dt;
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
        var balance = state.Config.Balance;
        var amount = Efficiency(state, c) * dt;
        switch (c.Job)
        {
            case JobType.Build when state.BuildingById(c.Target) is { Completed: false } site:
                site.BuiltSeconds += amount * (c.Role == Role.Technician ? 1 : balance.Colonists.HelperEfficiency);
                if (!site.Completed) break;
                state.OnBuildingsChanged();
                events.Add(new SimEvent(SimEventType.BuildingCompleted, Cell: state.Grid.Index(site.X, site.Y), Text: site.Def.Id));
                if (site.Def.Alarm && !state.Buildings.Any(b => b != site && b is { Completed: true, Def.Alarm: true })) events.Add(new SimEvent(SimEventType.AlarmReady));
                break;
            case JobType.Repair when state.BuildingById(c.Target) is { } broken && CanBeRepaired(state, broken):
                broken.RepairProgress += amount / balance.Wear.RepairSeconds;
                if (broken.RepairProgress < 1) break;
                state.Economy.Take(ResourceType.Spares, 1, "repairs");
                broken.RepairProgress = 0;
                broken.Condition = 1;
                state.Stats.Repairs++;
                Finish(c);
                break;
            case JobType.Clean when CanBeCleaned(state, c.Target):
                CleanAround(state, c, amount * balance.Colonists.CleanPerSecond, events);
                if (!state.Grid.Marked[c.Target]) Finish(c);
                break;
            case JobType.Mine when state.BuildingById(c.Target) is { } mine && CanBeMined(state, mine):
                Dig(state, c, dt, amount, events);
                break;
            case JobType.Haul when c.Load > 0:
                state.Economy.AddUnlimited(ResourceType.Ore, c.Load, "mines");
                state.Stats.OreDelivered += c.Load;
                c.Load = 0;
                Finish(c);
                break;
            case JobType.Treat when state.ColonistById(c.Target) is { } patient && CanBeTreated(state, patient):
                Treat(state, c, patient, amount, events);
                break;
            case JobType.Eat:
                Eat(state, c, dt, state.BuildingById(c.Target)?.Def.MealFactor ?? 1);
                if (!c.Hungry) Finish(c);
                break;
            // Whoever cannot get up is served in bed.
            case JobType.Rest when c.Hungry && (HealthSystem.Bedridden(state, c) || c.Nutrition < 0.15 || c.EatingInBed):
                Eat(state, c, dt, 1);
                c.EatingInBed = c.Hungry;
                break;
        }
    }

    /// <summary>Done: the next decision is taken right away.</summary>
    private static void Finish(Colonist c)
    {
        (c.Job, c.Target, c.Path, c.PathStep) = (JobType.None, -1, [], 0);
        c.DecisionTimer = 0;
    }

    /// <summary>Every marked cell within reach is cleaned at the same time.</summary>
    private static void CleanAround(GameState state, Colonist c, double power, List<SimEvent> events)
    {
        foreach (var cell in state.Grid.CellsWithin(c.Target, state.Config.Balance.Colonists.CleanRadius))
        {
            if (!state.Grid.Marked[cell]) continue;
            var wasReclaimed = state.Grid.Reclaimed[cell];
            Decontamination.Clean(state, cell, power);
            if (state.Grid.Reclaimed[cell] && !wasReclaimed) events.Add(new SimEvent(SimEventType.CellReclaimed, Cell: cell));
            if (!Decontamination.IsDirty(state, cell)) state.Grid.Marked[cell] = false;
        }
    }

    private void Dig(GameState state, Colonist c, double dt, double amount, List<SimEvent> events)
    {
        var config = state.Config.Balance.Mining;
        c.Load = Math.Min(config.LoadSize, c.Load + config.LoadSize * amount / config.SecondsPerLoad);
        if (state.Rng.NextDouble() < config.AccidentPerMinute * dt / 60 && c.Illness == Illness.None)
        {
            state.Stats.Injuries++;
            HealthSystem.FallIll(state, c, Illness.Fracture, events);
        }
        else if (c.Load >= config.LoadSize && FindStore(state, c) is var store and >= 0) Assign(state, c, JobType.Haul, store);
    }

    private static void Treat(GameState state, Colonist medic, Colonist patient, double amount, List<SimEvent> events)
    {
        var speed = state.BuildingById(patient.Target)?.Def.TreatmentSpeed ?? 1;
        if (medic.Role != Role.Medic) speed *= state.Config.Balance.Colonists.HelperEfficiency;
        patient.TreatmentProgress += amount * speed / state.Config.Balance.Health.TreatmentSeconds;
        if (patient.TreatmentProgress < 1) return;
        state.Economy.Take(ResourceType.Medicine, HealthSystem.DefOf(state, patient)!.Medicine, "treatments");
        HealthSystem.Cure(state, patient);
        state.Stats.Treatments++;
        events.Add(new SimEvent(SimEventType.ColonistTreated, Cell: CellOf(state, patient), Text: patient.Name));
        Finish(medic);
    }

    private static void Eat(GameState state, Colonist c, double dt, double factor)
    {
        var config = state.Config.Balance.Colonists;
        var share = dt / config.MealSeconds;
        var health = state.Config.Balance.Health;
        // Meat, when there is any, takes the place of part of the ration.
        var meat = state.Economy.Take(ResourceType.Meat, health.MeatPerMeal * share, "colonists");
        c.Protein = Math.Min(1, c.Protein + meat / health.MeatPerMeal * health.ProteinPerMeal);
        var wanted = config.MealFood * factor * share;
        var eaten = meat + state.Economy.TakeQuietly(ResourceType.Food, wanted - meat);
        c.Nutrition = Math.Min(1, c.Nutrition + (1 - config.HungryBelow) * share * (eaten / wanted));
        if (c.Nutrition >= 1) c.Hungry = false;
    }
}
