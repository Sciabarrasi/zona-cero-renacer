using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Sim.Tests;

/// <summary>Buildings that are turned before placing them.</summary>
public class TurnTests
{
    [Fact]
    public void Turning_swaps_the_cells_it_takes_up_and_costs_the_same()
    {
        var sim = TestGame.Clean();
        var def = TestGame.Config.Building("infirmary");
        var (x, y) = (sim.State.Sector.StartX + 8, sim.State.Sector.StartY + 3);
        var cost = sim.CostOf(def);
        Assert.True(sim.Place(def, x, y, 0, 1).Ok);
        var building = sim.State.Buildings[^1];
        Assert.Equal((def.Height, def.Width, 1), (building.Width, building.Height, building.Turn));
        Assert.Equal(cost, building.Paid);
        Assert.Equal(building, sim.State.BuildingAt(sim.State.Grid.Index(x + def.Height - 1, y + def.Width - 1)));
        Assert.Null(sim.State.BuildingAt(sim.State.Grid.Index(x + def.Height, y)));
    }

    [Fact]
    public void What_comes_inside_fits_whatever_the_size_and_the_turn()
    {
        foreach (var def in TestGame.Config.Buildings.Where(b => b.Turnable && b.Interior))
            for (var size = 0; size < def.SizeCount; size++)
                for (var turn = 0; turn < 4; turn++)
                {
                    var cells = def.Footprint(size, turn);
                    var building = new Building { Id = 1, Def = def, X = 0, Y = 0, Width = cells.Width, Height = cells.Height, Turn = turn, Paid = [] };
                    Interior.AddStarter(building, TestGame.Config);
                    Assert.Equal(def.Starter.Count, building.Furniture.Count);
                    Assert.All(building.Furniture, f => Assert.True(
                        Interior.Check(building, f.Def, f.X, f.Y, f.Turn, except: f) == Refusal.None, $"{def.Id} {size} {turn}: {f.Def.Id} at {f.X}, {f.Y}"));
                }
    }

    [Fact]
    public void Four_quarter_turns_leave_the_furniture_where_it_was()
    {
        // The corner where the first piece is goes round the four corners of the room.
        var def = TestGame.Config.Building("infirmary");
        var corners = Enumerable.Range(0, 4).Select(turn =>
        {
            var cells = def.Footprint(0, turn);
            var b = new Building { Id = 1, Def = def, X = 0, Y = 0, Width = cells.Width, Height = cells.Height, Turn = turn, Paid = [] };
            Interior.AddStarter(b, TestGame.Config);
            var f = b.Furniture[0];
            return (Right: f.X + f.Width == Interior.Width(b), Bottom: f.Y + f.Height == Interior.Height(b));
        });
        Assert.Equal([(false, false), (true, false), (true, true), (false, true)], corners);
    }

    [Fact]
    public void The_turn_is_saved_and_games_without_it_still_load()
    {
        var sim = TestGame.Clean();
        Assert.True(sim.Place(TestGame.Config.Building("security_center"), sim.State.Sector.StartX + 8, sim.State.Sector.StartY + 3, 1, 3).Ok);
        var json = SaveSerializer.Serialize(SaveData.Capture(sim.State, DateTime.UnixEpoch));
        Assert.Equal(3, SaveSerializer.Deserialize(json).Restore(TestGame.Config).State.Buildings[^1].Turn);

        var root = System.Text.Json.Nodes.JsonNode.Parse(json)!.AsObject();
        foreach (var building in root["buildings"]!.AsArray()) Assert.True(building!.AsObject().Remove("turn"));
        Assert.All(SaveSerializer.Deserialize(root.ToJsonString()).Restore(TestGame.Config).State.Buildings, b => Assert.Equal(0, b.Turn));
    }

    [Fact]
    public void What_is_dragged_by_the_dozen_is_not_turned()
    {
        var sim = TestGame.Clean();
        Assert.True(sim.Place(TestGame.Config.Building("corridor"), sim.State.Sector.StartX + 9, sim.State.Sector.StartY + 3, 0, 2).Ok);
        Assert.Equal(0, sim.State.Buildings[^1].Turn);
    }
}
