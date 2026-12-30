using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

public enum BuildingStatus { UnderConstruction, Disabled, Disconnected, NoWorkers, NoPower, LowPower, NoInput, StorageFull, Broken, Unexplored, Working }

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

    /// <summary>Only for the supply crate: its contents have already been handed out.</summary>
    public bool Opened { get; set; }

    /// <summary>Position of the chosen recipe in the definition.</summary>
    public int Recipe { get; set; }
    /// <summary>1 = as new, 0 = broken. Only electrical buildings wear out.</summary>
    public double Condition { get; set; } = 1;
    /// <summary>0 to 1, of the repair in progress.</summary>
    public double RepairProgress { get; set; }

    // Derived on every tick.
    public bool Connected { get; set; }
    public BuildingStatus Status { get; set; }
    /// <summary>0 to 1: share of its nominal rate at which it is running.</summary>
    public double Efficiency { get; set; }

    public bool Completed => BuiltSeconds >= Def.BuildSeconds;
    public double BuildProgress => Def.BuildSeconds <= 0 ? 1 : Math.Min(1, BuiltSeconds / Def.BuildSeconds);
    public double CenterX => X + (Def.Width - 1) / 2.0;
    public double CenterY => Y + (Def.Height - 1) / 2.0;
    private RecipeDef? CurrentRecipe => Def.Recipes.Count == 0 ? null : Def.Recipes[Recipe];
    public Dictionary<ResourceType, double> Produces => CurrentRecipe?.Produces ?? Def.Produces;
    public Dictionary<ResourceType, double> Consumes => CurrentRecipe?.Consumes ?? Def.Consumes;
    public Role Role => CurrentRecipe?.Role ?? Def.Role;
    public bool WantsWorkers => Def.Workers > 0 && !Def.Mine && Completed && Enabled && Connected && !OutputBlocked;

    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + Def.Width && y < Y + Def.Height;
}
