using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Automation;

/// <summary>
/// Plays by itself following the objectives, like a tidy beginner. Used by the tests to check the pace
/// and by the development tools to prepare scenes. Call <see cref="Act"/> once per simulated second.
/// </summary>
public sealed class Autopilot(Simulation sim)
{
    private const int MaxRadius = 26;

    private readonly (string Id, int Count)[] _plan =
    [
        ("solar_panel", 1), ("well", 1), ("oxygen_pump", 1), ("greenhouse", 1), ("housing", 1), ("workshop", 1), ("solar_panel", 2), ("waste_store", 1), ("landing_pad", 1), ("water_tank", 1), ("energy_collector", 1),
        ("scrapyard", 1), ("wind_turbine", 1), ("workshop", 2), ("solar_panel", 3), ("infirmary", 1), ("laboratory", 1), ("greenhouse", 2),
        ("wind_turbine", 2), ("energy_collector", 2), ("compactor", 1), ("workshop", 3), ("depot", 1), ("factory", 1), ("well", 2), ("canteen", 1), ("housing", 2),
        ("security_center", 1), ("airlock", 1), ("solar_panel", 4), ("wind_turbine", 3), ("pine", 20), ("workshop", 4), ("waste_store", 2), ("energy_collector", 3),
        ("greenhouse", 3), ("scrapyard", 2), ("compactor", 2), ("housing", 3), ("pine", 40), ("security_center", 2), ("wind_turbine", 4),
        ("compactor", 3), ("canteen", 2), ("housing", 4), ("pine", 60), ("laboratory", 2), ("compactor", 4),
    ];

    /// <summary>Blueprints in the order in which it saves for them.</summary>
    private static readonly string[] Wishes =
        ["recycling_plant", "deep_well", "solar_field", "residence", "vertical_farm", "materials_complex", "home_tower", "solar_tower", "water_plant", "biosphere"];

    private GameState State => sim.State;

    /// <summary>Whether it keeps the points of the State for the blueprints. If not, it spends them on supplies as they come.</summary>
    public bool Patient { get; init; } = true;

    public void Act()
    {
        var (x, y) = (State.Sector.StartX, State.Sector.StartY);
        var minutes = State.Seconds / 60;
        var preparing = State.Tutorial && !State.CompletedObjectives.Contains("clean_site");
        if (preparing) PrepareSite();
        else if (State.Surveys.Count == 0)
        {
            // A bit further every time.
            for (var reach = 14; reach < 90 && reach < 38 + minutes; reach += 3)
                if (sim.OrderSurvey(x - reach, y - reach, x + reach, y + reach, true) > 0) break;
        }
        if (State.Seconds % 5 < 1 && !preparing)
        {
            var r = 12 + (int)(minutes * 1.2);
            sim.MarkForCleaning(x - r, y - r, x + r, y + r, true);
        }
        if (AlarmSystem.Suggested(State) is var alarm and not AlarmLevel.None) sim.SetAlarm(alarm);
        ChooseMachines();
        if (State.Seconds % 10 < 1)
        {
            AskForPeople();
            SpendPoints();
        }
        if (State.Buildings.Find(b => b.Def.Crate && !b.Opened) is { } crate) sim.OpenCrate(crate.Id);

        BuildMinerPost();
        if (State.Seconds % 10 < 1 && State.CountOf("landing_pad") > 0 && Reinforce()) return;
        var urgent = Needed();
        if (State.Seconds % 3 < 1 && (urgent is null || State.Economy.CanPay(sim.CostOf(State.Config.Building(urgent))))) Furnish();
        if (urgent is not null) TryBuild(Best(urgent));
        else if (!BuildAdvanced())
        {
            var reserved = new Dictionary<ResourceType, double>();
            foreach (var (id, count) in _plan)
            {
                if (State.CountOf(id) >= count) continue;
                var cost = sim.CostOf(State.Config.Building(id));
                if (cost.Any(c => State.Economy.Stock(c.Key) < c.Value + reserved.GetValueOrDefault(c.Key)) || TryBuild(State.Config.Building(id))) break;
                // There is no clean place for it yet: meanwhile the next one, without spending what this one costs.
                foreach (var (type, amount) in cost) reserved[type] = reserved.GetValueOrDefault(type) + amount;
            }
        }
    }

