using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.World;

namespace ZonaCero.Game.World;

/// <summary>The ground. A shader paints it from two small textures with the state of every cell.</summary>
public sealed partial class TerrainView : MeshInstance3D
{
    /// <summary>Cells drawn around the map.</summary>
    public const int Margin = 44;
    /// <summary>Metres that a mountain climbs per cell away from its foot, and its highest point.</summary>
    private const float RockSlope = 1.5f, RockTop = 9;
    private const float RiverDepth = 0.95f, SwampDepth = 0.5f;
    /// <summary>Cells that it takes the hills outside to rise from the river.</summary>
    private const int Valley = 12;
    private const double RefreshSeconds = 0.2;

    private GameState _game = null!;
    private WorldGrid _grid = null!;
    private ShaderMaterial _material = null!;
    private ImageTexture _stateTexture = null!, _flagsTexture = null!;
    private float[] _state = null!;
    private byte[] _flags = null!;
    private double _refresh;
    private float _heat, _gridLines;
    /// <summary>Open cells when the mesh was made. Miners open entrances in the mountains.</summary>
    private int _openCount;

    public bool HeatMap { get; set; }
    public bool GridLines { get; set; }

    public void Setup(GameState state)
    {
        _game = state;
        _grid = state.Grid;
        _state = new float[_grid.Count * 4];
        _flags = new byte[_grid.Count];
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
        _openCount = _grid.OpenCount;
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

        if (_openCount != _grid.OpenCount)
        {
            _openCount = _grid.OpenCount;
            Mesh = BuildMesh();
        }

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
        for (var i = 0; i < _grid.Count; i++) _flags[i] = _grid.Marked[i] ? (byte)255 : (byte)0;
        foreach (var survey in _game.Surveys)
            for (var y = survey.Y; y < survey.Y + survey.Height; y++)
                for (var x = survey.X; x < survey.X + survey.Width; x++)
                    if (_grid.Contains(x, y) && _grid.IsLand(_grid.Index(x, y))) _flags[_grid.Index(x, y)] = 128;
        return Image.CreateFromData(_grid.Width, _grid.Height, false, Image.Format.R8, _flags);
    }

    /// <summary>Cells from each rock cell to the nearest open one, in rings.</summary>
    private int[] RockDepth()
    {
        var depth = new int[_grid.Count];
        var queue = new Queue<int>();
        for (var i = 0; i < depth.Length; i++)
        {
            depth[i] = _grid.Rock[i] ? int.MaxValue : 0;
            if (depth[i] == 0) queue.Enqueue(i);
        }
        while (queue.TryDequeue(out var cell))
            for (var side = 0; side < 4; side++)
            {
                int x = _grid.X(cell) + (side == 0 ? 1 : side == 1 ? -1 : 0), y = _grid.Y(cell) + (side == 2 ? 1 : side == 3 ? -1 : 0);
                if (!_grid.Contains(x, y) || depth[_grid.Index(x, y)] <= depth[cell] + 1) continue;
                depth[_grid.Index(x, y)] = depth[cell] + 1;
                queue.Enqueue(_grid.Index(x, y));
            }
        return depth;
    }

    /// <summary>0 to 1: how much the hills outside may rise there without closing the way to the river.</summary>
    private float AwayFromRiver(int x, int y)
    {
        var sideways = x < 0 || x > _grid.Width;
        for (var away = 0; away < Valley; away++)
            foreach (var by in new[] { -away - 1, away })
                if (WaterView.At(_grid, sideways ? x : x + by, sideways ? y + by : y) == WaterKind.River) return Mathf.SmoothStep(0, Valley, away);
        return 1;
    }

    /// <summary>Flat where it is played, low mountains where there is rock, sunk where there is water, and gentle hills around it all.</summary>
    private ArrayMesh BuildMesh()
    {
        var hills = new FastNoiseLite { Seed = 7, Frequency = 0.035f };
        var crags = new FastNoiseLite { Seed = 11, Frequency = 0.16f };
        var depth = RockDepth();
        int across = _grid.Width + 2 * Margin, down = _grid.Height + 2 * Margin;
        var vertices = new List<Vector3>(across * down * 6);
        var corners = new Vector3[across + 1, down + 1];
        for (var x = 0; x <= across; x++)
            for (var y = 0; y <= down; y++)
            {
                float cx = x - Margin, cy = y - Margin;
                var outside = Math.Max(Math.Max(-cx, cx - _grid.Width), Math.Max(-cy, cy - _grid.Height));
                var height = outside <= 0 ? 0 : Mathf.SmoothStep(0, 14, outside) * (2.2f + 5.5f * (hills.GetNoise2D(cx, cy) + 0.25f)) + outside * 0.05f;
                if (outside > 0) height *= AwayFromRiver(x - Margin, y - Margin);
                if (WaterView.IsDeep(_grid, x - Margin, y - Margin)) height = WaterView.At(_grid, x - Margin, y - Margin) == WaterKind.River ? -RiverDepth : -SwampDepth;
                // A corner rises only if its four cells are rock, so the walkable ground stays flat.
                if (x > Margin && y > Margin && x < Margin + _grid.Width && y < Margin + _grid.Height)
                {
                    int gx = x - Margin, gy = y - Margin;
                    var inside = Math.Min(Math.Min(depth[_grid.Index(gx, gy)], depth[_grid.Index(gx - 1, gy)]), Math.Min(depth[_grid.Index(gx, gy - 1)], depth[_grid.Index(gx - 1, gy - 1)]));
                    if (inside > 0) height = Math.Min(RockTop, 0.6f + inside * RockSlope) * (0.95f + 0.45f * crags.GetNoise2D(gx, gy));
                }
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
