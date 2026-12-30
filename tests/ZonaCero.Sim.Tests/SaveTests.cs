using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Saving;

namespace ZonaCero.Sim.Tests;

public sealed class SaveTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "zona-cero-tests-" + Guid.NewGuid().ToString("N"));
    private readonly SaveStore _store;

    public SaveTests() => _store = new SaveStore(_folder);

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private static string Snapshot(Simulation sim) => SaveSerializer.Serialize(SaveData.Capture(sim.State, DateTime.UnixEpoch));

    /// <summary>A game with a bit of everything going on.</summary>
    private static Simulation Busy()
    {
        var sim = TestGame.New(7);
        var (x, y) = (sim.State.Sector.StartX, sim.State.Sector.StartY);
        sim.OrderSurvey(x + 14, y, x + 30, y + 10, true);
        sim.Place(TestGame.Config.Building("corridor"), x - 3, y);
        sim.Place(TestGame.Config.Building("well"), x - 2, y + 3);
        sim.MarkForCleaning(x + 8, y - 9, x + 12, y + 9, true);
        sim.SetPriority(JobType.Operate, 3);
        sim.SetRequest(Role.Medic, 1);
        sim.SetRequest(Role.Miner, 2);
        sim.State.Raid.NextIn = 10;
        sim.State.Colonists[0].Illness = Illness.LungInfection;
        sim.State.Colonists[1].Radiation = 0.99;
        sim.State.Colonists[2].Convalescence = 100;
        (sim.State.Stability, sim.State.Shock) = (71, 5);
        sim.State.Rain.NextIn = 20;
        foreach (var mine in sim.State.Buildings.Where(b => b.Def.Mine))
            Array.Fill(sim.State.Grid.Measured, true, sim.State.Grid.Index((int)mine.CenterX, (int)mine.CenterY), 1);
        sim.Run(47.3);
        return sim;
    }

    [Fact]
    public void Loading_gives_back_exactly_the_same_game()
    {
        var sim = Busy();
        _store.Write(1, SaveData.Capture(sim.State, DateTime.UnixEpoch));
        var loaded = _store.Read(1, out var fromBackup)!.Restore(TestGame.Config);
        Assert.False(fromBackup);
        Assert.Equal(Snapshot(sim), Snapshot(loaded));
    }

    [Fact]
    public void A_loaded_game_continues_like_the_original_one()
    {
        var original = Busy();
        var loaded = SaveSerializer.Deserialize(Snapshot(original)).Restore(TestGame.Config);
        original.Run(300);
        loaded.Run(300);
        Assert.Equal(Snapshot(original), Snapshot(loaded));
    }

    [Fact]
    public void Same_seed_and_orders_give_the_same_game()
    {
        var (a, b) = (Busy(), Busy());
        a.Run(120);
        b.Run(120);
        Assert.Equal(Snapshot(a), Snapshot(b));
        Assert.NotEqual(Snapshot(TestGame.New(1)), Snapshot(TestGame.New(2)));
    }

    [Fact]
    public void Capturing_does_not_share_memory_with_the_game_in_progress()
    {
        var sim = Busy();
        var data = SaveData.Capture(sim.State, DateTime.UnixEpoch);
        var before = SaveSerializer.Serialize(data);
        sim.Run(60);
        Assert.Equal(before, SaveSerializer.Serialize(data));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"format\": 3, \"tick\": ")]
    [InlineData("{ \"format\": 3 }")]
    [InlineData("[]")]
    [InlineData("{ \"format\": \"x\" }")]
    public void A_damaged_file_falls_back_to_the_backup(string content)
    {
        var sim = Busy();
        _store.Write(1, SaveData.Capture(sim.State, DateTime.UnixEpoch));
        var first = Snapshot(sim);
        sim.Run(10);
        _store.Write(1, SaveData.Capture(sim.State, DateTime.UnixEpoch));
        File.WriteAllText(_store.PathOf(1), content);

        var data = _store.Read(1, out var fromBackup);
        Assert.True(fromBackup);
        Assert.Equal(first, SaveSerializer.Serialize(data!));
    }

    [Fact]
    public void Without_a_usable_backup_the_slot_is_reported_as_damaged()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(_store.PathOf(2), "???");
        Assert.Throws<SaveException>(() => _store.Read(2, out _));
        Assert.Equal(SlotStatus.Damaged, _store.Inspect(2).Status);
        Assert.Equal(SlotStatus.Empty, _store.Inspect(3).Status);
    }

    [Fact]
    public void A_game_from_a_newer_version_is_rejected_with_a_clear_reason()
    {
        var json = Snapshot(TestGame.New()).Replace("\"format\":4", "\"format\":99");
        Assert.Contains("newer", Assert.Throws<SaveException>(() => SaveSerializer.Deserialize(json)).Message);
    }

    [Fact]
    public void A_game_of_the_prototype_is_reported_as_outdated_and_left_untouched()
    {
        Directory.CreateDirectory(_folder);
        const string old = "{ \"format\": 1, \"tick\": 5 }";
        File.WriteAllText(_store.PathOf(1), old);
        Assert.Equal(SlotStatus.Outdated, _store.Inspect(1).Status);
        Assert.Equal(old, File.ReadAllText(_store.PathOf(1)));
    }

    [Fact]
    public void A_game_from_before_the_helicopter_goes_on_where_it_was()
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(Snapshot(TestGame.New()))!.AsObject();
        root["format"] = 2;
        foreach (var added in new[] { "request", "raid", "stability", "shock", "introPending", "difficulty" }) root.Remove(added);
        root["recruitment"] = new System.Text.Json.Nodes.JsonObject { ["medic"] = 1 };
        var people = root["colonists"]!.AsArray();
        foreach (var c in people)
        {
            foreach (var added in new[] { "protein", "radiation", "oxygen", "outOfOxygen", "illness", "healing", "convalescence", "withdrawn" }) c!.AsObject().Remove(added);
            (c!["dose"], c["shiftUsed"], c["shiftOver"], c["sick"], c["injured"], c["trainingLeft"]) = (100, 0.25, false, false, false, 0);
        }
        (people[0]!["injured"], people[1]!["job"]) = (true, "train");

        var sim = SaveSerializer.Deserialize(root.ToJsonString()).Restore(TestGame.Config);
        Assert.Equal(0.25, sim.State.Colonists[2].Radiation);
        Assert.Equal(0.75, sim.State.Colonists[2].Oxygen);
        Assert.Equal(Illness.Fracture, sim.State.Colonists[0].Illness);
        Assert.False(sim.State.IntroPending);
        sim.Run(60);
        Assert.Equal(10, sim.State.Colonists.Count);
    }

    [Fact]
    public void A_game_that_began_with_a_shelter_keeps_it()
    {
        var root = System.Text.Json.Nodes.JsonNode.Parse(Snapshot(TestGame.New()))!.AsObject();
        root["format"] = 3;
        root.Remove("difficulty");
        var sim = SaveSerializer.Deserialize(root.ToJsonString()).Restore(TestGame.Config);
        Assert.Equal(Difficulty.Easy, sim.State.Difficulty);
        sim.Run(1);
        Assert.Equal(10, sim.State.Beds);
        Assert.All(sim.State.Buildings.Where(b => b.Def.Id is "shelter" or "generator"), b => Assert.True(b.Connected));
    }

    [Fact]
    public void Slots_are_independent_and_leave_no_temporary_files()
    {
        _store.Write(1, SaveData.Capture(TestGame.New(1).State, DateTime.UnixEpoch));
        _store.Write(3, SaveData.Capture(TestGame.New(3).State, DateTime.UnixEpoch));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
        _store.Delete(1);
        Assert.Equal(SlotStatus.Empty, _store.Inspect(1).Status);
        Assert.Equal(SlotStatus.Ok, _store.Inspect(3).Status);
    }
}
