using Godot;
using ZonaCero.Game.Ui;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.World;

/// <summary>A beacon on the roof of each security centre, with the colour of the alarm while there is one.</summary>
public sealed partial class AlarmView : Node3D
{
    private sealed record Beacon(Node3D Root, OmniLight3D Light);

    private readonly Dictionary<int, Beacon> _beacons = [];
    private readonly StandardMaterial3D _lamp = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded };
    private GameState _state = null!;
    private double _time;

    public void Setup(GameState state) => _state = state;

    public override void _Process(double delta)
    {
        Visible = _state.Alarm != AlarmLevel.None;
        if (!Visible) return;
        _time += delta;
        foreach (var gone in _beacons.Keys.Where(id => _state.BuildingById(id) is null).ToList())
        {
            _beacons[gone].Root.QueueFree();
            _beacons.Remove(gone);
        }
        var color = AlarmBar.ColorOf(_state.Alarm);
        // Slow enough not to be a flashing light.
        var glow = 0.55f + 0.45f * Mathf.Sin((float)_time * 3.2f);
        _lamp.AlbedoColor = color.Lerp(Colors.White, 0.35f * glow);
        foreach (var b in _state.Buildings)
        {
            if (!b.Def.Alarm || !b.Completed) continue;
            if (!_beacons.TryGetValue(b.Id, out var beacon)) _beacons[b.Id] = beacon = Create(b);
            beacon.Light.LightColor = color;
            beacon.Light.LightEnergy = 1 + 4 * glow;
        }
    }

    private Beacon Create(Building b)
    {
        var root = new Node3D { Position = BuildingsView.Center(b) + Vector3.Up * 4.3f };
        root.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.34f, Height = 0.68f, RadialSegments = 10, Rings = 5 }, MaterialOverride = _lamp });
        root.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.42f, Height = 0.5f, RadialSegments = 10 }, Position = Vector3.Down * 0.45f,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("4b5457") },
        });
        var light = new OmniLight3D { OmniRange = 22, Position = Vector3.Up * 1.6f };
        root.AddChild(light);
        AddChild(root);
        return new Beacon(root, light);
    }
}
