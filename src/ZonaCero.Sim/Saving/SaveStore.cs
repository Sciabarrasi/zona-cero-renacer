using System.Text;

namespace ZonaCero.Sim.Saving;

public enum SlotStatus { Empty, Ok, Damaged, Outdated }

public sealed record SlotInfo(int Slot, SlotStatus Status, SaveData? Data);

/// <summary>
/// Save slots in a folder. Each save is written to a temporary file which only then replaces the previous one,
/// and the previous one is kept as a backup. A power cut never leaves the player without a game.
/// </summary>
public sealed class SaveStore(string folder)
{
    public const int SlotCount = 3;

    // Autosave and manual save may overlap.
    private readonly Lock _lock = new();

    public string PathOf(int slot) => Path.Combine(folder, $"partida_{slot}.json");
    public string BackupPathOf(int slot) => PathOf(slot) + ".bak";

    public void Write(int slot, SaveData data)
    {
        CheckSlot(slot);
        var bytes = Encoding.UTF8.GetBytes(SaveSerializer.Serialize(data));
        lock (_lock)
        {
            Directory.CreateDirectory(folder);
            var path = PathOf(slot);
            var temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, BackupPathOf(slot), ignoreMetadataErrors: true);
            else File.Move(temporary, path);
        }
    }

    /// <summary>Loads the slot, or its backup if the main file is damaged. Null = empty slot.</summary>
    public SaveData? Read(int slot, out bool fromBackup)
    {
        CheckSlot(slot);
        fromBackup = false;
        lock (_lock)
        {
            SaveException? error = null;
            foreach (var path in new[] { PathOf(slot), BackupPathOf(slot) })
            {
                if (!File.Exists(path)) continue;
                try
                {
                    var data = SaveSerializer.Deserialize(File.ReadAllText(path, Encoding.UTF8));
                    fromBackup = path != PathOf(slot);
                    return data;
                }
                catch (SaveException e)
                {
                    error ??= e;
                }
            }
            return error is null ? null : throw error;
        }
    }

    public SlotInfo Inspect(int slot)
    {
        try
        {
            var data = Read(slot, out _);
            return new SlotInfo(slot, data is null ? SlotStatus.Empty : SlotStatus.Ok, data);
        }
        catch (Exception e) when (e is SaveException or IOException or UnauthorizedAccessException)
        {
            return new SlotInfo(slot, e is OutdatedSaveException ? SlotStatus.Outdated : SlotStatus.Damaged, null);
        }
    }

    public void Delete(int slot)
    {
        CheckSlot(slot);
        lock (_lock)
        {
            File.Delete(PathOf(slot));
            File.Delete(BackupPathOf(slot));
        }
    }

    private static void CheckSlot(int slot)
    {
        if (slot is < 1 or > SlotCount) throw new ArgumentOutOfRangeException(nameof(slot));
    }
}
