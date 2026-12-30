using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>Draws the group of looters: dark hoods and backpacks, walking in a loose line, with a warning above them.</summary>
public sealed partial class RaidView : Node3D
{
    private GameState _state = null!;
    private MultiMesh _people = null!;
    private Sprite3D _icon = null!;
    private Vector3 _position;
    private float _yaw, _step;
    private bool _shown;

    public void Setup(GameState state)
    {
        _state = state;
        const string cloth = "4a4540", dark = "2e2b29";
        _people = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, InstanceCount = (int)state.Config.Balance.Raids.MaxSize, VisibleInstanceCount = 0,
            Mesh = new LowPoly()
                .Box(-0.13f, 0, 0, 0.17f, 0.55f, 0.2f, dark).Box(0.13f, 0, 0, 0.17f, 0.55f, 0.2f, dark).Box(0, 0.42f, 0, 0.56f, 0.72f, 0.36f, cloth)
                .Box(-0.34f, 0.55f, 0, 0.14f, 0.55f, 0.18f, cloth).Box(0.34f, 0.55f, 0, 0.14f, 0.55f, 0.18f, cloth)
                .Cylinder(0, 1.12f, 0, 0.27f, 0.46f, dark, 6, 0.5f).Box(0, 1.2f, 0.17f, 0.24f, 0.13f, 0.1f, "b9a58a").Box(0, 0.55f, -0.32f, 0.46f, 0.62f, 0.3f, "7a5b3c").Build(),
        };
        AddChild(new MultiMeshInstance3D { Multimesh = _people });
        _icon = new Sprite3D
        {
            Texture = Ui.Make.Icon("raid"), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = 0.0005f, FixedSize = true, NoDepthTest = true,
            Modulate = new Color("ff6a58"), RenderPriority = 5, Visible = false,
        };
        AddChild(_icon);
    }

    public override void _Process(double delta)
    {
        var raid = _state.Raid;
        if (!raid.Active || raid.Path.Count == 0)
        {
            _people.VisibleInstanceCount = 0;
            _icon.Visible = _shown = false;
            return;
        }
        var (x, y) = RaidSystem.Position(_state);
        var target = Space.ToWorld(x, y);
        if (!_shown) _position = target;
        _shown = true;
        var before = _position;
        _position = _position.Lerp(target, 1 - Mathf.Exp(-(float)delta * 10));
        var moved = _position - before;
        if (moved.LengthSquared() > 1e-6f)
        {
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(moved.X, moved.Z), 1 - Mathf.Exp(-(float)delta * 6));
            _step += moved.Length() * 3;
        }
        var count = Math.Min(raid.Size, _people.InstanceCount);
        for (var i = 0; i < count; i++)
        {
            var place = new Vector3((i % 2 - 0.5f) * 1.1f + Space.Hash(i, 3) * 0.4f, 0, -(i / 2) * 1.2f - i % 2 * 0.5f).Rotated(Vector3.Up, _yaw);
            place.Y = Mathf.Abs(Mathf.Sin(_step + i)) * 0.09f;
            _people.SetInstanceTransform(i, new Transform3D(Basis.FromEuler(new Vector3(0, _yaw, Mathf.Sin(_step + i) * 0.07f)).Scaled(Vector3.One * 1.05f), _position + place));
        }
        _people.VisibleInstanceCount = count;
        _icon.Visible = !raid.Leaving;
        _icon.Position = _position + Vector3.Up * 3.4f;
    }
}
