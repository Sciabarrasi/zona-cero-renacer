using ZonaCero.Sim.Colony;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

/// <summary>Rivers and swamps, the bridges that cross them and the drinking water that comes out of a river.</summary>
public class WaterTests
{
    /// <summary>A stream from north to south, east of the camp.</summary>
    /// <returns>Its first column.</returns>
    private static int Stream(Simulation sim, WaterKind kind = WaterKind.River, int away = 20, int width = 4)
    {
        var (grid, x) = (sim.State.Grid, sim.State.Sector.StartX + away);
        for (var y = 0; y < grid.Height; y++)
            for (var i = 0; i < width; i++) (grid.Water[grid.Index(x + i, y)], grid.Tree[grid.Index(x + i, y)]) = (kind, false);
        grid.Recount();
        sim.State.OnBuildingsChanged();
        return x;
    }

    private static Config.BuildingDef Def(Simulation sim, string id) => sim.State.Config.Building(id);

    [Theory]
    [InlineData(WaterKind.River)]
    [InlineData(WaterKind.Swamp)]
    public void Nobody_builds_on_the_water_nor_gets_to_the_other_side(WaterKind kind)
    {
        var sim = TestGame.Clean();
        var (x, y, grid) = (Stream(sim, kind), sim.State.Sector.StartY, sim.State.Grid);
        Assert.Equal(Refusal.Water, sim.CanPlace(Def(sim, "well"), x, y).Refusal);
        Assert.Equal(Refusal.Unreachable, sim.CanPlace(Def(sim, "well"), x + 8, y).Refusal);
        Array.Fill(grid.Measured, false);
        Assert.Equal(0, sim.OrderSurvey(x + 6, y - 2, x + 12, y + 2, true));
        Assert.True(sim.OrderSurvey(x - 4, y - 2, x + 12, y + 2, true) > 0);
        sim.Run(120);
        Assert.DoesNotContain(Enumerable.Range(0, grid.Count), c => grid.Measured[c] && grid.X(c) >= x + 11);
        Assert.All(sim.State.Colonists, c => Assert.True(c.X < x));
    }

    [Fact]
    public void A_bridge_adjusts_to_the_water_and_opens_the_other_side()
    {
        var sim = TestGame.Clean();
        var (x, y, bridge) = (Stream(sim, width: 5), sim.State.Sector.StartY, Def(sim, "bridge"));
        Assert.Equal(Refusal.NoWater, sim.CanPlace(bridge, x - 3, y).Refusal);
        Assert.Equal(Refusal.None, BridgeSystem.Find(sim.State, x + 2, y, 0, out var span));
        Assert.Equal((x, 5, true), (span.X, span.Length, span.AlongX));
        var scrap = sim.State.Economy.Stock(ResourceType.Scrap);
        Assert.True(sim.Place(bridge, x + 2, y).Ok);
        // Paid by its length.
        Assert.Equal(5 * bridge.Cost[ResourceType.Scrap], scrap - sim.State.Economy.Stock(ResourceType.Scrap));
        var built = sim.State.Buildings[^1];
        Assert.Equal(Refusal.Unreachable, sim.CanPlace(Def(sim, "well"), x + 8, y).Refusal);
        // The builders work from the bank.
        for (var i = 0; i < 300 && !built.Completed; i++)
        {
            sim.Run(1);
            Assert.All(sim.State.Colonists, c => Assert.True(c.X < x));
        }
        Assert.True(built.Completed);
        Assert.Equal(Refusal.None, sim.CanPlace(Def(sim, "well"), x + 8, y).Refusal);

        // With somebody on the other side it cannot be taken away.
        sim.PlaceAt(sim.State.Colonists[0], x + 9 - sim.State.Sector.StartX, 0);
        Assert.Equal(Refusal.BridgeInUse, sim.Demolish(built.Id).Refusal);
        sim.PlaceAt(sim.State.Colonists[0], 0, 6);
        Assert.True(sim.Demolish(built.Id).Ok);
        Assert.Equal(Refusal.Unreachable, sim.CanPlace(Def(sim, "well"), x + 8, y).Refusal);
    }

