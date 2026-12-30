using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.Tests;

/// <summary>Furniture, machines, crops and the options of the landing pad.</summary>
public class InteriorTests
{
    [Fact]
    public void Every_piece_has_to_fit_in_the_right_building()
    {
        var sim = TestGame.Clean();
        var room = sim.Finished("housing", 3, 1);
        var bunk = TestGame.Config.FurnitureOf("bunk");
        Assert.Equal((8, 8), (Interior.Width(room), Interior.Height(room)));
        Assert.Equal(Refusal.Occupied, sim.CanFurnish(room.Id, bunk, 0, 1, 0).Refusal);
        Assert.Equal(Refusal.DoesNotFit, sim.CanFurnish(room.Id, bunk, 7, 7, 0).Refusal);
        Assert.Equal(Refusal.None, sim.CanFurnish(room.Id, bunk, 6, 7, 1).Refusal); // Turned, it does.
        Assert.Equal(Refusal.WrongRoom, sim.CanFurnish(room.Id, TestGame.Config.FurnitureOf("smelter"), 4, 4, 0).Refusal);
        sim.State.Economy.SetStock(ResourceType.Mycelium, 0);
        Assert.Equal(Refusal.MissingResource, sim.CanFurnish(room.Id, bunk, 6, 7, 1).Refusal);
        var airlock = sim.Finished("airlock", -4, 0);
        Assert.Equal(Refusal.WrongRoom, sim.CanFurnish(airlock.Id, bunk, 0, 0, 0).Refusal);
    }

    [Fact]
    public void Bunks_sleep_two_and_taking_them_away_gives_back_a_part()
    {
        var sim = TestGame.Clean();
        var room = sim.Finished("housing", 3, 1);
        Assert.Equal(6, room.Beds);
        var scrap = sim.State.Economy.Stock(ResourceType.Scrap);
        var half = TestGame.Config.FurnitureOf("bunk").Cost[ResourceType.Scrap] / 2;
        var piece = sim.Furnished(room, "bunk");
        Assert.Equal(8, room.Beds);
        Assert.True(sim.MoveFurniture(room.Id, piece.Id, 6, 6, 0).Ok);
        sim.RemoveFurniture(room.Id, piece.Id);
        Assert.Equal(6, room.Beds);
        Assert.Equal(scrap - half, sim.State.Economy.Stock(ResourceType.Scrap));
        sim.RemoveFurniture(room.Id, 0); // It came with the building.
        Assert.Equal(scrap - half, sim.State.Economy.Stock(ResourceType.Scrap));
        Assert.Equal(4, room.Beds);
    }

    [Fact]
    public void Bigger_buildings_cost_more_and_hold_more()
    {
        var sim = TestGame.Clean();
        var def = TestGame.Config.Building("canteen");
        Assert.Equal(Math.Ceiling(def.Cost[ResourceType.Scrap] * 49 / 25.0), sim.CostOf(def, 2)[ResourceType.Scrap]);
        Assert.True(sim.Place(def, sim.State.Sector.StartX + 3, sim.State.Sector.StartY + 1, 2).Ok);
        var canteen = sim.State.Buildings[^1];
        Assert.Equal((7, 7, 12), (canteen.Width, canteen.Height, Interior.Width(canteen)));
        Assert.Equal(canteen.Id, sim.State.Grid.BuildingAt[sim.StartCell(9, 7)]);
    }

    [Fact]
    public void Every_editable_building_has_room_for_one_of_each_of_its_pieces()
    {
        foreach (var def in TestGame.Config.Buildings.Where(b => b.Interior))
        {
            var building = new Building { Id = 1, Def = def, X = 0, Y = 0, Width = def.Width, Height = def.Height, Paid = [] };
            Interior.AddStarter(building, TestGame.Config);
            foreach (var piece in TestGame.Config.Furniture.Where(f => f.Rooms.Contains(def.Id)))
            {
                var spot = Interior.FindSpot(building, piece);
                Assert.True(spot is not null, $"{piece.Id} does not fit in {def.Id}");
                Interior.Add(building, piece, spot.Value.X, spot.Value.Y, spot.Value.Turn, []);
            }
        }
    }

