using Godot;

namespace ZonaCero.Game.World;

/// <summary>Builds simple faceted meshes with a colour per face. One surface for solid parts and another for lights.</summary>
public sealed class LowPoly
{
    private static StandardMaterial3D? _solid, _lightOn, _lightOff;

    private readonly Surface _solidFaces = new(), _lightFaces = new();
    private Transform3D _transform = Transform3D.Identity;

    public static StandardMaterial3D SolidMaterial => _solid ??= new StandardMaterial3D
    {
        VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.85f,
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

    /// <summary>Half sphere resting on <paramref name="y"/>.</summary>
    public LowPoly Dome(float x, float y, float z, float radius, string color, int sides = 10, int rings = 3, bool light = false)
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
            Prism(ring, y + radius * Mathf.Sin(a), radius * (Mathf.Sin(b) - Mathf.Sin(a)), Mathf.Cos(b) / Mathf.Cos(a), color, light);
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
        if (topScale > 0.01f) Face(inside, color, light, top);
    }

    /// <summary>Flat convex face, turned so that it looks away from <paramref name="inside"/>.</summary>
    private void Face(Vector3 inside, string color, bool light, params Vector3[] corners)
    {
        var surface = light ? _lightFaces : _solidFaces;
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
