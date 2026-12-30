using Godot;
using ZonaCero.Sim;
using ZonaCero.Sim.Colony;
using ZonaCero.Sim.Config;

namespace ZonaCero.Game.World;

/// <summary>During the tutorial, stakes and tape around the place for the first buildings.</summary>
public sealed partial class SiteView : Node3D
{
    private readonly StandardMaterial3D _tape = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };
    private GameState _state = null!;
    private double _time;

    /// <summary>Middle of the site, for the camera.</summary>
    public static Vector3 Center(SectorDef sector) =>
        Space.ToWorld(sector.StartX + sector.Site.Dx + (sector.Site.Width - 1) / 2.0, sector.StartY + sector.Site.Dy + (sector.Site.Height - 1) / 2.0);

    public void Setup(GameState state)
    {
        _state = state;
        SetProcess(state.Tutorial);
        Visible = false;
        if (!state.Tutorial) return;
        var site = state.Sector.Site;
        var (width, depth) = (site.Width * Space.Cell, site.Height * Space.Cell);
        Position = Center(state.Sector);
        foreach (var side in new[] { -1, 1 })
        {
            Tape(new Vector3(width, 0.16f, 0.1f), new Vector3(0, 0.85f, side * depth / 2));
            Tape(new Vector3(0.1f, 0.16f, depth), new Vector3(side * width / 2, 0.85f, 0));
        }
        var stake = new LowPoly().Box(0, 0, 0, 0.16f, 1.15f, 0.16f, "d8d2c0").Box(0, 1.15f, 0, 0.2f, 0.12f, 0.2f, "ffc766").Build();
        for (var i = 0; i <= 4; i++)
            foreach (var side in new[] { -1, 1 })
            {
                AddChild(new MeshInstance3D { Mesh = stake, Position = new Vector3((i / 4f - 0.5f) * width, 0, side * depth / 2) });
                if (i is > 0 and < 4) AddChild(new MeshInstance3D { Mesh = stake, Position = new Vector3(side * width / 2, 0, (i / 4f - 0.5f) * depth) });
            }

        void Tape(Vector3 size, Vector3 at) => AddChild(new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = _tape, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
    }

    public override void _Process(double delta)
    {
        // Nobody has staked it out until they have landed, and once the ground is ready it is no longer needed.
        Visible = _state.Tutorial && !_state.IntroPending && !(_state.CompletedObjectives.Contains("measure_site") && _state.CompletedObjectives.Contains("clean_site"));
        _time += delta;
        _tape.AlbedoColor = new Color(1, 0.8f, 0.32f, 0.72f + 0.25f * Mathf.Sin((float)_time * 2.6f));
    }
}
