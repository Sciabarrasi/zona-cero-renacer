using Godot;

namespace ZonaCero.Game.World;

/// <summary>What someone holds or carries.</summary>
public enum Prop { None, Hammer, Torch, Wrench, Shovel, Lance, Tank, Brush, Probe, Meter, WateringCan, Flask, Dropper, Kit, Spoon, Bowl, Radio, Rifle, SlungRifle, Crate, Container, FullContainer }

/// <summary>How a body is placed: angles in radians, everything at zero is standing with the arms down.</summary>
public struct Posture
{
    /// <summary>Of the hips, in their own axes: up and down, mostly.</summary>
    public Vector3 Shift;
    /// <summary>Torso: forwards, around, and sideways.</summary>
    public float Lean, Turn, Tilt;
    /// <summary>Head: down and around.</summary>
    public float Nod, Look;
    /// <summary>Arms: how far they are raised forwards (π/2 = straight ahead) and, once raised, how much they point inwards.</summary>
    public float RightArm, RightIn, LeftArm, LeftIn;
    public float RightLeg, LeftLeg;
    /// <summary>Of what the right hand holds, around the wrist.</summary>
    public float Grip;

    public static Posture Lerp(in Posture a, in Posture b, float t) => new()
    {
        Shift = a.Shift.Lerp(b.Shift, t), Lean = Mathf.Lerp(a.Lean, b.Lean, t), Turn = Mathf.Lerp(a.Turn, b.Turn, t), Tilt = Mathf.Lerp(a.Tilt, b.Tilt, t),
        Nod = Mathf.Lerp(a.Nod, b.Nod, t), Look = Mathf.Lerp(a.Look, b.Look, t), RightArm = Mathf.Lerp(a.RightArm, b.RightArm, t), RightIn = Mathf.Lerp(a.RightIn, b.RightIn, t),
        LeftArm = Mathf.Lerp(a.LeftArm, b.LeftArm, t), LeftIn = Mathf.Lerp(a.LeftIn, b.LeftIn, t), RightLeg = Mathf.Lerp(a.RightLeg, b.RightLeg, t),
        LeftLeg = Mathf.Lerp(a.LeftLeg, b.LeftLeg, t), Grip = Mathf.Lerp(a.Grip, b.Grip, t),
    };
}

/// <summary>
/// Draws people made of parts that move: head, torso, arms and legs, with their tools and the small particles of their
/// work. Everyone shares the same few meshes, so a crowd costs one draw call per kind of part.
/// </summary>
public sealed partial class Figures : Node3D
{
    private const float Hip = 0.53f, Hand = 0.52f;

    private sealed class Batch(MultiMesh mesh, bool colored)
    {
        private int _count;

        public void Add(in Transform3D transform, Color color = default)
        {
            if (_count == mesh.InstanceCount) Grow();
            mesh.SetInstanceTransform(_count, transform);
            if (colored) mesh.SetInstanceColor(_count, color);
            _count++;
        }

        public void Flush()
        {
            mesh.VisibleInstanceCount = _count;
            _count = 0;
        }

        /// <summary>Changing the size empties it, so what was already there is put back.</summary>
        private void Grow()
        {
            var kept = Enumerable.Range(0, _count).Select(i => (mesh.GetInstanceTransform(i), colored ? mesh.GetInstanceColor(i) : default)).ToList();
            mesh.InstanceCount = Math.Max(16, _count * 2);
            for (var i = 0; i < kept.Count; i++)
            {
                mesh.SetInstanceTransform(i, kept[i].Item1);
                if (colored) mesh.SetInstanceColor(i, kept[i].Item2);
            }
        }
    }

    private Batch _torso = null!, _head = null!, _arm = null!, _leg = null!, _specks = null!, _rings = null!;
    private readonly Dictionary<Prop, Batch> _props = [];
    private readonly List<Batch> _all = [];

