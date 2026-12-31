using Godot;
using ZonaCero.Game.World;
using ZonaCero.Sim.Colony;

namespace ZonaCero.Game.Ui;

/// <summary>
/// What is drawn over the mines: how far their entrance is from being open, then a bar for each miner inside, which fills up
/// with every unit of ore, and, while a miners' post is being placed, where its entrance would be.
/// </summary>
public sealed partial class MineMarks : Control
{
    private const float Width = 78, RowHeight = 11, Gap = 3, Pad = 5, IconSize = 18;

    private GameSession _session = null!;
    private StyleBoxFlat _box = null!;
    private Texture2D _pick = null!;

    /// <summary>How many bars there were on the screen the last time.</summary>
    public int Shown { get; private set; }

    public void Setup(GameSession session)
    {
        _session = session;
        MouseFilter = MouseFilterEnum.Ignore;
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _box = ThemeFactory.Box(ThemeFactory.Raised with { A = 0.88f }, 6, ThemeFactory.Line, 1, 0, 0);
        _pick = Make.Icon("pick");
    }

    public override void _Process(double delta) => QueueRedraw();

    public override void _Draw()
    {
        Shown = 0;
        var state = _session.Sim.State;
        var camera = _session.CameraRig.Camera;
        var placing = _session.Tools is { Current: Tool.Build, Blueprint.MinerPost: true };
        foreach (var mine in state.Buildings.Where(b => b.Def.Mine && !MiningSystem.IsClosed(state, b)))
        {
            var top = BuildingsView.Center(mine) + Vector3.Up * 5.4f;
            if (camera.IsPositionBehind(top)) continue;
            if (placing && MiningSystem.PostOf(state, mine) is null) DrawReach(mine, camera);
            var bars = mine.Status == BuildingStatus.OpeningMine ? [(float)mine.BuildProgress]
                : state.Colonists.Where(c => c is { Job: JobType.Mine, Arrived: true } && c.Target == mine.Id).Select(c => (float)MiningSystem.Progress(c)).ToList();
            if (bars.Count == 0) continue;

            var scale = Mathf.Clamp(46 / camera.GlobalPosition.DistanceTo(top), 0.6f, 1.15f);
            var size = new Vector2(Width + IconSize + 3 * Pad, Mathf.Max(IconSize, bars.Count * (RowHeight + Gap) - Gap) + 2 * Pad);
            DrawSetTransform(camera.UnprojectPosition(top) - new Vector2(size.X / 2, size.Y) * scale, 0, Vector2.One * scale);
            DrawStyleBox(_box, new Rect2(Vector2.Zero, size));
            DrawTextureRect(_pick, new Rect2(Pad, (size.Y - IconSize) / 2, IconSize, IconSize), false, ThemeFactory.Warm);
            var y = (size.Y - bars.Count * (RowHeight + Gap) + Gap) / 2;
            foreach (var progress in bars)
            {
                var bar = new Rect2(IconSize + 2 * Pad, y, Width, RowHeight);
                DrawRect(bar, new Color("1a211f"));
                DrawRect(bar with { Size = new Vector2(Width * progress, RowHeight) }, mine.Completed ? ThemeFactory.Accent : ThemeFactory.Warm);
                DrawRect(bar, ThemeFactory.Line, false, 1);
                y += RowHeight + Gap;
                Shown++;
            }
        }
        DrawSetTransform(Vector2.Zero, 0, Vector2.One);
        if (placing) DrawEntrance(state, camera);
    }

    /// <summary>The stretch of mountain that the post under the mouse would open.</summary>
    private void DrawEntrance(Sim.GameState state, Camera3D camera)
    {
        if (_session.Tools.BuildPlace is not { } place) return;
        if (MiningSystem.FindEntrance(state, place.Position.X, place.Position.Y, place.Size.X, place.Size.Y, out var entrance) != Sim.Refusal.None || entrance.Left is not null) return;
        var side = state.Config.Mine.Width;
        var center = Space.ToWorld(entrance.X + (side - 1) / 2.0, entrance.Y + (side - 1) / 2.0) + Vector3.Up * 1.5f;
        DrawArea(center, side / 2f * Space.Cell, camera, 0.35f, 1);
    }

    /// <summary>The strip of ground around a mine where its post can be.</summary>
    private void DrawReach(Building mine, Camera3D camera)
    {
        DrawArea(BuildingsView.Center(mine), (float)(mine.Width / 2.0 + _session.Sim.State.Config.Balance.Mining.PostReach) * Space.Cell, camera, 0.1f, 5);
    }

    private void DrawArea(Vector3 center, float half, Camera3D camera, float fill, float iconHeight)
    {
        var corners = new[] { new Vector3(-half, 0, -half), new Vector3(half, 0, -half), new Vector3(half, 0, half), new Vector3(-half, 0, half) }.Select(c => center + c).ToArray();
        if (corners.Any(camera.IsPositionBehind)) return;
        var line = corners.Append(corners[0]).Select(camera.UnprojectPosition).ToArray();
        DrawColoredPolygon(line[..4], ThemeFactory.Accent with { A = fill });
        DrawPolyline(line, ThemeFactory.Accent with { A = 0.9f }, 2, true);
        DrawTextureRect(_pick, new Rect2(camera.UnprojectPosition(center + Vector3.Up * iconHeight) - Vector2.One * 14, Vector2.One * 28), false, ThemeFactory.Accent);
    }
}
