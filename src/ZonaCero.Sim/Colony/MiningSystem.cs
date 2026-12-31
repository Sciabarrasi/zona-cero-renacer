using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

/// <summary>Mines are worked from a miners' post built at their mouth, one unit of ore after another.</summary>
public static class MiningSystem
{
    /// <summary>Whole units of ore on their back.</summary>
    public static int Carried(Colonist c) => (int)Math.Floor(c.Load + 1e-9);

    /// <summary>0 to 1, of the unit that they are digging out. It waits for them if they have to leave.</summary>
    public static double Progress(Colonist c) => Math.Max(0, c.Load - Carried(c));

    /// <summary>The post from where a mine is worked, finished or not.</summary>
    public static Building? PostOf(GameState state, Building mine) =>
        state.Buildings.Find(b => b.Def.MinerPost && MineOf(state, b) == mine);

    /// <summary>The mine that a post is for: the closest one.</summary>
    public static Building? MineOf(GameState state, Building post) => MineNear(state, post.X, post.Y, post.Width, post.Height);

    public static Building? MineNear(GameState state, int x, int y, int width, int height)
    {
        Building? best = null;
        var bestGap = state.Config.Balance.Mining.PostReach + 0.01;
        foreach (var b in state.Buildings)
        {
            if (!b.Def.Mine || CableSystem.Gap(x, y, width, height, b) is var gap && gap >= bestGap) continue;
            (best, bestGap) = (b, gap);
        }
        return best;
    }

    /// <summary>Whether a post would be of any use there.</summary>
    public static Refusal CheckPost(GameState state, int x, int y, int width, int height)
    {
        // A mine that nobody has found is not given away.
        if (MineNear(state, x, y, width, height) is not { } mine || !state.IsExplored(mine)) return Refusal.NoMineNear;
        return PostOf(state, mine) is null ? Refusal.None : Refusal.MineHasPost;
    }

    public static bool CanBeWorked(GameState state, Building mine) =>
        mine.Def.Mine && mine.Enabled && state.IsExplored(mine) && state.Economy.Capacity(ResourceType.Ore) > 0 && state.Economy.Fill(ResourceType.Ore) < 0.98
        && PostOf(state, mine) is { Completed: true };

    /// <summary>There are mines and miners, but no post from where to start.</summary>
    public static bool NeedsPost(GameState state) =>
        state.Colonists.Any(c => c.Role == Role.Miner) && !state.Buildings.Any(b => b.Def.MinerPost) && state.Buildings.Any(b => b.Def.Mine && state.IsExplored(b));
}
