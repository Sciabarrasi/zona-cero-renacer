using System.Text.Json.Nodes;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Sim.Tests;

/// <summary>Milestones, supplies and blueprints: the dealings with the State.</summary>
public class StateTests
{
    private static readonly GameConfig Config = TestGame.Config;

    /// <summary>A clean colony with a landing pad and points to spend, that no milestone interrupts.</summary>
    private static Simulation Ready(int points = 1000)
    {
        var sim = TestGame.Clean();
        sim.Finished("landing_pad", 4, 3);
        foreach (var m in Config.Milestones) sim.State.CompletedMilestones.Add(m.Id);
        sim.State.StatePoints = points;
        return sim;
    }

    private static string Snapshot(Simulation sim) => SaveSerializer.Serialize(SaveData.Capture(sim.State, DateTime.UnixEpoch));

    [Fact]
    public void Each_milestone_gives_its_points_once()
    {
        var sim = TestGame.Clean();
        sim.Finished("landing_pad", 4, 3);
        sim.Run(2);
        var reached = sim.DrainEvents().Where(e => e.Type == SimEventType.MilestoneReached).ToList();
        Assert.Contains(reached, e => e.Text == "pad_ready");
        Assert.Equal(reached.Sum(e => e.Amount), sim.State.StatePoints);
        var points = sim.State.StatePoints;
        sim.Demolish(sim.State.Buildings.Find(b => b.Def.LandingPad)!.Id);
        sim.Finished("landing_pad", 4, 3);
        sim.Run(2);
        Assert.Equal(points, sim.State.StatePoints);
    }

    [Fact]
    public void The_later_the_stage_the_more_points_it_gives()
    {
        var stages = Config.Milestones.GroupBy(m => m.Stage).OrderBy(g => g.Key).ToList();
        Assert.Equal([1, 2, 3, 4, 5], stages.Select(g => g.Key));
        for (var i = 1; i < stages.Count; i++)
        {
            Assert.True(stages[i].Sum(m => m.Points) > 1.5 * stages[i - 1].Sum(m => m.Points));
            Assert.True(stages[i].Average(m => m.Points) > stages[i - 1].Average(m => m.Points));
        }
        // Everything can be obtained by whoever saves, and by nobody else: there is little left for supplies.
        int all = Config.Milestones.Sum(m => m.Points), blueprints = Config.Buildings.Sum(b => b.Blueprint);
        Assert.InRange(blueprints, all * 0.9, all);
    }

    [Fact]
    public void An_order_is_paid_when_called_and_arrives_whole()
    {
        var sim = Ready();
        sim.SetOrder("spares", 2);
        sim.SetOrder("security", 1);
        var price = SupplySystem.Price(sim.State);
        Assert.Equal(12, price);
        Assert.True(sim.RequestSupplies().Ok);
        Assert.Equal(1000 - price, sim.State.StatePoints);
        Assert.Equal(Refusal.SuppliesComing, sim.RequestSupplies().Refusal);
        // What is ordered afterwards does not change what is already on its way.
        sim.SetOrder("spares", 0);
        sim.SetOrderSize(2);
        var (spares, weapons) = (sim.State.Economy.Stock(ResourceType.Spares), sim.State.Economy.Stock(ResourceType.Weapons));
        sim.Run(SupplySystem.FlightSeconds(sim.State) + 1);
        Assert.InRange(sim.State.Economy.Stock(ResourceType.Spares) - spares, 11, 12.01);
        Assert.InRange(sim.State.Economy.Stock(ResourceType.Weapons) - weapons, 2.9, 3.01);
        Assert.Equal(1, sim.State.Stats.SupplyFlights);
        Assert.Equal(Refusal.SuppliesCooldown, sim.RequestSupplies().Refusal);
    }

    [Fact]
    public void An_order_has_a_limit_a_price_and_needs_a_pad()
    {
        var sim = Ready(points: 5);
        Assert.Equal(Refusal.EmptyOrder, sim.RequestSupplies().Refusal);
        sim.SetOrder("food", 2);
        sim.SetOrder("water", 9);
        Assert.Equal(Config.Supplies.CratesPerFlight, SupplySystem.CratesOrdered(sim.State));
        sim.SetOrder("water", -4);
        Assert.Equal(2, SupplySystem.CratesOrdered(sim.State));
        Assert.Equal(Refusal.NotEnoughPoints, sim.RequestSupplies().Refusal);
        Assert.Equal(5, sim.State.StatePoints);

        var pad = sim.State.Buildings.Find(b => b.Def.LandingPad)!;
        sim.SetPad(pad.Id, people: true, trade: false);
        Assert.Equal(Refusal.PadClosedToSupplies, sim.RequestSupplies().Refusal);
        sim.Demolish(pad.Id);
        Assert.Equal(Refusal.NoLandingPad, sim.RequestSupplies().Refusal);
    }

    [Fact]
    public void Without_a_pad_when_it_arrives_the_points_come_back()
    {
        var sim = Ready();
        sim.SetOrder("food", 1);
        Assert.True(sim.RequestSupplies().Ok);
        sim.Demolish(sim.State.Buildings.Find(b => b.Def.LandingPad)!.Id);
        sim.Run(SupplySystem.FlightSeconds(sim.State) + 1);
        Assert.Equal(1000, sim.State.StatePoints);
        Assert.Contains(sim.DrainEvents(), e => e.Type == SimEventType.SuppliesCancelled);
        Assert.Empty(sim.State.Cargo);
    }

