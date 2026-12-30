using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.World;

/// <summary>Creates the starting terrain of a sector from its definition and a seed.</summary>
public static class SectorGenerator
{
    private const int MineSize = 3;

    /// <returns>The terrain and the first cell of each natural mine.</returns>
    public static (WorldGrid Grid, List<(int X, int Y)> Mines) Generate(SectorDef sector, Rng rng)
    {
        var grid = new WorldGrid(sector.Width, sector.Height);
        var start = grid.Index(sector.StartX, sector.StartY);
        var noise = new ValueNoise(sector, rng);

        for (var cell = 0; cell < grid.Count; cell++)
        {
            var distance = grid.Distance(cell, start);
            var ground = (sector.BaseGround + distance * sector.GroundPerCell)
                * (1 + sector.NoiseAmplitude * noise.At(grid.X(cell), grid.Y(cell)));

            // A sector may have a clean spot to start on: contamination rises gradually around it.
            var edge = (distance - sector.SafeRadius) / 4;
            if (sector.SafeRadius > 0 && edge < 1)
                ground = edge <= 0 ? 0.2 + 0.05 * distance : 0.7 + (ground - 0.7) * edge;

            grid.Ground[cell] = Math.Clamp(ground, 0, sector.MaxGround);

            var roll = rng.NextDouble();
            if (distance > sector.SafeRadius + 1)
            {
                grid.Debris[cell] = roll < sector.DebrisChance;
                grid.Tree[cell] = !grid.Debris[cell] && roll < sector.DebrisChance + sector.TreeChance;
            }
        }

        var mines = RaiseMountains(sector, grid, noise, rng);
        foreach (var h in sector.Hotspots)
        {
            var wanted = grid.Index(sector.StartX + h.Dx, sector.StartY + h.Dy);
            var cell = Enumerable.Range(0, grid.Count)
                .Where(c => !grid.Rock[c] && !mines.Any(m => IsOver(m, grid.X(c), grid.Y(c))))
                .MinBy(c => grid.Distance(c, wanted));
            grid.Debris[cell] = false;
            grid.Tree[cell] = false;
            grid.Hotspots.Add(new Hotspot { Cell = cell, InitialStrength = h.Strength, Strength = h.Strength });
        }

        for (var cell = 0; cell < grid.Count; cell++)
            // Mountains are seen from afar: there is nothing to measure in them.
            grid.Measured[cell] = grid.Rock[cell] || grid.Distance(cell, start) <= sector.InitialMeasuredRadius;
        grid.Recount();
        return (grid, mines);
    }

    private static bool IsOver((int X, int Y) mine, int x, int y) =>
        x >= mine.X && y >= mine.Y && x < mine.X + MineSize && y < mine.Y + MineSize;

    /// <summary>Mountains around the camp, evenly spread, some of them with a mine on the side of the camp.</summary>
    private static List<(int X, int Y)> RaiseMountains(SectorDef sector, WorldGrid grid, ValueNoise noise, Rng rng)
    {
        var mines = new List<(int X, int Y)>();
        var turn = rng.Range(0.0, Math.Tau);
        for (var i = 0; i < sector.Mountains.Count; i++)
        {
            var mountain = sector.Mountains[i];
            var angle = turn + Math.Tau * i / sector.Mountains.Count + rng.Range(-0.25, 0.25);
            double dx = Math.Cos(angle), dy = Math.Sin(angle);
            var margin = mountain.Radius;
            var cx = Math.Clamp(sector.StartX + dx * mountain.Distance, margin, grid.Width - 1 - margin);
            var cy = Math.Clamp(sector.StartY + dy * mountain.Distance, margin, grid.Height - 1 - margin);
            for (var cell = 0; cell < grid.Count; cell++)
            {
                double x = grid.X(cell) - cx, y = grid.Y(cell) - cy;
                if (Math.Sqrt(x * x + y * y) < mountain.Radius * (1 + 0.35 * noise.At(grid.X(cell), grid.Y(cell))))
                    grid.Rock[cell] = true;
            }
            if (!mountain.Mine) continue;

            // From the middle towards the camp, up to the last rock: the mine opens there.
            var (mx, my) = ((int)Math.Round(cx), (int)Math.Round(cy));
            for (var step = 0.0; step < mountain.Radius * 1.5; step += 0.5)
            {
                var (x, y) = ((int)Math.Round(cx - dx * step), (int)Math.Round(cy - dy * step));
                if (!grid.Rock[grid.Index(x, y)]) break;
                (mx, my) = (x, y);
            }
            mines.Add((Math.Clamp(mx - 1, 0, grid.Width - MineSize), Math.Clamp(my - 1, 0, grid.Height - MineSize)));
        }
        foreach (var (mx, my) in mines)
            for (var y = my; y < my + MineSize; y++)
                for (var x = mx; x < mx + MineSize; x++)
                {
                    var cell = grid.Index(x, y);
                    grid.Rock[cell] = grid.Debris[cell] = grid.Tree[cell] = false;
                }

        FillPockets(grid, grid.Index(sector.StartX, sector.StartY));
        for (var cell = 0; cell < grid.Count; cell++)
            if (grid.Rock[cell])
            {
                grid.Ground[cell] = 0;
                grid.Debris[cell] = grid.Tree[cell] = false;
            }
        return mines;
    }

    /// <summary>Ground enclosed by mountains becomes mountain: every free cell can be reached on foot.</summary>
    private static void FillPockets(WorldGrid grid, int start)
    {
        var reached = new bool[grid.Count];
        var pending = new Queue<int>([start]);
        reached[start] = true;
        while (pending.TryDequeue(out var cell))
            foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
            {
                int x = grid.X(cell) + dx, y = grid.Y(cell) + dy;
                if (!grid.Contains(x, y) || grid.Index(x, y) is var next && (reached[next] || grid.Rock[next])) continue;
                reached[grid.Index(x, y)] = true;
                pending.Enqueue(grid.Index(x, y));
            }
        for (var cell = 0; cell < grid.Count; cell++)
            if (!reached[cell]) grid.Rock[cell] = true;
    }

    /// <summary>Smooth noise between -1 and 1: random values on a coarse lattice, interpolated.</summary>
    private sealed class ValueNoise
    {
        private readonly double[,] _lattice;
        private readonly double _scale;

        public ValueNoise(SectorDef sector, Rng rng)
        {
            _scale = sector.NoiseScaleCells;
            _lattice = new double[(int)(sector.Width / _scale) + 2, (int)(sector.Height / _scale) + 2];
            for (var x = 0; x < _lattice.GetLength(0); x++)
                for (var y = 0; y < _lattice.GetLength(1); y++)
                    _lattice[x, y] = rng.Range(-1.0, 1.0);
        }

        public double At(int x, int y)
        {
            double fx = x / _scale, fy = y / _scale;
            int ix = (int)fx, iy = (int)fy;
            double tx = Smooth(fx - ix), ty = Smooth(fy - iy);
            var top = Lerp(_lattice[ix, iy], _lattice[ix + 1, iy], tx);
            var bottom = Lerp(_lattice[ix, iy + 1], _lattice[ix + 1, iy + 1], tx);
            return Lerp(top, bottom, ty);
        }

        private static double Smooth(double t) => t * t * (3 - 2 * t);
        private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    }
}
