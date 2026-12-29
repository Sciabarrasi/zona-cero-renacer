using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

public enum BuildingStatus { UnderConstruction, Disabled, Disconnected, NoWorkers, NoPower, LowPower, NoInput, StorageFull, Working }

public sealed class Building
{
    public required int Id { get; init; }
    public required BuildingDef Def { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    /// <summary>What was paid for it, needed to refund part of it.</summary>
    public required Dictionary<ResourceType, double> Paid { get; init; }

    public double BuiltSeconds { get; set; }
    public bool Enabled { get; set; } = true;
    /// <summary>True while its output does not fit. It has to drop a bit before restarting, to avoid workers coming and going.</summary>
    public bool OutputBlocked { get; set; }

    // Derived on every tick.
    public bool Connected { get; set; }
    public BuildingStatus Status { get; set; }
    /// <summary>0 to 1: share of its nominal rate at which it is running.</summary>
    public double Efficiency { get; set; }

    public bool Completed => BuiltSeconds >= Def.BuildSeconds;
    public double BuildProgress => Def.BuildSeconds <= 0 ? 1 : Math.Min(1, BuiltSeconds / Def.BuildSeconds);
    public double CenterX => X + (Def.Width - 1) / 2.0;
    public double CenterY => Y + (Def.Height - 1) / 2.0;
    public bool WantsWorkers => Def.Workers > 0 && Completed && Enabled && Connected && !OutputBlocked;

    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + Def.Width && y < Y + Def.Height;
}
