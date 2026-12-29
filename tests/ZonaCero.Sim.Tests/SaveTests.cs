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
        sim.Measure(x + 5, y);
        sim.CleanManually(x + 4, y);
        sim.Place(TestGame.Config.Building("corridor"), x - 2, y);
        sim.Place(TestGame.Config.Building("well"), x - 1, y + 2);
        sim.MarkForCleaning(x + 3, y - 4, x + 7, y + 4, true);
        sim.SetPriority(JobType.Clean, 3);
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
    [InlineData("{ \"format\": 1, \"tick\": ")]
    [InlineData("{ \"format\": 1 }")]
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
        var json = Snapshot(TestGame.New()).Replace("\"format\":1", "\"format\":99");
        Assert.Contains("newer", Assert.Throws<SaveException>(() => SaveSerializer.Deserialize(json)).Message);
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
