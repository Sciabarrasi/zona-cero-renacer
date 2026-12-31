namespace ZonaCero.Sim.Colony;

public enum JobType { None, Build, Operate, Repair, Clean, Measure, Mine, Haul, Treat, Eat, Rest, Wander, Shelter, Unearth }

public sealed class Colonist
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required Role Role { get; set; }

    /// <summary>Position in cells. Whole numbers are cell centres.</summary>
    public double X { get; set; }
    public double Y { get; set; }

    public JobType Job { get; set; }
    /// <summary>
    /// Building id, except for Clean, Unearth and Wander (cell), Measure (survey id) and Treat (id of the patient).
    /// </summary>
    public int Target { get; set; } = -1;
    public List<int> Path { get; set; } = [];
    public int PathStep { get; set; }

    /// <summary>0 to 100. Reaches zero = dies.</summary>
    public double Health { get; set; } = 100;
    /// <summary>1 = just drank, 0 = dehydrated.</summary>
    public double Hydration { get; set; } = 1;
    /// <summary>1 = just ate, 0 = starving.</summary>
    public double Nutrition { get; set; } = 1;
    /// <summary>1 = just had meat, 0 = too many days in a row without it. See <see cref="HealthSystem.DaysWithoutMeat"/>.</summary>
    public double Protein { get; set; } = 1;
    /// <summary>1 = rested, 0 = exhausted.</summary>
    public double Rest { get; set; } = 1;
    /// <summary>0 = clean, 1 = the limit, where the acute sickness starts.</summary>
    public double Radiation { get; set; }
    /// <summary>What is left in the tank of the suit, from 1 to 0. Empty = they must go back inside.</summary>
    public double Oxygen { get; set; } = 1;

    public Illness Illness { get; set; }
    /// <summary>0 to 1, of the recovery without a medic.</summary>
    public double Healing { get; set; }
    /// <summary>0 to 1, of the treatment received so far.</summary>
    public double TreatmentProgress { get; set; }
    /// <summary>Seconds in bed that are left after a serious treatment.</summary>
    public double Convalescence { get; set; }

    /// <summary>Units of ore on their back, and as decimals the one that they are digging out.</summary>
    public double Load { get; set; }

    /// <summary>They carry a drum in its container, on the way to the waste stores.</summary>
    public bool HasDrum { get; set; }

    // They stay true until the colonist fully recovers.
    public bool Tired { get; set; }
    public bool OutOfOxygen { get; set; }
    public bool Hungry { get; set; }
    /// <summary>Called back because of too much radiation.</summary>
    public bool Withdrawn { get; set; }

    public bool EatingInBed { get; set; }

    public double DecisionTimer { get; set; }
    public double ReviewTimer { get; set; }

    public bool Arrived => PathStep >= Path.Count;
}
