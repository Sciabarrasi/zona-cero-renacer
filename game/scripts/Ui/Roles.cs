using Godot;
using ZonaCero.Sim;

namespace ZonaCero.Game.Ui;

/// <summary>Icon and suit colour of each speciality.</summary>
public static class Roles
{
    public static readonly Role[] All = Enum.GetValues<Role>();

    public static string Icon(Role role) => role switch
    {
        Role.Technician => "build",
        Role.Dosimetrist => "geiger",
        Role.Decontaminator => "clean",
        Role.Botanist => "leaf",
        Role.Miner => "pick",
        Role.Medic => "medic",
        _ => "shield",
    };

    public static Color Suit(Role role) => role switch
    {
        Role.Technician => new Color("f0964a"),
        Role.Dosimetrist => new Color("6fb4ea"),
        Role.Decontaminator => new Color("f3e463"),
        Role.Botanist => new Color("86c95e"),
        Role.Miner => new Color("b98a66"),
        Role.Medic => new Color("f4f4f0"),
        _ => new Color("8391d6"),
    };
}