    public override void _Ready()
    {
        const string suit = "ffffff", sleeve = "e8e4d8", trousers = "c9c5b8", dark = "5b6160";
        _torso = Create(Solid().Box(0, -0.03f, 0, 0.52f, 0.62f, 0.32f, suit).Box(0, 0.09f, -0.22f, 0.34f, 0.42f, 0.14f, "6f7775").Box(0, 0.0f, 0, 0.54f, 0.08f, 0.34f, "8a8d87"));
        _head = Create(Solid().Box(0, 0, 0, 0.36f, 0.36f, 0.34f, suit).Box(0, 0.08f, 0.17f, 0.27f, 0.17f, 0.04f, "2f3f44").Box(0, -0.02f, 0.19f, 0.12f, 0.1f, 0.08f, dark));
        _arm = Create(Solid().Box(0, -0.46f, 0, 0.14f, 0.5f, 0.18f, sleeve).Box(0, -0.58f, 0, 0.15f, 0.13f, 0.17f, dark));
        _leg = Create(Solid().Box(0, -0.42f, 0, 0.17f, 0.46f, 0.2f, trousers).Box(0, -Hip, 0.03f, 0.18f, 0.12f, 0.28f, "6f6d64"));
        foreach (var (prop, shape) in PropShapes()) _props[prop] = Create(shape, colored: false);

        var speck = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
        _specks = Create(new BoxMesh { Size = Vector3.One, Material = speck }, true, shadows: false);
        _rings = Create(new TorusMesh { InnerRadius = 0.93f, OuterRadius = 1, Rings = 24, RingSegments = 3, Material = speck }, true, shadows: false);
    }

    private static LowPoly Solid() => new LowPoly().Closed();
    private Batch Create(LowPoly shape, bool colored = true) => Create(shape.Build(), colored);

