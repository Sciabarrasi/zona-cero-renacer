using Godot;

namespace ZonaCero.Game.World;

/// <summary>Builds simple faceted meshes with a colour per face. One surface for solid parts, another for glass and another for lights.</summary>
public sealed class LowPoly
{
    private static StandardMaterial3D? _solid, _glass, _lightOn, _lightOff;

    private readonly Surface _solidFaces = new(), _glassFaces = new(), _lightFaces = new();
    private bool _seeThrough, _closed;
    private Transform3D _transform = Transform3D.Identity;

    public static StandardMaterial3D SolidMaterial => _solid ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.85f,
    };

    public static StandardMaterial3D GlassMaterial => _glass ??= new StandardMaterial3D
    {
        AlbedoColor = new Color(0.72f, 0.92f, 0.9f, 0.26f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        Roughness = 0.08f, Metallic = 0.2f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    public static StandardMaterial3D LightOnMaterial => _lightOn ??= new StandardMaterial3D
    {
        AlbedoColor = new Color("ffd98a"), EmissionEnabled = true, Emission = new Color("ffc766"), EmissionEnergyMultiplier = 1.3f,
    };

    public static StandardMaterial3D LightOffMaterial => _lightOff ??= new StandardMaterial3D
    {
        AlbedoColor = new Color("3a4548"), Roughness = 0.3f,
    };

    /// <summary>Following shapes are placed relative to this transform.</summary>
    public LowPoly At(Vector3 position, float yawDegrees = 0, float pitchDegrees = 0, float rollDegrees = 0)
    {
        _transform = new Transform3D(Basis.FromEuler(new Vector3(
            Mathf.DegToRad(pitchDegrees), Mathf.DegToRad(yawDegrees), Mathf.DegToRad(rollDegrees))), position);
        return this;
    }

    /// <summary>The following shapes are transparent, or stop being so.</summary>
    public LowPoly Glass(bool on = true) { _seeThrough = on; return this; }

    /// <summary>The following solids have a bottom too. For what flies or hangs: on the ground nobody would see it.</summary>
    public LowPoly Closed() { _closed = true; return this; }

    /// <summary>Hollow round wall made of straight pieces.</summary>
    public LowPoly Ring(float radius, float y, float height, float thickness, int sides, string color, bool light = false)
    {
        var before = _transform;
        var length = 2 * radius * Mathf.Tan(Mathf.Pi / sides) + thickness * 0.3f;
        for (var i = 0; i < sides; i++)
        {
            _transform = before * new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.Tau * i / sides, 0)), Vector3.Zero);
            Box(0, y, radius, length, height, thickness, color, light);
        }
        _transform = before;
        return this;
    }

    /// <summary>Four straight walls around a room of the given outer size.</summary>
    public LowPoly Walls(float width, float depth, float y, float height, float thickness, string color, bool light = false)
    {
        float x = (width - thickness) / 2, z = (depth - thickness) / 2;
        return Box(0, y, -z, width, height, thickness, color, light).Box(0, y, z, width, height, thickness, color, light)
            .Box(-x, y, 0, thickness, height, depth - 2 * thickness, color, light).Box(x, y, 0, thickness, height, depth - 2 * thickness, color, light);
    }

    public LowPoly Origin() { _transform = Transform3D.Identity; return this; }

    /// <summary>Box resting on <paramref name="y"/>.</summary>
    public LowPoly Box(float x, float y, float z, float width, float height, float depth, string color, bool light = false)
    {
        float hx = width / 2, hz = depth / 2;
        Prism([new(x - hx, z - hz), new(x + hx, z - hz), new(x + hx, z + hz), new(x - hx, z + hz)], y, height, 1, color, light);
        return this;
    }

    /// <summary>Cylinder, cone or truncated cone, resting on <paramref name="y"/>.</summary>
    public LowPoly Cylinder(float x, float y, float z, float radius, float height, string color, int sides = 8, float topScale = 1, bool light = false)
    {
        var ring = new Vector2[sides];
        for (var i = 0; i < sides; i++)
        {
            var angle = Mathf.Tau * (i + 0.5f) / sides;
            ring[i] = new Vector2(x + Mathf.Cos(angle) * radius, z + Mathf.Sin(angle) * radius);
        }
        Prism(ring, y, height, topScale, color, light);
        return this;
    }

    /// <summary>Square bar between two points.</summary>
    public LowPoly Beam(Vector3 from, Vector3 to, float thickness, string color, bool light = false)
    {
        var before = _transform;
        _transform = before * Along(from, to, 1).ScaledLocal(new Vector3(1, 1 / Math.Max(0.001f, from.DistanceTo(to)), 1));
        Box(0, 0, 0, thickness, from.DistanceTo(to), thickness, color, light);
        _transform = before;
        return this;
    }

    /// <summary>Turns a mesh one metre tall into a bar between two points.</summary>
    public static Transform3D Along(Vector3 from, Vector3 to, float thickness)
    {
        var way = to - from;
        var length = Math.Max(0.001f, way.Length());
        var up = way / length;
        var side = (Mathf.Abs(up.Y) > 0.999f ? Vector3.Right : Vector3.Up.Cross(up)).Normalized();
        return new Transform3D(new Basis(side * thickness, way, side.Cross(up) * thickness), from);
    }

    /// <summary>Upright solid with any convex outline. Points are (X, Z).</summary>
    public LowPoly Slab(Vector2[] outline, float y, float height, string color, float topScale = 1)
    {
        Prism(outline, y, height, topScale, color, false);
        return this;
    }

    /// <summary>Sides between two outlines with the same number of points.</summary>
    public LowPoly Loft(Vector2[] low, float y, Vector2[] high, float top, string color)
    {
        var inside = new Vector3(0, (y + top) / 2, 0);
        for (var i = 0; i < low.Length; i++)
        {
            var next = (i + 1) % low.Length;
            Face(inside, color, false, new(low[i].X, y, low[i].Y), new(low[next].X, y, low[next].Y), new(high[next].X, top, high[next].Y), new(high[i].X, top, high[i].Y));
        }
        return this;
    }

    /// <summary>Half sphere resting on <paramref name="y"/>.</summary>
    public LowPoly Dome(float x, float y, float z, float radius, string color, int sides = 10, int rings = 3, bool light = false, float squash = 1)
    {
        for (var r = 0; r < rings; r++)
        {
            float a = Mathf.Pi / 2 * r / rings, b = Mathf.Pi / 2 * (r + 1) / rings;
            var ring = new Vector2[sides];
            for (var i = 0; i < sides; i++)
            {
                var angle = Mathf.Tau * i / sides;
                ring[i] = new Vector2(x + Mathf.Cos(angle) * radius * Mathf.Cos(a), z + Mathf.Sin(angle) * radius * Mathf.Cos(a));
            }
            Prism(ring, y + radius * squash * Mathf.Sin(a), radius * squash * (Mathf.Sin(b) - Mathf.Sin(a)), Mathf.Cos(b) / Mathf.Cos(a), color, light);
        }
        return this;
    }

    /// <summary>Triangular roof whose ridge runs along X.</summary>
    public LowPoly Roof(float x, float y, float z, float width, float height, float depth, string color)
    {
        float hx = width / 2, hz = depth / 2;
        Vector3 a = new(x - hx, y, z - hz), b = new(x + hx, y, z - hz), c = new(x + hx, y, z + hz), d = new(x - hx, y, z + hz),
            e = new(x - hx, y + height, z), f = new(x + hx, y + height, z), inside = new(x, y + height / 3, z);
        Face(inside, color, false, a, b, f, e);
        Face(inside, color, false, d, c, f, e);
        Face(inside, color, false, a, d, e);
        Face(inside, color, false, b, c, f);
        return this;
    }

    public ArrayMesh Build()
    {
        var mesh = new ArrayMesh();
        if (_solidFaces.AddTo(mesh)) mesh.SurfaceSetMaterial(0, SolidMaterial);
        if (_glassFaces.AddTo(mesh)) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, GlassMaterial);
        if (_lightFaces.AddTo(mesh)) mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, LightOffMaterial);
        return mesh;
    }

    private void Prism(Vector2[] ring, float y, float height, float topScale, string color, bool light)
    {
        var center = Vector2.Zero;
        foreach (var p in ring) center += p / ring.Length;
        var bottom = ring.Select(p => new Vector3(p.X, y, p.Y)).ToArray();
        var top = ring.Select(p => center + (p - center) * topScale).Select(p => new Vector3(p.X, y + height, p.Y)).ToArray();
        var inside = new Vector3(center.X, y + height / 2, center.Y);
        for (var i = 0; i < ring.Length; i++)
        {
            var next = (i + 1) % ring.Length;
            Face(inside, color, light, bottom[i], bottom[next], top[next], top[i]);
        }
        if (topScale > 0.01f && !(_seeThrough && topScale < 1)) Face(inside, color, light, top);
        if (_closed) Face(inside, color, light, bottom);
    }

    /// <summary>Flat convex face, turned so that it looks away from <paramref name="inside"/>.</summary>
    private void Face(Vector3 inside, string color, bool light, params Vector3[] corners)
    {
        var surface = light ? _lightFaces : _seeThrough ? _glassFaces : _solidFaces;
        var tone = new Color(color);
        for (var i = 1; i < corners.Length - 1; i++)
        {
            Vector3 a = corners[0], b = corners[i], c = corners[i + 1];
            var normal = (c - a).Cross(b - a);
            if (normal.LengthSquared() < 1e-9f) continue;
            if (normal.Dot((a + b + c) / 3 - inside) < 0) { (b, c) = (c, b); normal = -normal; }
            surface.Add(_transform * a, _transform * b, _transform * c, (_transform.Basis * normal).Normalized(), tone);
        }
    }

    private sealed class Surface
    {
        private readonly List<Vector3> _vertices = [], _normals = [];
        private readonly List<Color> _colors = [];

        public void Add(Vector3 a, Vector3 b, Vector3 c, Vector3 normal, Color color)
        {
            _vertices.AddRange([a, b, c]);
            for (var i = 0; i < 3; i++) { _normals.Add(normal); _colors.Add(color); }
        }

        public bool AddTo(ArrayMesh mesh)
        {
            if (_vertices.Count == 0) return false;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Mesh.ArrayType.Max);
            arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
            arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
            arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
            mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
            return true;
        }
    }
}
