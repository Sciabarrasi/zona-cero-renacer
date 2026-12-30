using Godot;

namespace ZonaCero.Game.World;

/// <summary>Orbiting camera over a point of the ground: pan, rotate and zoom.</summary>
public sealed partial class CameraRig : Node3D
{
    private const float MinDistance = 9, MaxDistance = 130, KeyRotation = 1.9f;

    private readonly Camera3D _camera = new() { Fov = 45, Near = 0.3f, Far = 700 };
    private Vector3 _target;
    private Vector2 _limits;
    private float _distance = 34, _targetDistance = 34, _yaw = 0.6f, _targetYaw = 0.6f;

    /// <summary>True since the right button has been dragged enough to be a rotation and not a click.</summary>
    public bool IsRotating { get; private set; }

    public Camera3D Camera => _camera;

    public void Setup(Vector3 target, Vector2 limits)
    {
        _target = Position = target;
        _limits = limits;
        AddChild(_camera);
        _camera.MakeCurrent();
        Place();
    }

    public void LookAtPoint(Vector3 point, float distance, float yaw)
    {
        _target = Position = point;
        _distance = _targetDistance = distance;
        _yaw = _targetYaw = yaw;
        Place();
    }

    /// <summary>Goes there smoothly.</summary>
    public void Focus(Vector3 point, float distance) => (_target, _targetDistance) = (point, Mathf.Clamp(distance, MinDistance, MaxDistance));

    /// <summary>Lets go of the camera so that a cinematic can move it, or takes it back.</summary>
    public void SetActive(bool active)
    {
        SetProcess(active);
        SetProcessUnhandledInput(active);
        if (active) Place();
    }

    /// <summary>Where the camera is and where it looks when nobody else moves it.</summary>
    public (Vector3 From, Vector3 At) RestPose => (Position + Offset(), Position);

    public override void _Process(double delta)
    {
        var time = (float)delta;
        var move = Input.GetVector(InputActions.CameraLeft, InputActions.CameraRight, InputActions.CameraForward, InputActions.CameraBack);
        Pan(move * time * (6 + _distance * 0.85f));
        _targetYaw += Input.GetAxis(InputActions.RotateLeft, InputActions.RotateRight) * KeyRotation * time;

        var blend = 1 - Mathf.Exp(-time * 12);
        Position = Position.Lerp(_target, blend);
        _distance = Mathf.Lerp(_distance, _targetDistance, blend);
        _yaw = Mathf.Lerp(_yaw, _targetYaw, blend);
        Place();
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        switch (@event)
        {
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }:
                Zoom(0.88f);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }:
                Zoom(1 / 0.88f);
                break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Right }:
                IsRotating = false;
                break;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Right) != 0:
                if (motion.Relative.Length() > 1.5f) IsRotating = true;
                if (IsRotating) _targetYaw -= motion.Relative.X * 0.006f;
                break;
            case InputEventMouseMotion motion when (motion.ButtonMask & MouseButtonMask.Middle) != 0:
                Pan(-motion.Relative * _distance * 0.0016f);
                break;
        }
    }

    private void Zoom(float factor) => _targetDistance = Mathf.Clamp(_targetDistance * factor, MinDistance, MaxDistance);

    private void Pan(Vector2 amount)
    {
        var moved = new Vector3(amount.X, 0, amount.Y).Rotated(Vector3.Up, _yaw);
        _target.X = Mathf.Clamp(_target.X + moved.X, 0, _limits.X);
        _target.Z = Mathf.Clamp(_target.Z + moved.Z, 0, _limits.Y);
    }

    private void Place() => _camera.LookAtFromPosition(Position + Offset(), Position, Vector3.Up);

    private Vector3 Offset()
    {
        // From close by it looks more to the front; from afar, more like a map.
        var pitch = Mathf.DegToRad(Mathf.Lerp(33, 62, Mathf.InverseLerp(MinDistance, MaxDistance, _distance)));
        return new Vector3(0, Mathf.Sin(pitch), Mathf.Cos(pitch)).Rotated(Vector3.Up, _yaw) * _distance;
    }
}
