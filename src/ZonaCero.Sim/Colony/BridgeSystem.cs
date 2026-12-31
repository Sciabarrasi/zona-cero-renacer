using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>
/// A bridge is placed by pointing at the water: it goes from one bank to the other by itself, and is as long as it has to be.
/// </summary>
public static class BridgeSystem
{
    /// <summary>Cells that a bridge takes up. <paramref name="AlongX"/> = it crosses from west to east.</summary>
    public readonly record struct Span(int X, int Y, int Width, int Height)
    {
        public bool AlongX { get; init; }
        public int Length => AlongX ? Width : Height;
    }

    /// <summary>The bridge that would go over a cell of water: the shortest one or, turned, the one that crosses the other way.</summary>
    public static Refusal Find(GameState state, int x, int y, int turn, out Span span)
    {
        span = new Span(x, y, 1, 1);
        if (!state.Grid.Contains(x, y)) return Refusal.OutOfMap;
        if (state.Grid.Water[state.Grid.Index(x, y)] == WaterKind.None) return Refusal.NoWater;
        var found = new[] { Across(state, x, y, true), Across(state, x, y, false) }.OrderBy(f => f.Refusal != Refusal.None).ThenBy(f => f.Span.Length).ToList();
        // Turning is of no use when the other way leads nowhere.
        var chosen = turn % 2 == 0 || found[1].Refusal != Refusal.None && found[0].Refusal == Refusal.None ? found[0] : found[1];
        span = chosen.Span;
        return chosen.Refusal;
    }

    private static (Refusal Refusal, Span Span) Across(GameState state, int x, int y, bool alongX)
    {
        // Two cells wide: with the next row or with the previous one, whichever is shorter.
        var (first, second) = (Stretch(state, x, y, alongX, 0), Stretch(state, x, y, alongX, -1));
        return second.Refusal == Refusal.None && (first.Refusal != Refusal.None || second.Span.Length < first.Span.Length) ? second : first;
    }

    private static (Refusal Refusal, Span Span) Stretch(GameState state, int x, int y, bool alongX, int shift)
    {
        var (grid, longest) = (state.Grid, state.Config.Balance.Bridges.MaxLength);
        var (along, across) = alongX ? (x, y + shift) : (y, x + shift);
        int from = along, to = along;
        while (to - from < longest && IsWater(from - 1)) from--;
        while (to - from < longest && IsWater(to + 1)) to++;
        var span = alongX ? new Span(from, across, to - from + 1, 2) { AlongX = true } : new Span(across, from, 2, to - from + 1);
        if (span.Length > longest) return (Refusal.BridgeTooLong, span);
        for (var i = from; i <= to; i++)
            for (var row = across; row <= across + 1; row++)
            {
                if (!At(i, row, out var cell)) return (Refusal.NoBank, span);
                if (grid.Rock[cell]) return (Refusal.Rock, span);
                if (grid.BuildingAt[cell] >= 0) return (Refusal.Occupied, span);
                if (grid.HasDrum[cell] || grid.HotspotAt(cell) is not null) return (Refusal.Hotspot, span);
            }
        int[] ends = [Bank(from - 1), Bank(to + 1)];
        if (ends.Any(zone => zone < 0)) return (Refusal.NoBank, span);
        return (ends.Contains(state.HomeZone) ? Refusal.None : Refusal.Unreachable, span);

        bool At(int i, int row, out int cell)
        {
            var (cx, cy) = alongX ? (i, row) : (row, i);
            cell = grid.Contains(cx, cy) ? grid.Index(cx, cy) : -1;
            return cell >= 0;
        }

        bool IsWater(int i) => At(i, across, out var a) && grid.Water[a] != WaterKind.None || At(i, across + 1, out var b) && grid.Water[b] != WaterKind.None;

        // Zone of the land at one end, or -1 if it does not lead anywhere.
        int Bank(int i)
        {
            int[] zones = [Zone(i, across), Zone(i, across + 1)];
            return zones.Contains(state.HomeZone) ? state.HomeZone : zones.Max();
        }

        int Zone(int i, int row) => At(i, row, out var cell) ? grid.Zone[cell] : -1;
    }

    /// <summary>A cell of the bank from where people of a zone can work at a bridge, or -1.</summary>
    public static int WorkCell(GameState state, Building bridge, int zone, int near)
    {
        var grid = state.Grid;
        var best = -1;
        for (var y = bridge.Y - 1; y <= bridge.Y + bridge.Height; y++)
            for (var x = bridge.X - 1; x <= bridge.X + bridge.Width; x++)
                if (grid.Contains(x, y) && !bridge.Covers(x, y) && grid.Index(x, y) is var cell && grid.Zone[cell] == zone && (best < 0 || grid.Distance(cell, near) < grid.Distance(best, near)))
                    best = cell;
        return best;
    }

    /// <summary>People who would be on it or on the wrong side of the water if it were not there.</summary>
    public static bool IsNeeded(GameState state, Building bridge)
    {
        var grid = state.Grid;
        if (!bridge.Completed) return false;
        SetBridged(false);
        grid.RebuildZones();
        var home = state.HomeZone;
        var needed = state.Colonists.Any(c => grid.Zone[ColonistSystem.CellOf(state, c)] != home);
        SetBridged(true);
        grid.RebuildZones();
        return needed;

        void SetBridged(bool value)
        {
            for (var y = bridge.Y; y < bridge.Y + bridge.Height; y++)
                for (var x = bridge.X; x < bridge.X + bridge.Width; x++) grid.Bridged[grid.Index(x, y)] = value;
        }
    }
}
