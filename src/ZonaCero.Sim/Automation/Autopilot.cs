using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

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
        ("solar_panel", 1), ("well", 1), ("greenhouse", 1), ("housing", 1), ("workshop", 1), ("waste_store", 1), ("solar_panel", 2), ("water_tank", 1),
        ("scrapyard", 1), ("housing", 2), ("workshop", 2), ("landing_pad", 1), ("solar_panel", 3), ("housing", 3), ("oxygen_pump", 1), ("greenhouse", 2),
        ("infirmary", 1), ("laboratory", 1), ("housing", 4), ("compactor", 1), ("workshop", 3), ("solar_panel", 4), ("depot", 1), ("factory", 1), ("housing", 5), ("well", 2),
        ("canteen", 1), ("security_center", 1), ("airlock", 1), ("housing", 6), ("pine", 20), ("workshop", 4), ("oxygen_pump", 2), ("waste_store", 2),
        ("greenhouse", 3), ("housing", 7), ("scrapyard", 2), ("compactor", 2), ("housing", 8), ("pine", 40), ("oxygen_pump", 3), ("housing", 9), ("security_center", 2),
        ("compactor", 3), ("canteen", 2), ("housing", 10), ("housing", 11), ("pine", 60), ("oxygen_pump", 4), ("laboratory", 2), ("housing", 12),
        ("compactor", 4), ("housing", 13), ("housing", 14),
    ];

    private GameState State => sim.State;

    public void Act()
    {
        var (x, y) = (State.Sector.StartX, State.Sector.StartY);
        var minutes = State.Seconds / 60;
        if (State.Surveys.Count == 0)
        {
            // A bit further every time.
            for (var reach = 14; reach < 90 && reach < 38 + minutes; reach += 3)
                if (sim.OrderSurvey(x - reach, y - reach, x + reach, y + reach, true) > 0) break;
        }
        if (State.Seconds % 5 < 1)
        {
            var r = 12 + (int)(minutes * 1.2);
            sim.MarkForCleaning(x - r, y - r, x + r, y + r, true);
        }
        ChooseRecipes();
        if (State.Seconds % 10 < 1) AskForPeople();
        if (State.Buildings.Find(b => b.Def.Crate && !b.Opened) is { } crate) sim.OpenCrate(crate.Id);

        if (Needed() is { } urgent) TryBuild(State.Config.Building(urgent));
        else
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

    /// <summary>What is running out and has no building on the way.</summary>
    private string? Needed()
    {
        // Nobody cleans when there is nowhere to put the waste.
        if (State.CountOf("waste_store") == 0 && State.Economy.Fill(ResourceType.Waste) > 0.7 && State.CountOf("well") > 0) return "waste_store";
        if (State.CountOf("housing") >= 3 && State.Economy.Fill(ResourceType.Waste) > 0.8 && State.CountOf("compactor") < 1 + State.Colonists.Count / 20
            && State.Buildings.All(b => b.Def.Id != "compactor" || b.Completed)) return "compactor";
        foreach (var (type, id) in new[] { (ResourceType.Energy, "solar_panel"), (ResourceType.Water, "well"), (ResourceType.Food, "greenhouse") })
            if (State.CountOf(id) > 0 && State.Economy.Fill(type) < 0.5 && State.Economy.Flows.PerMinute(type) < (State.Colonists.Count > 12 ? 1 : 0)
                && State.Buildings.All(b => b.Def.Id != id || b.Completed && b.Status != BuildingStatus.NoWorkers))
                return id;
        // Without spare parts everything ends up stopping.
        if (State.Colonists.Count >= 18 && State.CountOf("factory") == 0 && State.Economy.Stock(ResourceType.Spares) < 1) return "factory";
        // One greenhouse and one well feed a handful of people; whoever will look after it comes in the next flight.
        foreach (var (id, people) in new[] { ("well", 13.0), ("greenhouse", 8.0) })
            if (State.CountOf("housing") >= 2 && State.CountOf(id) < State.Colonists.Count / people) return id;
        return null;
    }

    /// <summary>Asks for whoever is missing: first one per building that has no specialist, then the usual proportions.</summary>
    private void AskForPeople()
    {
        if (State.ArrivalIn >= 0 || State.ArrivalCooldown > 0 || ArrivalSystem.Pad(State) is null) return;
        int Built(string id) => State.Buildings.Count(b => b.Def.Id == id && b.Completed);
        var people = State.Colonists.Count;
        var wanted = new (Role Role, double Share)[]
        {
            (Role.Botanist, Math.Max(people / 7.0, Built("greenhouse") + Built("laboratory"))),
            (Role.Guard, Built("security_center") * 2),
            (Role.Medic, 1 + people / 12.0),
            (Role.Miner, State.MinesFound > 0 ? 1 + people / 8.0 : 1),
            (Role.Technician, people / 3.5),
            (Role.Dosimetrist, 2 + people / 30.0),
            (Role.Decontaminator, people / 4.0),
        };
        foreach (var role in Enum.GetValues<Role>()) sim.SetRequest(role, 0);
        var seats = Math.Min(ArrivalSystem.Seats(State), State.Beds - people);
        // Short of food: nobody else until there is, except whoever grows it.
        var hungry = State.Economy.Fill(ResourceType.Food) < 0.35 && State.Economy.Flows.PerMinute(ResourceType.Food) < 1;
        if (hungry) seats = Math.Min(seats, (int)Math.Ceiling(wanted[0].Share) - State.Colonists.Count(c => c.Role == Role.Botanist));
        for (var i = 0; i < seats; i++)
        {
            var next = hungry ? wanted[0] : wanted.MaxBy(w => (w.Share - State.Colonists.Count(c => c.Role == w.Role) - State.Request.GetValueOrDefault(w.Role)) / Math.Max(1, w.Share));
            sim.SetRequest(next.Role, State.Request.GetValueOrDefault(next.Role) + 1);
        }
        sim.RequestReinforcements();
    }

    /// <summary>The first workshop makes whichever material is scarcer, the second medicine if it is needed, and so on.</summary>
    private void ChooseRecipes()
    {
        double Stock(ResourceType type) => State.Economy.Stock(type);
        // The botanists go to the greenhouses first.
        foreach (var lab in State.Buildings.Where(b => b.Def.Id == "laboratory" && b.Completed)) lab.Enabled = Stock(ResourceType.Food) > 20;
        foreach (var factory in State.Buildings.Where(b => b.Def.Id == "factory"))
        {
            // Enough weapons for the guards, and the rest of the time spare parts.
            var machine = Stock(ResourceType.Weapons) < State.CountOf("security_center") * 2 && Stock(ResourceType.Spares) >= 1.5 ? "weapons" : "spares";
            var index = factory.Def.Recipes.FindIndex(r => r.Id == machine);
            if (factory.Recipe != index) sim.SetRecipe(factory.Id, index);
        }
        var workshops = State.Buildings.Where(b => b.Def.Id == "workshop").ToList();
        for (var i = 0; i < workshops.Count; i++)
        {
            var wanted = i switch
            {
                0 => Stock(ResourceType.Zirconium) > 60 && Stock(ResourceType.Mycelium) < 30 ? "mycelium" : "zirconium",
                1 => Stock(ResourceType.Medicine) < 6 && workshops.Count == 2 && Stock(ResourceType.Mycelium) > 6 ? "medicine"
                    : Stock(ResourceType.Mycelium) > 50 && Stock(ResourceType.Ore) > 60 ? "zirconium" : "mycelium",
                2 => Stock(ResourceType.Medicine) < 10 ? "medicine" : "zirconium",
                _ => Stock(ResourceType.Mycelium) < 30 && Stock(ResourceType.Zirconium) > 40 ? "mycelium" : "zirconium",
            };
            var recipe = workshops[i].Def.Recipes.FindIndex(r => r.Id == wanted);
            if (workshops[i].Recipe != recipe) sim.SetRecipe(workshops[i].Id, recipe);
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
