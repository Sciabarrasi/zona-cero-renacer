using Godot;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.World;

/// <summary>Conversion between cells of the simulation and metres of the 3D world.</summary>
public static class Space
{
    public const float Cell = 2;

    public static Vector3 ToWorld(double x, double y, float height = 0) => new((float)x * Cell, height, (float)y * Cell);
    public static Vector3 ToWorld(WorldGrid grid, int cell, float height = 0) => ToWorld(grid.X(cell), grid.Y(cell), height);
    public static Vector2I ToCell(Vector3 world) => new(Mathf.RoundToInt(world.X / Cell), Mathf.RoundToInt(world.Z / Cell));

    /// <summary>Always the same pseudo-random number between 0 and 1 for the same cell. Only for looks.</summary>
    public static float Hash(int cell, int salt)
    {
        var h = unchecked((uint)(cell * 374761393 + salt * 668265263));
        h = unchecked((h ^ (h >> 13)) * 1274126177);
        return ((h ^ (h >> 16)) & 0xFFFFFF) / (float)0x1000000;
    }
}