    [Fact]
    public void Crops_give_everything_at_harvest_and_stop_without_a_botanist()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Energy, 120);
        sim.State.Economy.SetStock(ResourceType.Food, 10);
        var house = sim.Finished("greenhouse", 3, 1);
        while (house.Furniture.Count > 0) sim.RemoveFurniture(house.Id, house.Furniture[0].Id);
        sim.Run(1);
        Assert.Equal(BuildingStatus.Empty, house.Status);
        var crop = sim.Furnished(house, "radish");
        sim.Run(40);
        Assert.Equal(BuildingStatus.Working, house.Status);
        Assert.InRange(crop.Growth, 0.4, 0.95);
        Assert.Equal(0, sim.State.Stats.Produced.GetValueOrDefault(ResourceType.Food));
        sim.Run(20);
        Assert.Equal(1.8 * 45 / 60, sim.State.Stats.Produced[ResourceType.Food], 6);

        foreach (var c in sim.State.Colonists) c.Role = Role.Medic;
        var growth = crop.Growth;
        sim.Run(30);
        Assert.Equal(BuildingStatus.NoWorkers, house.Status);
        Assert.InRange(crop.Growth, growth, growth + 0.05);
    }

    [Fact]
    public void One_botanist_looks_after_several_crops_and_too_many_grow_slower()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Energy, 120);
        var house = sim.Finished("greenhouse", 3, 1);
        Assert.Equal(1, house.PostsFor(Role.Botanist)); // 0.7 of one person.
        for (var i = 0; i < 3; i++) sim.Furnished(house, "tomato");
        Assert.Equal(2, house.PostsFor(Role.Botanist)); // 1.9
        sim.Run(20);
        Assert.InRange(house.Efficiency, 0.4, 0.6);
    }

    [Fact]
    public void Whoever_is_in_the_workshop_works_on_what_is_scarcer()
    {
        var sim = TestGame.Clean();
        var workshop = sim.Finished("workshop", 3, 1);
        foreach (var c in sim.State.Colonists) c.Role = Role.Medic;
        sim.State.Colonists[0].Role = Role.Technician;
        var economy = sim.State.Economy;
        void Set(double zirconium, double mycelium) { economy.SetStock(ResourceType.Zirconium, zirconium); economy.SetStock(ResourceType.Mycelium, mycelium); economy.SetStock(ResourceType.Ore, 30); }
        Set(5, 50);
        sim.Run(15);
        Assert.True(workshop.Stations[0].Efficiency > 0 && workshop.Stations[1].Efficiency == 0);
        Set(90, 2);
        sim.Run(1);
        Assert.True(workshop.Stations[0].Efficiency == 0 && workshop.Stations[1].Efficiency > 0);
        // Without ore there is nothing to melt, however scarce the metal is.
        Set(0, 50);
        economy.SetStock(ResourceType.Ore, 0);
        sim.Run(1);
        Assert.True(workshop.Stations[1].Efficiency > 0);
    }

    [Fact]
    public void Medicine_is_made_from_herbs_and_mycelium_and_each_cabinet_holds_twenty()
    {
        var sim = TestGame.Clean();
        var lab = sim.Finished("laboratory", 3, 1);
        sim.Furnished(lab, "medicine_bench");
        sim.State.Economy.SetStock(ResourceType.Herbs, 10);
        var before = sim.State.Economy.Stock(ResourceType.Medicine);
        sim.Run(60);
        Assert.True(sim.State.Economy.Stock(ResourceType.Medicine) > before + 0.5);
        Assert.True(sim.State.Economy.Stock(ResourceType.Herbs) < 10);

        var infirmary = sim.Finished("infirmary", -7, -1);
        var capacity = sim.State.Economy.Capacity(ResourceType.Medicine);
        sim.Furnished(infirmary, "medicine_cabinet");
        Assert.Equal(capacity + 20, sim.State.Economy.Capacity(ResourceType.Medicine));
    }

    [Fact]
    public void Television_and_fresh_water_make_the_colony_more_stable()
    {
        var sim = TestGame.Clean();
        var canteen = sim.Finished("canteen", 3, 1);
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        sim.Run(1);
        Assert.Equal(0, StabilitySystem.ValueOf(sim.State, StabilityFactor.Comfort));
        sim.Furnished(canteen, "television");
        sim.Run(1);
        Assert.Equal(1, StabilitySystem.ValueOf(sim.State, StabilityFactor.Comfort));
        sim.SetEnabled(canteen.Id, false);
        sim.Run(1);
        Assert.Equal(0, StabilitySystem.ValueOf(sim.State, StabilityFactor.Comfort));
    }

    [Fact]
    public void The_radio_shortens_the_flights_and_the_pad_can_be_closed_to_people()
    {
        var sim = TestGame.Clean();
        sim.State.Economy.SetStock(ResourceType.Energy, 100);
        var pad = sim.Finished("landing_pad", 4, 3);
        var centre = sim.Finished("security_center", 3, -5);
        sim.LayCable(sim.State.Buildings[0].Id, centre.Id);
        var before = ArrivalSystem.FlightSeconds(sim.State);
        sim.Furnished(centre, "radio_terminal");
        sim.Run(1);
        Assert.Equal(before * 0.6, ArrivalSystem.FlightSeconds(sim.State), 6);

        Assert.True(pad is { AcceptsPeople: true, AcceptsTrade: false });
        sim.SetPad(pad.Id, people: true, trade: true);
        Assert.NotNull(ArrivalSystem.Pad(sim.State));
        sim.SetPad(pad.Id, people: false, trade: true);
        Assert.Equal(Refusal.PadClosed, ArrivalSystem.Blocker(sim.State));
    }
}
