using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.World;

/// <summary>The ground. A shader paints it from two small textures with the state of every cell.</summary>
public sealed partial class TerrainView : MeshInstance3D
{
    private const int Margin = 44;
    private const double RefreshSeconds = 0.2;

    private WorldGrid _grid = null!;
    private ShaderMaterial _material = null!;
    private ImageTexture _stateTexture = null!, _flagsTexture = null!;
    private float[] _state = null!;
    private byte[] _flags = null!;
    private double _refresh;
    private float _heat, _gridLines;

    public bool HeatMap { get; set; }
    public bool GridLines { get; set; }

    public void Setup(GameState state)
    {
        _grid = state.Grid;
        _state = new float[_grid.Count * 4];
        _flags = new byte[_grid.Count * 2];
        _stateTexture = ImageTexture.CreateFromImage(StateImage());
        _flagsTexture = ImageTexture.CreateFromImage(FlagsImage());
        var radiation = state.Config.Balance.Radiation;

        _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain.gdshader") };
        _material.SetShaderParameter("state_smooth", _stateTexture);
        _material.SetShaderParameter("state_cells", _stateTexture);
        _material.SetShaderParameter("flags", _flagsTexture);
        _material.SetShaderParameter("map_size", new Vector2(_grid.Width, _grid.Height));
        _material.SetShaderParameter("cell_size", Space.Cell);
        _material.SetShaderParameter("thresholds",
            new Vector3((float)radiation.CautionFrom, (float)radiation.DangerFrom, (float)radiation.LethalFrom));
        Mesh = BuildMesh();
        MaterialOverride = _material;
        CastShadow = ShadowCastingSetting.Off;
    }

    /// <summary>Highlights a rectangle of cells. Null hides it.</summary>
    public void ShowCursor(Rect2I? cells, Color color)
    {
        _material.SetShaderParameter("cursor_rect", cells is { } r
            ? new Vector4(r.Position.X, r.Position.Y, r.Size.X, r.Size.Y) : Vector4.Zero);
        _material.SetShaderParameter("cursor_color", color);
    }

    public override void _Process(double delta)
    {
        _heat = Mathf.MoveToward(_heat, HeatMap ? 1 : 0, (float)delta * 5);
        _gridLines = Mathf.MoveToward(_gridLines, GridLines ? 1 : 0, (float)delta * 5);
        _material.SetShaderParameter("heat", _heat);
        _material.SetShaderParameter("grid_lines", _gridLines);

        _refresh -= delta;
        if (_refresh > 0) return;
        _refresh = RefreshSeconds;
        _stateTexture.Update(StateImage());
        _flagsTexture.Update(FlagsImage());
    }

    /// <summary>So that an order of the player is seen at once.</summary>
    public void RefreshNow() => _refresh = 0;

    private Image StateImage()
    {
        for (var i = 0; i < _grid.Count; i++)
        {
            _state[i * 4] = (float)_grid.Ground[i];
            _state[i * 4 + 1] = (float)_grid.Vegetation[i];
            _state[i * 4 + 2] = (float)_grid.Dose[i];
            _state[i * 4 + 3] = _grid.Measured[i] ? 1 : 0;
        }
        var bytes = new byte[_state.Length * sizeof(float)];
        Buffer.BlockCopy(_state, 0, bytes, 0, bytes.Length);
        return Image.CreateFromData(_grid.Width, _grid.Height, false, Image.Format.Rgbaf, bytes);
    }

    private Image FlagsImage()
    {
        for (var i = 0; i < _grid.Count; i++)
        {
            _flags[i * 2] = _grid.Marked[i] ? (byte)255 : (byte)0;
            _flags[i * 2 + 1] = _grid.BuildingAt[i] >= 0 ? (byte)255 : (byte)0;
        }
        return Image.CreateFromData(_grid.Width, _grid.Height, false, Image.Format.Rg8, _flags);
    }

    /// <summary>Flat where it is played, and gentle hills around it.</summary>
    private ArrayMesh BuildMesh()
    {
        var hills = new FastNoiseLite { Seed = 7, Frequency = 0.035f };
        int across = _grid.Width + 2 * Margin, down = _grid.Height + 2 * Margin;
        var vertices = new List<Vector3>(across * down * 6);
        var corners = new Vector3[across + 1, down + 1];
        for (var x = 0; x <= across; x++)
            for (var y = 0; y <= down; y++)
            {
                float cx = x - Margin, cy = y - Margin;
                var outside = Math.Max(Math.Max(-cx, cx - _grid.Width), Math.Max(-cy, cy - _grid.Height));
                var height = outside <= 0 ? 0 : Mathf.SmoothStep(0, 14, outside) * (2.2f + 5.5f * (hills.GetNoise2D(cx, cy) + 0.25f)) + outside * 0.05f;
                corners[x, y] = new Vector3((cx - 0.5f) * Space.Cell, height, (cy - 0.5f) * Space.Cell);
            }
        for (var x = 0; x < across; x++)
            for (var y = 0; y < down; y++)
                vertices.AddRange([corners[x, y], corners[x + 1, y], corners[x + 1, y + 1], corners[x, y], corners[x + 1, y + 1], corners[x, y + 1]]);

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = vertices.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}