    /// <summary>One at the closest mountain once the base has its first rooms, and another one when the miners no longer fit.</summary>
    private void BuildMinerPost()
    {
        // At the start there is hardly anyone to clean the ground, and the base needs it more.
        if (State.Seconds % 5 >= 1 || State.CountOf("landing_pad") == 0 || State.CountOf("housing") == 0) return;
        // The ones that are of no use give back all they cost.
        foreach (var useless in State.Buildings.Where(b => MiningSystem.IsUseless(State, b)).ToList()) sim.Demolish(useless.Id);
        var posts = State.CountOf("miner_post");
        if (posts > 0 && (State.Colonists.Count(c => c.Role == Role.Miner) <= posts * State.Config.Mine.Workers || State.Buildings.Any(b => b.Def.MinerPost && MiningSystem.MineOf(State, b) is { Completed: false }))) return;
        var def = State.Config.Building("miner_post");
        if (!State.Economy.CanPay(sim.CostOf(def))) return;
        var grid = State.Grid;
        _feet ??= [.. FeetOfTheMountains()];
        // Where another mine took its ore from there is little left.
        var spent = State.Buildings.Where(MiningSystem.IsExhausted).Select(m => grid.Index((int)m.CenterX, (int)m.CenterY)).ToList();
        var known = _feet.Where(cell => grid.Measured[cell] && grid.Zone[cell] == State.HomeZone && spent.All(m => grid.Distance(m, cell) > State.Config.Balance.Mining.VeinRadius + 4)).Take(NearbyFeet).ToList();
        if (known.Any(cell => sim.Place(def, grid.X(cell), grid.Y(cell)).Ok) || known.Count == 0) return;
        var (x, y, reach) = (grid.X(known[0]), grid.Y(known[0]), (int)State.Config.Balance.Mining.PostReach);
        sim.MarkForCleaning(x - reach, y - reach, x + reach, y + reach, true);
    }

    /// <summary>Cells a couple of steps away from a mountain, the closest to the camp first.</summary>
    private IEnumerable<int> FeetOfTheMountains()
    {
        var grid = State.Grid;
        var start = grid.Index(State.Sector.StartX, State.Sector.StartY);
        return Enumerable.Range(0, grid.Count).Where(cell => grid.IsLand(cell) && grid.CellsWithin(cell, 3).Any(c => grid.Rock[c])).OrderBy(cell => grid.Distance(cell, start));
    }

    private List<int>? _feet;