    [Fact]
    public void Two_helicopters_never_share_a_pad_at_once()
    {
        var sim = Ready();
        sim.SetOrder("food", 1);
        sim.State.ArrivalIn = 30;
        Assert.Equal(Refusal.PadBusy, SupplySystem.Blocker(sim.State));
        sim.Finished("landing_pad", 9, 3);
        Assert.Equal(Refusal.None, SupplySystem.Blocker(sim.State));
        Assert.NotEqual(ArrivalSystem.Pad(sim.State), SupplySystem.Pad(sim.State));
    }

    [Fact]
    public void Larger_crates_are_a_better_deal()
    {
        var sizes = Config.Supplies.Sizes;
        for (var i = 1; i < sizes.Count; i++)
            Assert.True(sizes[i].Contents / sizes[i].Price > sizes[i - 1].Contents / sizes[i - 1].Price);
    }

    [Fact]
    public void An_advanced_building_needs_its_blueprint_and_the_previous_one()
    {
        var sim = Ready(600);
        var (small, large) = (Config.Building("solar_field"), Config.Building("solar_tower"));
        Assert.Equal(Refusal.NoBlueprint, sim.CanPlace(small, 50, 50).Refusal);
        Assert.Equal(Refusal.NeedsPreviousBlueprint, sim.BuyBlueprint(large).Refusal);
        Assert.True(sim.BuyBlueprint(small).Ok);
        Assert.Equal(600 - small.Blueprint, sim.State.StatePoints);
        Assert.Equal(Refusal.AlreadyKnown, sim.BuyBlueprint(small).Refusal);
        Assert.NotEqual(Refusal.NoBlueprint, sim.CanPlace(small, 50, 50).Refusal);
        Assert.True(sim.BuyBlueprint(large).Ok);
        Assert.Equal(Refusal.NotEnoughPoints, sim.BuyBlueprint(Config.Building("deep_well")).Refusal);
        Assert.Equal(Refusal.AlreadyKnown, sim.BuyBlueprint(Config.Building("well")).Refusal);
    }

    [Fact]
    public void Each_step_of_a_line_multiplies_size_benefit_and_cost()
    {
        double Gives(BuildingDef b, ResourceType? type) => type is { } t
            ? b.Produces.GetValueOrDefault(t) + b.Starter.Sum(s => Config.FurnitureOf(s.Id).Produces.GetValueOrDefault(t))
            : b.Beds + b.Starter.Sum(s => Config.FurnitureOf(s.Id).Beds);
        double Cost(BuildingDef b) => b.Cost.Values.Sum() + b.Starter.Sum(s => Config.FurnitureOf(s.Id).Cost.Values.Sum());

        var advanced = Config.Buildings.Where(b => b.Blueprint > 0).ToList();
        Assert.Equal(10, advanced.Count);
        foreach (var def in advanced)
        {
            var previous = Config.Building(def.Improves!);
            var type = def.Beds > 0 ? (ResourceType?)null : def.Produces.Keys.First();
            var (area, before) = (def.Width * def.Height, previous.Width * previous.Height);
            Assert.True(area >= 1.7 * before, def.Id + " size");
            Assert.True(Gives(def, type) >= 4 * Gives(previous, type), def.Id + " benefit");
            Assert.True(Cost(def) >= 3.5 * Cost(previous), def.Id + " cost");
            Assert.True(def.Blueprint > 2 * previous.Blueprint, def.Id + " price");
            // It is the best use of the ground, not only a larger one.
            Assert.True(Gives(def, type) / area > Gives(previous, type) / before, def.Id + " density");
        }
    }

    [Fact]
    public void Nobody_needs_the_State_to_go_on() =>
        Assert.DoesNotContain(Config.Objectives, o => o.Subject is { } id && Config.Buildings.Any(b => b.Id == id && b.Blueprint > 0));

    [Fact]
    public void Points_orders_and_blueprints_survive_a_save()
    {
        var sim = Ready();
        sim.BuyBlueprint(Config.Building("deep_well"));
        sim.SetOrder("medical", 2);
        sim.SetOrderSize(1);
        sim.RequestSupplies();
        sim.Run(5);
        var loaded = SaveSerializer.Deserialize(Snapshot(sim)).Restore(TestGame.Settled);
        Assert.Equal(Snapshot(sim), Snapshot(loaded));
        sim.Run(60);
        loaded.Run(60);
        Assert.Equal(1, loaded.State.Stats.SupplyFlights);
        Assert.Equal(Snapshot(sim), Snapshot(loaded));
    }

    [Fact]
    public void A_game_from_before_the_State_is_recognised_what_it_achieved()
    {
        var sim = TestGame.Clean();
        sim.Finished("landing_pad", 4, 3);
        var root = JsonNode.Parse(Snapshot(sim))!.AsObject();
        root["format"] = 6;
        foreach (var added in new[] { "statePoints", "completedMilestones", "blueprints", "order", "orderSize", "supplyIn", "supplyCooldown", "cargo", "cargoPrice" }) Assert.True(root.Remove(added), added);
        root["stats"]!.AsObject().Remove("supplyFlights");
        foreach (var b in root["buildings"]!.AsArray()) b!["acceptsTrade"] = false;

        var loaded = SaveSerializer.Deserialize(root.ToJsonString()).Restore(TestGame.Settled);
        Assert.Equal(0, loaded.State.StatePoints);
        Assert.NotNull(SupplySystem.Pad(loaded.State));
        loaded.Run(2);
        Assert.Contains("pad_ready", loaded.State.CompletedMilestones);
        Assert.True(loaded.State.StatePoints > 0);
    }
}