    private Batch Create(Mesh mesh, bool colored, bool shadows = true)
    {
        var multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = colored, Mesh = mesh, InstanceCount = 32, VisibleInstanceCount = 0 };
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = multimesh, CastShadow = shadows ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
        });
        var batch = new Batch(multimesh, colored);
        _all.Add(batch);
        return batch;
    }

    /// <summary>
    /// Tools with the hand at the origin. −Y goes on along the arm, and +Z is forwards with the arm down and up with the
    /// arm raised. What goes on the chest or the back starts at the hips, like the torso.
    /// </summary>
    private static IEnumerable<(Prop, LowPoly)> PropShapes()
    {
        const string wood = "8a6a48", steel = "aeb6b5", dark = "3a4345", yellow = "e0b43f", orange = "d9803b", white = "ece9df", teal = "3f9c8c";
        static Vector3 V(float x, float y, float z) => new(x, y, z);
        yield return (Prop.Hammer, Solid().Beam(V(0, 0, -0.12f), V(0, 0, 0.42f), 0.055f, wood).Beam(V(0, 0.13f, 0.44f), V(0, -0.17f, 0.44f), 0.14f, steel));
        yield return (Prop.Torch, Solid().Beam(V(0, 0.05f, -0.06f), V(0, -0.2f, 0.02f), 0.08f, dark).Beam(V(0, -0.18f, 0.02f), V(0, -0.36f, -0.06f), 0.045f, orange).Beam(V(0, 0.02f, -0.06f), V(0.05f, 0.1f, -0.4f), 0.03f, dark));
        yield return (Prop.Wrench, Solid().Beam(V(0, 0, -0.08f), V(0, 0, 0.32f), 0.06f, steel).Beam(V(-0.07f, 0, 0.32f), V(-0.07f, 0, 0.45f), 0.055f, steel).Beam(V(0.07f, 0, 0.32f), V(0.07f, 0, 0.45f), 0.055f, steel).Beam(V(-0.1f, 0, 0.32f), V(0.1f, 0, 0.32f), 0.06f, steel));
        yield return (Prop.Shovel, Solid().Beam(V(0, 0.5f, 0), V(0, -0.45f, 0), 0.05f, wood).Beam(V(-0.1f, 0.5f, 0), V(0.1f, 0.5f, 0), 0.05f, wood).Beam(V(-0.07f, -0.45f, 0), V(-0.07f, -0.78f, 0.05f), 0.13f, steel).Beam(V(0.07f, -0.45f, 0), V(0.07f, -0.78f, 0.05f), 0.13f, steel));
        yield return (Prop.Lance, Solid().Beam(V(0, 0.22f, 0), V(0, -0.8f, 0), 0.05f, steel).Beam(V(0, 0.05f, 0), V(0, -0.08f, 0), 0.1f, dark).Beam(V(0, -0.8f, 0), V(0, -0.92f, 0), 0.11f, yellow));
        yield return (Prop.Tank, Solid().Cylinder(-0.12f, 0.02f, -0.38f, 0.13f, 0.56f, yellow, 7).Cylinder(0.14f, 0.02f, -0.38f, 0.13f, 0.56f, yellow, 7).Beam(V(-0.12f, 0.6f, -0.38f), V(0.14f, 0.6f, -0.38f), 0.06f, dark));
        yield return (Prop.Brush, Solid().Beam(V(0, 0, -0.16f), V(0, 0, 0.16f), 0.11f, wood).Beam(V(0, -0.09f, -0.15f), V(0, -0.09f, 0.15f), 0.1f, white));
        yield return (Prop.Probe, Solid().Beam(V(0, 0.2f, 0), V(0, -0.82f, 0), 0.045f, steel).Beam(V(0, 0.04f, 0), V(0, -0.1f, 0), 0.085f, dark).Beam(V(0, -0.8f, 0), V(0, -0.88f, 0), 0.26f, orange));
        yield return (Prop.Meter, Solid().Beam(V(0, -0.08f, -0.13f), V(0, -0.08f, 0.13f), 0.18f, orange).Beam(V(0, -0.08f, 0.13f), V(0, -0.08f, 0.15f), 0.14f, "bff0a8", light: true));
        yield return (Prop.WateringCan, Solid().At(V(0, -0.12f, 0), 0, 90).Cylinder(0, -0.16f, 0, 0.13f, 0.27f, teal, 7).Origin().Beam(V(0, -0.2f, -0.06f), V(0, -0.52f, 0.08f), 0.05f, teal).Beam(V(0, -0.5f, 0.07f), V(0, -0.56f, 0.1f), 0.12f, teal));
        yield return (Prop.Flask, Solid().At(V(0, -0.05f, 0), 0, 90).Cylinder(0, -0.02f, 0, 0.1f, 0.16f, "7fd0c0", 6, 0.45f).Cylinder(0, 0.14f, 0, 0.045f, 0.12f, white, 6));
        yield return (Prop.Dropper, Solid().Beam(V(0, 0.02f, 0), V(0, -0.2f, 0), 0.05f, white).Beam(V(0, -0.2f, 0), V(0, -0.3f, 0), 0.025f, steel).Beam(V(0, 0.09f, 0), V(0, 0.02f, 0), 0.07f, teal));
        yield return (Prop.Kit, Solid().Box(0, -0.32f, 0, 0.16f, 0.26f, 0.42f, white).Box(-0.085f, -0.22f, 0, 0.02f, 0.06f, 0.18f, teal).Box(-0.085f, -0.28f, 0, 0.02f, 0.18f, 0.06f, teal).Box(0.085f, -0.22f, 0, 0.02f, 0.06f, 0.18f, teal).Box(0.085f, -0.28f, 0, 0.02f, 0.18f, 0.06f, teal));
        yield return (Prop.Spoon, Solid().Beam(V(0, 0.03f, 0), V(0, -0.2f, 0), 0.03f, steel).Beam(V(0, -0.2f, 0), V(0, -0.27f, 0), 0.07f, steel));
        yield return (Prop.Bowl, Solid().At(V(0, -0.08f, 0.02f), 0, 90).Cylinder(0, 0, 0, 0.1f, 0.09f, steel, 7, 1.4f).Cylinder(0, 0.08f, 0, 0.11f, 0.02f, orange, 7));
        yield return (Prop.Radio, Solid().Beam(V(0, 0.02f, -0.05f), V(0, 0.02f, 0.16f), 0.11f, dark).Beam(V(0.03f, 0.02f, 0.16f), V(0.03f, 0.02f, 0.34f), 0.025f, steel));
        // Across the chest, and hanging on the back.
        yield return (Prop.Rifle, Solid().Beam(V(-0.34f, 0.02f, 0.3f), V(0.02f, 0.26f, 0.32f), 0.11f, wood).Beam(V(0.02f, 0.26f, 0.32f), V(0.42f, 0.54f, 0.32f), 0.07f, dark).Beam(V(-0.02f, 0.22f, 0.32f), V(0.05f, 0.08f, 0.32f), 0.06f, dark));
        yield return (Prop.SlungRifle, Solid().Beam(V(-0.26f, -0.06f, -0.33f), V(0.0f, 0.26f, -0.34f), 0.1f, wood).Beam(V(0.0f, 0.26f, -0.34f), V(0.3f, 0.68f, -0.34f), 0.06f, dark));
        // Shielded: on the back when empty, in the arms with its drum.
        yield return (Prop.Container, Solid().Cylinder(0, 0.0f, -0.4f, 0.21f, 0.52f, steel, 8).Cylinder(0, 0.08f, -0.4f, 0.23f, 0.07f, yellow, 8).Cylinder(0, 0.38f, -0.4f, 0.23f, 0.07f, yellow, 8));
        yield return (Prop.FullContainer, Solid().Cylinder(0, 0.0f, 0.44f, 0.25f, 0.5f, steel, 8).Cylinder(0, 0.08f, 0.44f, 0.27f, 0.08f, yellow, 8).Cylinder(0, 0.36f, 0.44f, 0.27f, 0.08f, yellow, 8).Cylinder(0, 0.5f, 0.44f, 0.17f, 0.06f, dark, 8));
        yield return (Prop.Crate, Solid().Box(0, 0.02f, 0.44f, 0.6f, 0.3f, 0.42f, wood).Box(0, 0.32f, 0.44f, 0.5f, 0.02f, 0.32f, dark)
            .Cylinder(-0.13f, 0.3f, 0.4f, 0.14f, 0.16f, "c9a06a", 5, 0.5f).Cylinder(0.12f, 0.3f, 0.5f, 0.15f, 0.13f, "e0bd84", 5, 0.5f).Cylinder(0.08f, 0.3f, 0.34f, 0.1f, 0.12f, "b58a58", 5, 0.5f));
    }

    /// <summary>Puts one person for this frame.</summary>
    /// <returns>Where the right hand is, with −Y along the arm.</returns>
    public Transform3D Add(in Transform3D root, in Posture p, Color color, Prop right = Prop.None, Prop left = Prop.None, Prop chest = Prop.None, Prop back = Prop.None)
    {
        var hips = root * new Transform3D(Basis.Identity, p.Shift + new Vector3(0, Hip, 0));
        _leg.Add(hips * new Transform3D(new Basis(Vector3.Right, -p.RightLeg), new Vector3(-0.13f, 0, 0)), color);
        _leg.Add(hips * new Transform3D(new Basis(Vector3.Right, -p.LeftLeg), new Vector3(0.13f, 0, 0)), color);
        var torso = hips * new Transform3D(Basis.FromEuler(new Vector3(p.Lean, p.Turn, p.Tilt)), Vector3.Zero);
        _torso.Add(torso, color);
        _head.Add(torso * new Transform3D(Basis.FromEuler(new Vector3(p.Nod, p.Look, 0)), new Vector3(0, 0.61f, 0)), color);
        // It looks at +Z, so its right is −X.
        var rightArm = torso * new Transform3D(new Basis(Vector3.Up, p.RightIn) * new Basis(Vector3.Right, -p.RightArm), new Vector3(-0.34f, 0.54f, 0));
        var leftArm = torso * new Transform3D(new Basis(Vector3.Up, -p.LeftIn) * new Basis(Vector3.Right, -p.LeftArm), new Vector3(0.34f, 0.54f, 0));
        _arm.Add(rightArm, color);
        _arm.Add(leftArm, color);
        var hand = rightArm * new Transform3D(new Basis(Vector3.Right, p.Grip), new Vector3(0, -Hand, 0));
        if (right != Prop.None) _props[right].Add(hand);
        if (left != Prop.None) _props[left].Add(leftArm * new Transform3D(Basis.Identity, new Vector3(0, -Hand, 0)));
        if (chest != Prop.None) _props[chest].Add(torso);
        if (back != Prop.None) _props[back].Add(torso);
        return hand;
    }

    public void Speck(Vector3 at, float size, Color color) => _specks.Add(new Transform3D(Basis.Identity.Scaled(Vector3.One * size), at), color);

    /// <summary>Flat ring on the ground.</summary>
    public void Ring(Vector3 at, float radius, Color color) => _rings.Add(new Transform3D(Basis.Identity.Scaled(new Vector3(radius, 0.3f, radius)), at), color);

    /// <summary>Everything added since the last call is what is seen.</summary>
    public void Flush()
    {
        foreach (var batch in _all) batch.Flush();
    }
}
