namespace ZonaCero.Sim;

/// <summary>
/// Ore comes from the mines and becomes zirconium, the metal of the colony. Mycelium is pressed fungus,
/// its light material. Meat is grown from cells in the laboratory, and herbs in the greenhouse, for the medicine.
/// Raw water comes from the river and nobody can drink it until it is distilled. Containers are shielded, for the buried drums.
/// </summary>
public enum ResourceType { Energy, Water, Food, Meat, Scrap, Ore, Zirconium, Mycelium, Spares, Weapons, Medicine, Waste, Herbs, RawWater, Container }

public enum RadiationLevel { Safe, Caution, Danger, Lethal }

/// <summary>Speciality of a colonist, for life. Everyone helps to build, more slowly than a technician.</summary>
public enum Role { Technician, Dosimetrist, Decontaminator, Botanist, Miner, Medic, Guard }

/// <summary>What a colonist suffers from. Only one at a time: the acute radiation sickness replaces any other.</summary>
public enum Illness { None, Cold, Sprain, Fracture, Malnutrition, LungInfection, SkinInfection, AcuteRadiation }

/// <summary>How many people the expedition starts with.</summary>
public enum Difficulty { Easy, Normal, Hard }

public enum StabilityLevel { Bad, Unstable, Fair, Good, Excellent }
