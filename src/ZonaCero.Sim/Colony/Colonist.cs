namespace ZonaCero.Sim.Colony;

public enum JobType { None, Build, Operate, Clean, Rest, Wander }

public sealed class Colonist
{
    public required int Id { get; init; }
    public required string Name { get; init; }

    /// <summary>Position in cells. Whole numbers are cell centres.</summary>
    public double X { get; set; }
    public double Y { get; set; }

    public JobType Job { get; set; }
    /// <summary>Building id for Build, Operate and Rest; cell index for Clean and Wander.</summary>
    public int Target { get; set; } = -1;
    public List<int> Path { get; set; } = [];
    public int PathStep { get; set; }

    /// <summary>0 to 100. Reaches zero = dies.</summary>
    public double Health { get; set; } = 100;
    /// <summary>1 = just drank, 0 = dehydrated.</summary>
    public double Hydration { get; set; } = 1;
    public double Nutrition { get; set; } = 1;
    /// <summary>1 = rested, 0 = exhausted.</summary>
    public double Rest { get; set; } = 1;
    /// <summary>Accumulated dose, in mSv.</summary>
    public double Dose { get; set; }
    /// <summary>Share of the allowed shift in radiation already used. At 1 they must go back.</summary>
    public double ShiftUsed { get; set; }

    // They stay true until the colonist fully recovers.
    public bool Tired { get; set; }
    public bool Sick { get; set; }
    public bool ShiftOver { get; set; }

    public double DecisionTimer { get; set; }
    public double ReviewTimer { get; set; }

    public bool Arrived => PathStep >= Path.Count;
    public bool MustRest => Tired || Sick || ShiftOver;
}
