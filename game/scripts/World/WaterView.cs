using Godot;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.World;

/// <summary>The surface of rivers and swamps. The ground under it sinks, see <see cref="TerrainView"/>.</summary>
public sealed partial class WaterView : MeshInstance3D
{
    private const float Level = -0.2f;

    public void Setup(WorldGrid grid)
    {
        CastShadow = ShadowCastingSetting.Off;
        List<Vector3> vertices = [];
        List<Vector2> depths = [];
        List<Color> kinds = [];
        for (var y = -TerrainView.Margin; y < grid.Height + TerrainView.Margin; y++)
            for (var x = -TerrainView.Margin; x < grid.Width + TerrainView.Margin; x++)
            {
                if (At(grid, x, y) is var kind && kind == WaterKind.None) continue;
                var color = kind == WaterKind.Swamp ? Colors.White : Colors.Black;
                foreach (var (dx, dy) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
                {
                    vertices.Add(new Vector3((x + dx - 0.5f) * Space.Cell, Level, (y + dy - 0.5f) * Space.Cell));
                    depths.Add(new Vector2(IsDeep(grid, x + dx, y + dy) ? 1 : 0, 0));
                    kinds.Add(color);
                }
            }
        // The maps from before 0.11 have none.
        if (vertices.Count == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        arrays[(int)Mesh.ArrayType.TexUV] = depths.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = kinds.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        Mesh = mesh;
        MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader") };
    }

    /// <summary>What covers a cell. The river goes on straight out of the map.</summary>
    public static WaterKind At(WorldGrid grid, int x, int y)
    {
        var kind = grid.Water[grid.Index(Math.Clamp(x, 0, grid.Width - 1), Math.Clamp(y, 0, grid.Height - 1))];
        return kind == WaterKind.River || grid.Contains(x, y) ? kind : WaterKind.None;
    }

    /// <summary>Whether the four cells that share a corner are water, so that the walkable ground stays flat.</summary>
    public static bool IsDeep(WorldGrid grid, int x, int y) =>
        At(grid, x, y) != WaterKind.None && At(grid, x - 1, y) != WaterKind.None && At(grid, x, y - 1) != WaterKind.None && At(grid, x - 1, y - 1) != WaterKind.None;
}