    [Fact]
    public void A_bridge_has_a_longest_length_and_needs_both_banks()
    {
        var sim = TestGame.Clean();
        var (longest, y) = (sim.State.Config.Balance.Bridges.MaxLength, sim.State.Sector.StartY);
        var x = Stream(sim, width: longest);
        Assert.Equal(Refusal.None, sim.CanPlace(Def(sim, "bridge"), x + 1, y).Refusal);
        for (var row = 0; row < sim.State.Grid.Height; row++) sim.State.Grid.Water[sim.State.Grid.Index(x + longest, row)] = WaterKind.River;
        sim.State.OnBuildingsChanged();
        Assert.Equal(Refusal.BridgeTooLong, sim.CanPlace(Def(sim, "bridge"), x + 1, y).Refusal);

        // A mountain that falls straight into the water.
        sim = TestGame.Clean();
        x = Stream(sim);
        for (var row = 0; row < sim.State.Grid.Height; row++) sim.State.Grid.Rock[sim.State.Grid.Index(x + 4, row)] = true;
        sim.State.Grid.Recount();
        sim.State.OnBuildingsChanged();
        Assert.Equal(Refusal.NoBank, sim.CanPlace(Def(sim, "bridge"), x + 1, y).Refusal);
    }

    [Fact]
    public void An_intake_goes_on_the_bank_of_a_river_and_looks_at_it()
    {
        var sim = TestGame.Clean();
        var (x, y, intake) = (Stream(sim), sim.State.Sector.StartY, Def(sim, "river_intake"));
        Assert.Equal(Refusal.NoRiverNear, sim.CanPlace(intake, x - 6, y).Refusal);
        Assert.Equal(Refusal.None, sim.CanPlace(intake, x - 3, y).Refusal);
        // The front of a building looks south until it is turned.
        sim.Place(intake, x - 3, y);
        Assert.Equal(sim.TurnTowardsRiver(intake, x - 3, y), sim.State.Buildings[^1].Turn);
        Assert.Equal(-1, sim.TurnTowardsRiver(intake, x - 6, y));

        var swamp = TestGame.Clean();
        Stream(swamp, WaterKind.Swamp);
        Assert.Equal(Refusal.NoRiverNear, swamp.CanPlace(intake, x - 3, y).Refusal);
    }

    [Fact]
    public void River_water_is_only_good_to_drink_after_a_distiller()
    {
        var sim = TestGame.Clean();
        var x = Stream(sim, away: 16) - sim.State.Sector.StartX;
        sim.Finished("river_intake", x - 3, 0);
        var plant = sim.Finished("purifier", x - 9, 0);
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        sim.Run(30);
        Assert.True(sim.State.Economy.Stock(ResourceType.RawWater) > 5);
        Assert.False(sim.State.Stats.Produced.GetValueOrDefault(ResourceType.Water) > 0);

        sim.Furnished(plant, "distiller");
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        var waste = sim.State.Economy.Stock(ResourceType.Waste);
        sim.Run(90);
        Assert.True(sim.State.Stats.Produced.GetValueOrDefault(ResourceType.Water) > 5);
        Assert.True(sim.State.Economy.Stock(ResourceType.Waste) > waste);
        // Worth the trouble: more than a well.
        Assert.True(sim.State.Config.FurnitureOf("distiller").Produces[ResourceType.Water] > Def(sim, "well").Produces[ResourceType.Water] * 1.5);
    }

    [Fact]
    public void Every_map_has_water_but_leaves_the_camp_dry_and_enough_land_to_walk()
    {
        for (ulong seed = 1; seed <= 12; seed++)
        {
            var state = Simulation.NewGame(TestGame.Config, seed, Difficulty.Easy).State;
            var grid = state.Grid;
            Assert.True(grid.HasRiver, $"seed {seed}");
            var land = Enumerable.Range(0, grid.Count).Where(grid.IsLand).ToList();
            Assert.True(land.Count(c => grid.Zone[c] == state.HomeZone) > land.Count * 0.5, $"seed {seed}");
            Assert.All(grid.CellsWithin(state.CampCell, 8), c => Assert.Equal(WaterKind.None, grid.Water[c]));
            Assert.InRange(grid.Drums.Count, 10, 60);
        }
    }

    [Fact]
    public void Nobody_is_asked_for_what_the_map_does_not_have()
    {
        var sim = TestGame.Clean();
        foreach (var o in sim.State.Config.Objectives.Where(o => o.Essential || o.Track == Config.ObjectiveTrack.Short && o.Id is not ("build_bridge" or "build_purifier" or "first_drum")))
            sim.State.CompletedObjectives.Add(o.Id);
        Assert.DoesNotContain(ObjectiveSystem.Active(sim.State), o => o.Track == Config.ObjectiveTrack.Short);
        Stream(sim);
        Assert.Contains(ObjectiveSystem.Active(sim.State), o => o.Id == "build_bridge");
        Assert.DoesNotContain(ObjectiveSystem.Active(sim.State), o => o.Id == "first_drum");
    }
}