    /// <summary>What the base needs as it spreads: distribution stations, bridges and, once it is large, water from the river. True if it has built something.</summary>
    private bool Reinforce()
    {
        var grid = State.Grid;
        if (State.Buildings.Any(b => !b.Completed && (b.Def.Distribution || b.Def.Bridge || b.Def.Riverside))) return false;
        if (State.Buildings.Where(b => DistributionSystem.IsWeak(State, b)).MinBy(b => b.Service) is { } weak
            && PlaceNear(State.Config.Building("distribution_station"), (int)weak.CenterX, (int)weak.CenterY, 9)) return true;
        if (State.Seconds / 60 < 30) return false;

        // Few people have enough with the wells.
        var large = State.Colonists.Count >= PeopleForTheRiver;
        if (large && State.CountOf("purifier") == 0 && State.CountOf("river_intake") == 0 || State.CountOf("river_intake") > 0 && Supply(ResourceType.RawWater) < Demand(ResourceType.RawWater))
        {
            var (start, intake) = (grid.Index(State.Sector.StartX, State.Sector.StartY), State.Config.Building("river_intake"));
            _bank ??= [.. Enumerable.Range(0, grid.Count).Where(c => grid.IsLand(c) && grid.CellsWithin(c, 4).Any(n => grid.Water[n] == WaterKind.River)).OrderBy(c => grid.Distance(c, start))];
            var known = _bank.Where(c => grid.Measured[c] && grid.Zone[c] == State.HomeZone).Take(NearbyFeet).ToList();
            if (State.Economy.CanPay(sim.CostOf(intake)) && known.Any(c => CableSystem.Closest(State, grid.X(c), grid.Y(c), 3, 3) is not null && sim.Place(intake, grid.X(c), grid.Y(c)).Ok)) return true;
            if (known.Count > 0) sim.MarkForCleaning(grid.X(known[0]) - 4, grid.Y(known[0]) - 4, grid.X(known[0]) + 4, grid.Y(known[0]) + 4, true);
        }
        if (State.CountOf("river_intake") > 0 && State.CountOf("purifier") == 0) return TryBuild(State.Config.Building("purifier"));

        // To the other side of the water, when there is little left to do on this one.
        var bridge = State.Config.Building("bridge");
        if (State.Economy.Stock(ResourceType.Scrap) < 90) return false;
        for (var cell = 0; cell < grid.Count; cell++)
            for (var turn = 0; turn < 2; turn++)
                if (grid.Water[cell] != WaterKind.None && BridgeSystem.Find(State, grid.X(cell), grid.Y(cell), turn, out var span) == Refusal.None && LeadsSomewhere(span)
                    && sim.Place(bridge, grid.X(cell), grid.Y(cell), turn: turn).Ok) return true;
        return false;

        bool LeadsSomewhere(BridgeSystem.Span span)
        {
            var (x, y) = (span.X + span.Width / 2, span.Y + span.Height / 2);
            var (dx, dy) = span.AlongX ? (span.Width / 2 + 1, 0) : (0, span.Height / 2 + 1);
            return Leads(x + dx, y + dy) || Leads(x - dx - 1 + (span.AlongX ? 0 : 1), y - dy - (span.AlongX ? 0 : 1));
        }

        bool Leads(int x, int y) => grid.Contains(x, y) && grid.Zone[grid.Index(x, y)] is var zone and >= 0 && zone != State.HomeZone;
    }

    private List<int>? _bank;

