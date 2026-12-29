using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.World;

/// <summary>Creates the starting terrain of a sector from its definition and a seed.</summary>
public static class SectorGenerator
{
    public static WorldGrid Generate(SectorDef sector, Rng rng)
    {
        var grid = new WorldGrid(sector.Width, sector.Height);
        var start = grid.Index(sector.StartX, sector.StartY);
        var noise = new ValueNoise(sector, rng);

        for (var cell = 0; cell < grid.Count; cell++)
        {
            var distance = grid.Distance(cell, start);
            var ground = (sector.BaseGround + distance * sector.GroundPerCell)
                * (1 + sector.NoiseAmplitude * noise.At(grid.X(cell), grid.Y(cell)));

            // The camp was set up on the cleanest spot: contamination rises gradually around it.
            var edge = (distance - sector.SafeRadius) / 3;
            if (edge < 1)
                ground = edge <= 0 ? 0.2 + 0.15 * distance : 0.7 + (ground - 0.7) * edge;

            grid.Ground[cell] = Math.Clamp(ground, 0, sector.MaxGround);

            var roll = rng.NextDouble();
            if (distance > sector.SafeRadius + 1)
            {
                grid.Debris[cell] = roll < sector.DebrisChance;
                grid.Tree[cell] = !grid.Debris[cell] && roll < sector.DebrisChance + sector.TreeChance;
            }
        }

        foreach (var h in sector.Hotspots)
        {
            var cell = grid.Index(sector.StartX + h.Dx, sector.StartY + h.Dy);
            grid.Debris[cell] = false;
            grid.Tree[cell] = false;
            grid.Hotspots.Add(new Hotspot { Cell = cell, InitialStrength = h.Strength, Strength = h.Strength });
        }

        foreach (var cell in grid.CellsWithin(start, sector.InitialMeasuredRadius))
        {
            grid.Measured[cell] = true;
            grid.MeasuredCount++;
        }

        return grid;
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
