using Godot;
using ZonaCero.Game.World;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.Ui;

/// <summary>How far energy and water arrive whole: drawn while a distribution station is placed or selected, or while placing something too far away.</summary>
public sealed partial class NetworkMarks : Control
{
    private const int Sides = 96;
    private GameSession _session = null!;

    public void Setup(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        var state = _session.Sim.State;
        var tools = _session.Tools;
        if (tools is { Current: Tool.Build, Blueprint: { } def } && tools.BuildPlace is { } place && UsesNetwork(def))
        {
            double x = place.Position.X + (place.Size.X - 1) / 2.0, y = place.Position.Y + (place.Size.Y - 1) / 2.0;
            var nodes = DistributionSystem.Nodes(state);
            if (!def.Distribution && DistributionSystem.ServiceAt(state, nodes, x, y) > 0.995) return;
            foreach (var node in nodes) Circle(node.X, node.Y, node.Reach, ThemeFactory.Accent with { A = 0.55f }, 2);
            if (def.Distribution) Circle(x, y, state.Config.Balance.Distribution.StationReach, ThemeFactory.Warm, 3);
        }
        else if (tools.Current == Tool.Select && _session.Selection is { Kind: SelectionKind.Building } selection && state.BuildingById(selection.Id) is { Def.Distribution: true } station)
            Circle(station.CenterX, station.CenterY, state.Config.Balance.Distribution.StationReach, ThemeFactory.Accent, 2);
    }

    /// <summary>Whether it is worth telling how much energy and water would reach it.</summary>
    public static bool UsesNetwork(BuildingDef def) => def.Distribution || def.Interior
        || def.Produces.Keys.Concat(def.Consumes.Keys).Any(type => type is Sim.ResourceType.Energy or Sim.ResourceType.Water or Sim.ResourceType.RawWater);

    private void Circle(double x, double y, double reach, Color color, float width)
    {
        var camera = _session.CameraRig.Camera;
        Vector2? last = null;
        for (var i = 0; i <= Sides; i++)
        {
            var angle = Mathf.Tau * i / Sides;
            var point = Space.ToWorld(x + Math.Cos(angle) * reach, y + Math.Sin(angle) * reach) + Vector3.Up * 0.2f;
            Vector2? at = camera.IsPositionBehind(point) ? null : camera.UnprojectPosition(point);
            if (last is { } from && at is { } to) DrawLine(from, to, color, width, true);
            last = at;
        }
    }
}