    private bool PlaceNear(BuildingDef def, int x, int y, int reach)
    {
        for (var radius = 1; radius <= reach; radius++)
            for (var dy = -radius; dy <= radius; dy++)
                for (var dx = -radius; dx <= radius; dx++)
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) == radius && CableSystem.Closest(State, x + dx, y + dy, def.Width, def.Height) is not null && sim.Place(def, x + dx, y + dy).Ok) return true;
        return false;
    }

    private const int NearbyFeet = 250, PeopleForTheRiver = 50;

    /// <summary>The largest version of a building that it knows and can pay.</summary>
    private BuildingDef Best(string id)
    {
        var best = State.Config.Building(id);
        while (State.Config.Buildings.FirstOrDefault(b => b.Improves == best.Id) is { } next && MilestoneSystem.Knows(State, next) && State.Economy.CanPay(sim.CostOf(next))) best = next;
        return best;
    }

    /// <summary>One of each, once the rest of the base stands. True while it is saving for the next one.</summary>
    private bool BuildAdvanced()
    {
        if (Wishes.Select(State.Config.Building).FirstOrDefault(b => State.Blueprints.Contains(b.Id) && State.CountOf(b.Id) == 0) is not { } def) return false;
        var cost = sim.CostOf(def);
        // It does not fit in the stores: another one.
        if (cost.Any(c => State.Economy.Capacity(c.Key) < c.Value))
        {
            if (State.Buildings.All(b => b.Def.Id != "depot" || b.Completed)) TryBuild(State.Config.Building("depot"));
            return true;
        }
        return !State.Economy.CanPay(cost) || TryBuild(def);
    }

    private void SpendPoints()
    {
        if (Patient)
        {
            if (Wishes.Select(State.Config.Building).FirstOrDefault(b => !State.Blueprints.Contains(b.Id)) is { } wish) sim.BuyBlueprint(wish);
            return;
        }
        sim.SetOrderSize(State.StatePoints >= 40 ? 2 : State.StatePoints >= 15 ? 1 : 0);
        foreach (var crate in new[] { "materials", "spares", "food" }) sim.SetOrder(crate, 1);
        sim.RequestSupplies();
    }

    /// <summary>What the tutorial asks for: measuring and cleaning the place of the first buildings.</summary>
    private void PrepareSite()
    {
        var site = State.Sector.Site;
        var (x, y) = (State.Sector.StartX + site.Dx, State.Sector.StartY + site.Dy);
        sim.OrderSurvey(x, y, x + site.Width - 1, y + site.Height - 1, true);
        if (State.Seconds % 5 < 1) sim.MarkForCleaning(x, y, x + site.Width - 1, y + site.Height - 1, true);
    }

    /// <summary>What is running out and has no building on the way.</summary>
    private string? Needed()
    {
        // Nobody cleans when there is nowhere to put the waste.
        if (State.CountOf("waste_store") == 0 && State.Economy.Fill(ResourceType.Waste) > 0.7 && State.CountOf("well") > 0) return "waste_store";
        if (State.CountOf("landing_pad") >= 1 && State.Economy.Fill(ResourceType.Waste) > 0.8 && State.CountOf("compactor") < 1 + State.Colonists.Count / 20
            && State.Buildings.All(b => b.Def.Id != "compactor" || b.Completed)) return "compactor";
        if (State.CountOf("housing") > 0)
        {
            // What everything built and inhabited asks for, with a bit to spare once there are more people.
            var margin = State.Stats.Arrivals == 0 ? 0.75 : 1.1;
            if (Supply(ResourceType.Water) < Demand(ResourceType.Water) * margin) return "well";
            if (Supply(ResourceType.Food) < Demand(ResourceType.Food) * margin && !HasRoomFor("potato")) return "greenhouse";
            if (Supply(ResourceType.Energy) < Demand(ResourceType.Energy) * (margin - 0.1)) return State.CountOf("solar_panel") <= State.CountOf("wind_turbine") * 1.5 ? "solar_panel" : "wind_turbine";
            if (State.Stats.Arrivals > 0 && State.Economy.Capacity(ResourceType.Energy) < Demand(ResourceType.Energy) * 6) return "energy_collector";
        }
        if (State.Colonists.Count + 2 > State.Buildings.Sum(b => b.Def.OxygenFor) && State.CountOf("landing_pad") > 0) return "oxygen_pump";
        // Without spare parts everything ends up stopping.
        if (State.Colonists.Count >= 18 && State.CountOf("factory") == 0 && State.Economy.Stock(ResourceType.Spares) < 1) return "factory";
        if (State.Colonists.Count >= 24 && State.CountOf("security_center") == 0 && State.CountOf("factory") > 0) return "security_center";
        return null;
    }

    /// <summary>What is made on average, day and night, by everything built or being built.</summary>
    private double Supply(ResourceType type) => State.Buildings.Sum(b => b.Stations.Sum(s => s.Produces.GetValueOrDefault(type))
        * (b.Def.PowerSource switch { PowerSource.Sun => 0.42, PowerSource.Wind => 0.48, _ => 1 }));

    private double Demand(ResourceType type) => State.Colonists.Count * type switch
        {
            ResourceType.Water => State.Config.Balance.Colonists.WaterPerMinute,
            ResourceType.Food => State.Config.Balance.Colonists.FoodPerMinute,
            _ => 0,
        } + State.Buildings.Sum(b => b.Stations.Where(s => s.Enabled).Sum(s => s.Consumes.GetValueOrDefault(type)));

    private bool HasRoomFor(string piece) =>
        State.Config.FurnitureOf(piece) is var def && State.Buildings.Any(b => def.Rooms.Contains(b.Def.Id) && Interior.FindSpot(b, def) is not null);

    /// <summary>Asks for whoever is missing: first one per building that has no specialist, then the usual proportions.</summary>
    private void AskForPeople()
    {
        if (State.ArrivalIn >= 0 || State.ArrivalCooldown > 0 || ArrivalSystem.Pad(State) is null) return;
        int Built(string id) => State.Buildings.Count(b => b.Def.Id == id && b.Completed);
        var people = State.Colonists.Count;
        var wanted = new (Role Role, double Share)[]
        {
            (Role.Botanist, Math.Max(people / 8.0, State.Buildings.Sum(b => b.PostsFor(Role.Botanist)))),
            (Role.Guard, Built("security_center") * 2),
            (Role.Medic, 1 + people / 12.0),
            (Role.Miner, State.MinesOpened > 0 ? 1 + people / 8.0 : 1),
            (Role.Technician, people / 3.5),
            (Role.Dosimetrist, 2 + people / 30.0),
            (Role.Decontaminator, people / 4.0),
        };
        foreach (var role in Enum.GetValues<Role>()) sim.SetRequest(role, 0);
        var seats = Math.Min(ArrivalSystem.Seats(State), State.Beds - people);
        // Short of food: nobody else until there is, except whoever grows it.
        if ((State.Economy.Fill(ResourceType.Water) < 0.6 || Daylight.IsDay(State) is false) && State.Economy.Flows.PerMinute(ResourceType.Water) < 1) return;
        var hungry = State.Economy.Fill(ResourceType.Food) < 0.35 && State.Economy.Flows.PerMinute(ResourceType.Food) < 1;
        if (hungry) seats = Math.Min(seats, (int)Math.Ceiling(wanted[0].Share) - State.Colonists.Count(c => c.Role == Role.Botanist));
        for (var i = 0; i < seats; i++)
        {
            var next = hungry ? wanted[0] : wanted.MaxBy(w => (w.Share - State.Colonists.Count(c => c.Role == w.Role) - State.Request.GetValueOrDefault(w.Role)) / Math.Max(1, w.Share));
            sim.SetRequest(next.Role, State.Request.GetValueOrDefault(next.Role) + 1);
        }
        sim.RequestReinforcements();
    }

    /// <summary>The machines share out the people by themselves; this only stops what would waste something scarcer.</summary>
    private void ChooseMachines()
    {
        double Stock(ResourceType type) => State.Economy.Stock(type);
        foreach (var b in State.Buildings)
            foreach (var f in b.Furniture)
                f.Enabled = f.Def.Id switch
                {
                    // The botanists go to the greenhouses first.
                    "meat_vat" => Stock(ResourceType.Food) > 20,
                    // Enough weapons for the guards, and the rest of the time spare parts.
                    "weapons_machine" => Stock(ResourceType.Weapons) < State.CountOf("security_center") * 3 && Stock(ResourceType.Spares) >= 1,
                    // For the drums that wait to be dug up.
                    "container_press" => Stock(ResourceType.Container) < 4 && Stock(ResourceType.Zirconium) > 30 && State.Grid.Drums.Any(d => State.Grid.Marked[d.Cell]),
                    _ => true,
                };
    }

    /// <summary>Beds, crops and machines for the people there are.</summary>
    private void Furnish()
    {
        var people = State.Colonists.Count;
        int Have(string id) => State.Buildings.Sum(b => b.Furniture.Count(f => f.Def.Id == id));
        bool Exists(string id) => State.Buildings.Any(b => b.Def.Id == id && b.Completed);
        if (Exists("security_center") && Exists("factory") && Have("weapons_machine") < 1) Add("weapons_machine");
        else if (Exists("factory") && State.Economy.Stock(ResourceType.Spares) < 3 && Have("spares_machine") < 1 + people / 20) Add("spares_machine");
        else if (Exists("purifier") && Supply(ResourceType.RawWater) >= (Have("distiller") + 1) * State.Config.FurnitureOf("distiller").Consumes[ResourceType.RawWater]) Add("distiller");
        else if (Exists("factory") && Have("container_press") < 1 && State.Grid.Drums.Any(d => State.Grid.Marked[d.Cell]) && State.Economy.Stock(ResourceType.Spares) >= 2) Add("container_press");
        else if (Exists("landing_pad") && State.Beds < people + 4) Add("bunk");
        else if (Supply(ResourceType.Food) < Demand(ResourceType.Food) * (State.Stats.Arrivals == 0 ? 0.9 : 1.2)) Add(Have("radish") <= Have("potato") ? "radish" : "potato");
        else if (State.Economy.Stock(ResourceType.Zirconium) < 25 && State.Economy.Stock(ResourceType.Ore) > 40 && Have("smelter") < State.Colonists.Count(c => c.Role == Role.Technician) / 2) Add("smelter");
        else if (Exists("laboratory") && Have("medicinal_herbs") < 1 + people / 20) Add("medicinal_herbs");
        else if (Exists("laboratory") && Have("medicine_bench") < 1) Add("medicine_bench");
        else if (Have("television") * 12 + Have("water_fountain") * 6 < people) Add(Have("television") <= Have("water_fountain") ? "television" : "water_fountain");
        else if (Exists("security_center") && Have("radio_terminal") < 1) Add("radio_terminal");
        else if (people > 25 && Have("ration_maker") < 1) Add("ration_maker");
    }

    private void Add(string id)
    {
        var def = State.Config.FurnitureOf(id);
        if (!State.Economy.CanPay(def.Cost)) return;
        foreach (var b in State.Buildings)
            if (b.Completed && def.Rooms.Contains(b.Def.Id) && Interior.FindSpot(b, def) is { } spot)
            {
                sim.Furnish(b.Id, def, spot.X, spot.Y, spot.Turn);
                return;
            }
    }

    private bool TryBuild(BuildingDef def)
    {
        if (!State.Economy.CanPay(sim.CostOf(def))) return false;
        // Waste as far away as possible; everything else as close as possible.
        var radii = Enumerable.Range(0, MaxRadius);
        if (def.WasteEmission > 0) radii = radii.Reverse();
        // The first one goes anywhere; the rest, next to it.
        var isFirst = !State.Buildings.Any(b => b.Def.NeedsConnection);
        foreach (var radius in radii)
            for (var dy = -radius; dy <= radius; dy++)
                for (var dx = -radius; dx <= radius; dx++)
                {
                    if (Math.Max(Math.Abs(dx), Math.Abs(dy)) != radius) continue;
                    int x = State.Sector.StartX + dx, y = State.Sector.StartY + dy;
                    if (def.NeedsConnection && !isFirst && !Touches(def, x, y)) continue;
                    if (sim.Place(def, x, y).Ok) return true;
                }
        return false;
    }

    private bool Touches(BuildingDef def, int x, int y)
    {
        for (var cy = y - 1; cy <= y + def.Height; cy++)
            for (var cx = x - 1; cx <= x + def.Width; cx++)
            {
                var corner = (cx < x || cx >= x + def.Width) && (cy < y || cy >= y + def.Height);
                if (!corner && State.Grid.Contains(cx, cy) && State.BuildingAt(State.Grid.Index(cx, cy)) is { Def.NeedsConnection: true, Def.WasteEmission: 0 }) return true;
            }
        return false;
    }
}
