using ZonaCero.Sim.World;

namespace ZonaCero.Sim.Colony;

/// <summary>A* over the grid, in eight directions. Corridors are cheap and radiation is expensive.</summary>
public sealed class Pathfinder
{
    private const double Diagonal = 1.41421356;
    private const double CorridorCost = 0.6;
    /// <summary>High enough to go around a building instead of through it.</summary>
    private const double BuildingCost = 3;
    private const double DoseWeight = 0.1;
    private const double MaxDoseCost = 12;
    /// <summary>One step there uses up all the oxygen: only when there is no other way, as in a pass between mountains.</summary>
    private const double LethalCost = 60;

    private static readonly (int Dx, int Dy, double Length)[] Steps =
    [
        (1, 0, 1), (-1, 0, 1), (0, 1, 1), (0, -1, 1),
        (1, 1, Diagonal), (1, -1, Diagonal), (-1, 1, Diagonal), (-1, -1, Diagonal),
    ];

    private double[] _cost = [];
    private int[] _from = [];
    private int[] _visit = [];
    private int _search;
    private readonly PriorityQueue<int, double> _open = new();

    /// <summary>Cells to walk through, without the starting one. Mountains and water block the way. Empty = there is none.</summary>
    public List<int> Find(GameState state, int start, int goal)
    {
        var grid = state.Grid;
        if (_cost.Length != grid.Count)
        {
            _cost = new double[grid.Count];
            _from = new int[grid.Count];
            _visit = new int[grid.Count];
        }
        // Without this, looking for somewhere out of reach would go over the whole map.
        if (grid.Zone[goal] < 0 || grid.Zone[start] >= 0 && grid.Zone[start] != grid.Zone[goal]) return [];
        _search++;
        _open.Clear();
        _cost[start] = 0;
        _from[start] = -1;
        _visit[start] = _search;
        _open.Enqueue(start, 0);

        while (_open.TryDequeue(out var cell, out var estimate))
        {
            if (cell == goal) break;
            // An entry left behind by a better route found later.
            if (estimate > _cost[cell] + Heuristic(grid, cell, goal) + 1e-9) continue;
            int x = grid.X(cell), y = grid.Y(cell);
            foreach (var (dx, dy, length) in Steps)
            {
                if (!grid.Contains(x + dx, y + dy)) continue;
                var next = grid.Index(x + dx, y + dy);
                if (!grid.IsWalkable(next)) continue;
                var cost = _cost[cell] + length * EnterCost(state, next);
                if (_visit[next] == _search && cost >= _cost[next]) continue;
                _visit[next] = _search;
                _cost[next] = cost;
                _from[next] = cell;
                _open.Enqueue(next, cost + Heuristic(grid, next, goal));
            }
        }

        var path = new List<int>();
        if (_visit[goal] != _search) return path;
        for (var cell = goal; cell != start && cell >= 0; cell = _from[cell]) path.Add(cell);
        path.Reverse();
        return path;
    }

    private static double EnterCost(GameState state, int cell)
    {
        var building = state.BuildingAt(cell);
        var terrain = building is null ? 1 : building.Def.Corridor ? CorridorCost : building.Def.Seals ? BuildingCost : 1;
        var dose = RadiationSystem.DoseInside(state, cell);
        return terrain + Math.Min(MaxDoseCost, dose * DoseWeight) + (state.Config.Balance.Radiation.LevelOf(dose) == RadiationLevel.Lethal ? LethalCost : 0);
    }

    /// <summary>Never above the real cost, so the path found is the best one.</summary>
    private static double Heuristic(WorldGrid grid, int a, int b)
    {
        int dx = Math.Abs(grid.X(a) - grid.X(b)), dy = Math.Abs(grid.Y(a) - grid.Y(b));
        return CorridorCost * (Math.Max(dx, dy) + (Diagonal - 1) * Math.Min(dx, dy));
    }
}
