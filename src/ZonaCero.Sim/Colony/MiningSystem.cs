using ZonaCero.Sim.Config;
using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>
/// Any mountain can be mined. A miners' post built at its foot chooses where the entrance goes, its miners open it, and from
/// then on they take the ore out one unit after another.
/// </summary>
public static class MiningSystem
{
    /// <summary>Direction in which the mouth of a mine looks with each quarter turn.</summary>
    private static readonly (int Dx, int Dy)[] Mouths = [(0, 1), (-1, 0), (0, -1), (1, 0)];

    /// <summary>Whole units of ore on their back.</summary>
    public static int Carried(Colonist c) => (int)Math.Floor(c.Load + 1e-9);

    /// <summary>0 to 1, of the unit that they are digging out. It waits for them if they have to leave.</summary>
    public static double Progress(Colonist c) => Math.Max(0, c.Load - Carried(c));

    /// <summary>The post from where a mine is worked, finished or not.</summary>
    public static Building? PostOf(GameState state, Building mine) => state.Buildings.Find(b => b.Def.MinerPost && b.MineId == mine.Id);

    /// <summary>The mine that a post is for.</summary>
    public static Building? MineOf(GameState state, Building post) => post.MineId < 0 ? null : state.BuildingById(post.MineId);

    /// <summary>Where the entrance of a post built there would be. <paramref name="Left"/> is a mine that somebody abandoned.</summary>
    public readonly record struct Entrance(int X, int Y, int Turn, Building? Left);

    /// <summary>
    /// The entrance closest to a post: a mine left without one or, if there is none, a stretch of mountain that can be reached
    /// on foot and is not too close to another mine.
    /// </summary>
    public static Refusal FindEntrance(GameState state, int x, int y, int width, int height, out Entrance entrance)
    {
        entrance = default;
        var (grid, config) = (state.Grid, state.Config.Balance.Mining);
        var mines = state.Buildings.Where(b => b.Def.Mine).ToList();
        foreach (var mine in mines.Where(m => CableSystem.Gap(x, y, width, height, m) <= config.PostReach && PostOf(state, m) is null).OrderBy(m => CableSystem.Gap(x, y, width, height, m)).Take(1))
        {
            entrance = new Entrance(mine.X, mine.Y, mine.Turn, mine);
            return Refusal.None;
        }

        var def = state.Config.Mine;
        var refusal = Refusal.NoMountainNear;
        var best = double.MaxValue;
        var reach = (int)config.PostReach;
        for (var ey = Math.Max(0, y - reach - def.Height); ey <= Math.Min(grid.Height - def.Height, y + height + reach); ey++)
            for (var ex = Math.Max(0, x - reach - def.Width); ex <= Math.Min(grid.Width - def.Width, x + width + reach); ex++)
            {
                var gap = CableSystem.Gap(x, y, width, height, ex, ey, def.Width, def.Height);
                if (gap > config.PostReach || gap >= best || !IsSolid(state, def, ex, ey)) continue;
                for (var turn = 0; turn < Mouths.Length; turn++)
                {
                    var open = OpenAhead(grid, def, ex, ey, turn);
                    if (open == 0) continue;
                    // As close as possible, with the way out clear and looking at the post.
                    var (dx, dy) = (x + width / 2.0 - ex - def.Width / 2.0, y + height / 2.0 - ey - def.Height / 2.0);
                    var facing = (dx * Mouths[turn].Dx + dy * Mouths[turn].Dy) / Math.Max(1, Math.Sqrt(dx * dx + dy * dy));
                    var score = gap + (def.Width - open) + (1 - facing) * 2;
                    if (score >= best) continue;
                    if (mines.Any(m => CableSystem.Gap(ex, ey, def.Width, def.Height, m) < config.EntranceGap))
                    {
                        refusal = Refusal.MineTooClose;
                        break;
                    }
                    best = score;
                    entrance = new Entrance(ex, ey, turn, null);
                }
            }
        return best < double.MaxValue ? Refusal.None : refusal;
    }

    /// <summary>Nothing but mountain, and nobody has begun another mine in it.</summary>
    private static bool IsSolid(GameState state, BuildingDef def, int x, int y)
    {
        for (var cy = y; cy < y + def.Height; cy++)
            for (var cx = x; cx < x + def.Width; cx++)
                if (state.Grid.Index(cx, cy) is var cell && (!state.Grid.Rock[cell] || state.Grid.BuildingAt[cell] >= 0)) return false;
        return true;
    }

    /// <summary>Open cells in front of the mouth. None if the one in the middle is not: nobody could go in.</summary>
    private static int OpenAhead(WorldGrid grid, BuildingDef def, int x, int y, int turn)
    {
        var (dx, dy) = Mouths[turn];
        int mx = x + def.Width / 2 + dx * (def.Width / 2 + 1), my = y + def.Height / 2 + dy * (def.Height / 2 + 1);
        if (!IsOpen(mx, my)) return 0;
        return 1 + (IsOpen(mx + dy, my + dx) ? 1 : 0) + (IsOpen(mx - dy, my - dx) ? 1 : 0);

        bool IsOpen(int cx, int cy) => grid.Contains(cx, cy) && !grid.Rock[grid.Index(cx, cy)];
    }

    /// <summary>The mountain opens where a finished post is going to have its mine, so that the miners can walk in.</summary>
    public static void OpenEntrances(GameState state)
    {
        var grid = state.Grid;
        var changed = false;
        foreach (var post in state.Buildings)
        {
            if (!post.Def.MinerPost || !post.Completed || MineOf(state, post) is not { } mine || !IsClosed(state, mine)) continue;
            for (var y = mine.Y; y < mine.Y + mine.Height; y++)
                for (var x = mine.X; x < mine.X + mine.Width; x++)
                {
                    var cell = grid.Index(x, y);
                    grid.Rock[cell] = false;
                    // Inside the mountain nothing got dirty, and there is nothing to earn by cleaning it.
                    (grid.Ground[cell], grid.Dust[cell], grid.Measured[cell], grid.Salvaged[cell]) = (0, 0, true, true);
                    TerrainSystem.UpdateReclaimed(state, cell);
                }
            changed = true;
        }
        if (changed) grid.Recount();
    }

    /// <summary>Its entrance has been chosen, but it is still solid rock.</summary>
    public static bool IsClosed(GameState state, Building mine) => state.Grid.Rock[state.Grid.Index((int)mine.CenterX, (int)mine.CenterY)];

    public static bool CanBeWorked(GameState state, Building mine) =>
        mine.Def.Mine && mine.Completed && mine.Enabled && state.Economy.Capacity(ResourceType.Ore) > 0 && state.Economy.Fill(ResourceType.Ore) < 0.98
        && PostOf(state, mine) is { Completed: true };

    /// <summary>The entrance can be opened: its post is ready.</summary>
    public static bool CanBeOpened(GameState state, Building mine) => mine is { Def.Mine: true, Completed: false } && PostOf(state, mine) is { Completed: true };

    /// <summary>There are miners and somewhere to use the ore, but no post from where to start.</summary>
    public static bool NeedsPost(GameState state) =>
        state.Colonists.Any(c => c.Role == Role.Miner) && !state.Buildings.Any(b => b.Def.MinerPost)
        && state.Buildings.Any(b => b.Completed && b.Stations.Any(s => s.Consumes.ContainsKey(ResourceType.Ore)));
}
