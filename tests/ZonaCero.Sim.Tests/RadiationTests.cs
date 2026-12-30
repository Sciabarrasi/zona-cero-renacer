using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Tests;

public class RadiationTests
{
    [Fact]
    public void Dose_adds_ground_sources_and_dust()
    {
        var sim = TestGame.Clean();
        var grid = sim.State.Grid;
        int cell = sim.StartCell(8), source = sim.StartCell(10);
        grid.Ground[cell] = 5;
        grid.Dust[cell] = 0.1;
        grid.Hotspots.Add(new Hotspot { Cell = source, InitialStrength = 20, Strength = 20 });

        RadiationSystem.UpdateDose(sim.State);

        // 5 of ground + 20 / (1 + (2/2)²) of the source + 0.1 × 40 of dust.
        Assert.Equal(5 + 10 + 4, grid.Dose[cell], 9);
    }

    [Fact]
    public void Shielding_reduces_the_dose_but_never_below_zero()
    {
        var sim = TestGame.Clean();
        var grid = sim.State.Grid;
        sim.Finished("berm", 8, 0);
        int dirty = sim.StartCell(9), clean = sim.StartCell(7);
        grid.Ground[dirty] = 10;

        RadiationSystem.UpdateDose(sim.State);

        Assert.Equal(6, grid.Dose[dirty], 9);
        Assert.Equal(0, grid.Dose[clean]);
    }

    [Theory]
    [InlineData(0, 20)]
    [InlineData(2, 10)]
    [InlineData(4, 4)]
    [InlineData(1000, 0)]
    public void Sources_fade_with_distance(double distance, double expected) =>
        Assert.Equal(expected, RadiationSystem.Attenuate(20, distance, 2, 0.2), 9);

    [Theory]
    [InlineData(0, RadiationLevel.Safe)]
    [InlineData(1.99, RadiationLevel.Safe)]
    [InlineData(2, RadiationLevel.Caution)]
    [InlineData(10, RadiationLevel.Danger)]
    [InlineData(50, RadiationLevel.Lethal)]
    public void Levels_start_at_their_threshold(double dose, RadiationLevel expected) =>
        Assert.Equal(expected, TestGame.Config.Balance.Radiation.LevelOf(dose));

    [Fact]
    public void Explanation_matches_the_dose_of_every_cell()
    {
        var sim = TestGame.New();
        sim.Run(30);
        sim.State.Economy.SetStock(ResourceType.Waste, 10);
        RadiationSystem.UpdateDose(sim.State);
        for (var cell = 0; cell < sim.State.Grid.Count; cell++)
            Assert.Equal(sim.State.Grid.Dose[cell], RadiationSystem.Explain(sim.State, cell).Dose, 6);
    }

    [Fact]
    public void Waste_stores_radiate_according_to_how_full_they_are()
    {
        var sim = TestGame.Clean();
        sim.Finished("waste_store", 8, 0);
        var cell = sim.StartCell(9, 1);
        RadiationSystem.UpdateDose(sim.State);
        Assert.Equal(0, sim.State.Grid.Dose[cell]);

        sim.State.Economy.SetStock(ResourceType.Waste, sim.State.Economy.Capacity(ResourceType.Waste) / 2);
        RadiationSystem.UpdateDose(sim.State);
        var half = sim.State.Grid.Dose[cell];
        sim.State.Economy.SetStock(ResourceType.Waste, sim.State.Economy.Capacity(ResourceType.Waste));
        RadiationSystem.UpdateDose(sim.State);

        Assert.True(half > 1);
        Assert.Equal(half * 2, sim.State.Grid.Dose[cell], 6);
    }

    [Fact]
    public void Cleaning_turns_contamination_into_waste()
    {
        var sim = TestGame.New();
        var cell = sim.StartCell(5);
        sim.State.Grid.Ground[cell] = 6;
        var waste = 0.0;
        while (sim.State.Grid.Ground[cell] > 0) waste += Decontamination.Clean(sim.State, cell, 2.5);

        Assert.Equal(6 * TestGame.Config.Balance.Waste.WastePerContamination, waste, 9);
        Assert.Equal(waste, sim.State.Economy.Stock(ResourceType.Waste), 9);
        Assert.True(sim.State.Grid.Reclaimed[cell]);
    }

    [Fact]
    public void A_cell_pays_its_scrap_only_once()
    {
        var sim = TestGame.New();
        var cell = sim.StartCell(14);
        sim.State.Economy.SetStock(ResourceType.Scrap, 0);
        sim.State.Grid.Debris[cell] = true;
        for (var i = 0; i < 3; i++)
        {
            sim.State.Grid.Ground[cell] = 6;
            TerrainSystem.UpdateReclaimed(sim.State, cell);
            Decontamination.Clean(sim.State, cell, 10);
        }
        Assert.Equal(TestGame.Config.Balance.Salvage.ScrapPerDebris, sim.State.Economy.Stock(ResourceType.Scrap), 9);
    }

    [Fact]
    public void Hotspots_have_to_be_dug_out_after_the_ground()
    {
        var sim = TestGame.New();
        var hotspot = sim.State.Grid.Hotspots[0];
        Decontamination.Clean(sim.State, hotspot.Cell, sim.State.Grid.Ground[hotspot.Cell]);
        Assert.Equal(hotspot.InitialStrength, hotspot.Strength);
        Assert.False(sim.State.Grid.Reclaimed[hotspot.Cell]);

        Decontamination.Clean(sim.State, hotspot.Cell, 1000);
        Assert.False(hotspot.Active);
        Assert.True(sim.State.Grid.Reclaimed[hotspot.Cell]);
        Assert.Equal(1, sim.State.Stats.HotspotsRemoved);
    }
}
