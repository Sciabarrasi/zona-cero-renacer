using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.World;

/// <summary>Creates the starting terrain of a sector from its definition and a seed.</summary>
public static class SectorGenerator
{
    /// <summary>How rugged the outline of the mountains is, as a share of their radius.</summary>
    private const double RockNoise = 0.35;
    /// <summary>Cells from which a range has a pass, and how wide it is.</summary>
    private const double LongRange = 34, PassWidth = 7;
    private const int MaxAttempts = 250, MaxPieces = 400;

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

        ShapeLand(sector, grid, noise, rng);
        foreach (var h in sector.Hotspots)
        {
            var wanted = grid.Index(sector.StartX + h.Dx, sector.StartY + h.Dy);
            var cell = Enumerable.Range(0, grid.Count)
                .Where(c => grid.IsLand(c) && grid.HotspotAt(c) is null)
                .MinBy(c => grid.Distance(c, wanted));
            grid.Debris[cell] = false;
            grid.Tree[cell] = false;
            grid.Hotspots.Add(new Hotspot { Cell = cell, InitialStrength = h.Strength, Strength = h.Strength });
        }

        BuryDumps(sector, grid, rng);

        for (var cell = 0; cell < grid.Count; cell++)
            // Mountains and water are seen from afar: there is nothing to measure in them.
            grid.Measured[cell] = !grid.IsLand(cell) || grid.Distance(cell, start) <= sector.InitialMeasuredRadius;
        grid.Recount();
        return grid;
    }

    /// <summary>
    /// Every game draws one of the layouts of the sector and raises its mountains at random until they take up their share of
    /// the map. Then a river goes through it all, and the swamps fill some hollows. A map in which the camp has no room, no way
    /// out, nothing to mine or no water to drink without a bridge is thrown away.
    /// </summary>
    private static void ShapeLand(SectorDef sector, WorldGrid grid, ValueNoise noise, Rng rng)
    {
        var layout = PickLayout(sector.Mountains, rng);
        var start = grid.Index(sector.StartX, sector.StartY);
        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            Array.Clear(grid.Rock);
            Array.Clear(grid.Water);
            new Range(sector, layout, grid, noise, rng).Raise();
            Smooth(grid);
            if (!DigRiver(sector, grid, noise, rng)) continue;
            FloodSwamps(sector, grid, noise, rng);
            FillPockets(sector, grid, start);
            grid.RebuildZones();
            if (IsPlayable(sector, grid, start)) break;
        }

        for (var cell = 0; cell < grid.Count; cell++)
            if (!grid.IsLand(cell))
            {
                grid.Ground[cell] = 0;
                grid.Debris[cell] = grid.Tree[cell] = false;
            }
    }

    /// <summary>
    /// It winds from one side of the map to the other, passes at some distance from the camp and cuts through whatever mountain it
    /// finds. False if one of its bends would take the place of the first buildings.
    /// </summary>
    private static bool DigRiver(SectorDef sector, WorldGrid grid, ValueNoise noise, Rng rng)
    {
        var waters = sector.Waters;
        double siteX = sector.StartX + sector.Site.Dx + sector.Site.Width / 2.0, siteY = sector.StartY + sector.Site.Dy + sector.Site.Height / 2.0;
        var side = rng.Range(0, Math.Tau);
        var distance = rng.Range(waters.RiverDistance[0], waters.RiverDistance[1]);
        var width = rng.Range(waters.RiverWidth[0], waters.RiverWidth[1]);
        var swing = rng.Range(waters.RiverSwing[0], waters.RiverSwing[1]) * Math.PI / 180;
        var (bend, phase, slant) = (rng.Range(0.05, 0.13), rng.Range(0, Math.Tau), rng.Range(-0.35, 0.35));
        foreach (var way in new[] { 1, -1 })
        {
            double x = siteX + Math.Cos(side) * distance, y = siteY + Math.Sin(side) * distance;
            for (double done = 0; done < 3 * grid.Width && x > -width && y > -width && x < grid.Width + width && y < grid.Height + width; done += 0.5)
            {
                // Two waves of different length: it never repeats itself.
                var along = way * done;
                var heading = side + Math.PI / 2 + slant + swing * (Math.Sin(along * bend + phase) + 0.6 * Math.Sin(along * bend * 2.3 + phase * 3));
                (x, y) = (x + way * Math.Cos(heading) * 0.5, y + way * Math.Sin(heading) * 0.5);
                var radius = width / 2 * (1 + 0.3 * noise.At(Math.Abs(done) % grid.Width, way + 1));
                if (Math.Sqrt((x - siteX) * (x - siteX) + (y - siteY) * (y - siteY)) < sector.Mountains.ClearRadius + radius) return false;
                Pour(grid, x, y, radius, WaterKind.River);
            }
        }
        return true;
    }

    /// <summary>Hollows where the water stays. They leave the mountains and the river as they are.</summary>
    private static void FloodSwamps(SectorDef sector, WorldGrid grid, ValueNoise noise, Rng rng)
    {
        var waters = sector.Waters;
        double siteX = sector.StartX + sector.Site.Dx + sector.Site.Width / 2.0, siteY = sector.StartY + sector.Site.Dy + sector.Site.Height / 2.0;
        for (var left = rng.Range(waters.Swamps[0], waters.Swamps[1] + 1); left > 0; left--)
        {
            double x = rng.Range(0.0, grid.Width), y = rng.Range(0.0, grid.Height), radius = rng.Range(waters.SwampRadius[0], waters.SwampRadius[1]);
            if (Math.Sqrt((x - siteX) * (x - siteX) + (y - siteY) * (y - siteY)) < waters.SwampClear + 2 * radius) continue;
            for (var i = 0; i < 5; i++)
                Pour(grid, x + rng.Range(-0.8, 0.8) * radius, y + rng.Range(-0.8, 0.8) * radius, radius * rng.Range(0.45, 0.8) * (1 + 0.3 * noise.At(x, y)), WaterKind.Swamp);
        }
    }

    private static void Pour(WorldGrid grid, double cx, double cy, double radius, WaterKind kind)
    {
        for (var y = Math.Max(0, (int)(cy - radius)); y <= Math.Min(grid.Height - 1, (int)(cy + radius) + 1); y++)
            for (var x = Math.Max(0, (int)(cx - radius)); x <= Math.Min(grid.Width - 1, (int)(cx + radius) + 1); x++)
            {
                var cell = grid.Index(x, y);
                if ((x - cx) * (x - cx) + (y - cy) * (y - cy) >= radius * radius || kind == WaterKind.Swamp && !grid.IsLand(cell)) continue;
                (grid.Water[cell], grid.Rock[cell]) = (kind, false);
            }
    }

    /// <summary>Groups of drums, the first one not far from the camp. They were buried in a hurry: nothing shows on the surface.</summary>
    private static void BuryDumps(SectorDef sector, WorldGrid grid, Rng rng)
    {
        var dumps = sector.Dumps;
        var start = grid.Index(sector.StartX, sector.StartY);
        grid.RebuildZones();
        List<int> places = [];
        for (var left = rng.Range(dumps.Count[0], dumps.Count[1] + 1); left > 0; left--)
        {
            var first = places.Count == 0;
            var free = Enumerable.Range(0, grid.Count).Where(c => grid.IsLand(c) && grid.Distance(c, start) is var far && far >= dumps.Nearest[0]
                && (!first || far <= dumps.Nearest[1] && grid.Zone[c] == grid.Zone[start])
                && places.All(p => grid.Distance(p, c) >= dumps.Gap) && grid.Hotspots.All(h => grid.Distance(h.Cell, c) > dumps.Radius + 2)).ToList();
            if (free.Count == 0) continue;
            var middle = free[rng.Range(0, free.Count)];
            places.Add(middle);
            var around = grid.CellsWithin(middle, dumps.Radius).Where(grid.IsLand).ToList();
            for (var drums = rng.Range(dumps.Drums[0], dumps.Drums[1] + 1); drums > 0 && around.Count > 0; drums--)
            {
                var cell = around[rng.Range(0, around.Count)];
                around.Remove(cell);
                grid.Debris[cell] = grid.Tree[cell] = false;
                grid.Bury(new Drum { Cell = cell, Strength = rng.Range(dumps.Strength[0], dumps.Strength[1]) });
            }
        }
    }

    private static LayoutDef PickLayout(MountainsDef mountains, Rng rng)
    {
        var luck = rng.NextDouble() * mountains.Layouts.Sum(l => l.Weight);
        return mountains.Layouts.FirstOrDefault(l => (luck -= l.Weight) < 0) ?? mountains.Layouts[^1];
    }

    /// <summary>The mountains of one attempt.</summary>
    private sealed class Range(SectorDef sector, LayoutDef layout, WorldGrid grid, ValueNoise noise, Rng rng)
    {
        /// <summary>The way that parallel ranges follow, and the side of the camp where the others gather.</summary>
        private readonly double _heading = rng.Range(0, Math.Tau);
        private readonly double _siteX = sector.StartX + sector.Site.Dx + sector.Site.Width / 2.0, _siteY = sector.StartY + sector.Site.Dy + sector.Site.Height / 2.0;
        private int _rock;

        public void Raise()
        {
            var goal = grid.Count * In(layout.Share);
            for (var i = 0; i < MaxPieces && _rock < goal; i++)
            {
                var (x, y) = Place();
                var luck = rng.NextDouble();
                if (luck < layout.Ranges) RaiseRange(x, y);
                else if (luck < layout.Ranges + layout.Massifs) RaiseMassif(x, y);
                else Rock(x, y, In(sector.Mountains.CragRadius));
            }
        }

        private double In(double[] range) => rng.Range(range[0], range[1]);

        /// <summary>Anywhere or, when they gather on one side, seldom on the other one.</summary>
        private (double X, double Y) Place()
        {
            for (var attempt = 0; ; attempt++)
            {
                double x = rng.Range(0.0, grid.Width), y = rng.Range(0.0, grid.Height);
                var forward = (x - sector.StartX) * Math.Cos(_heading) + (y - sector.StartY) * Math.Sin(_heading);
                if (!layout.OneSide || forward > sector.Mountains.ClearRadius || attempt > 0 && rng.NextDouble() < 0.12) return (x, y);
            }
        }

        /// <summary>It winds from one end to the other, gets thicker and thinner, and tapers off.</summary>
        private void RaiseRange(double x, double y)
        {
            var (length, thickness) = (In(layout.Length), In(layout.Thickness));
            var heading = layout.Parallel ? _heading + rng.Range(-0.2, 0.2) : rng.Range(0, Math.Tau);
            // Some curl to one side; most of them wind.
            var curl = rng.Range(-layout.Bend, layout.Bend) * 0.4;
            var pass = rng.Range(0.25, 0.75);
            (x, y) = (x - Math.Cos(heading) * length / 2, y - Math.Sin(heading) * length / 2);
            for (double done = 0; done < length; done += 1)
            {
                heading += (curl + rng.Range(-layout.Bend, layout.Bend)) * Math.PI / 180;
                (x, y) = (x + Math.Cos(heading), y + Math.Sin(heading));
                // The long ones always leave a way through.
                if (length > LongRange && Math.Abs(done / length - pass) * length < thickness + PassWidth / 2) continue;
                Rock(x, y, thickness * Math.Min(1, 0.45 + Math.Min(done, length - done) / 12) * (1 + 0.3 * noise.At(done, length)));
            }
        }

        /// <summary>Several mountains on top of each other, so that no two have the same outline.</summary>
        private void RaiseMassif(double x, double y)
        {
            var radius = In(layout.MassifRadius);
            var stretch = rng.Range(0, Math.Tau);
            for (var i = rng.Range(3, 7); i > 0; i--)
            {
                var (along, across) = (rng.Range(-1.0, 1.0) * radius, rng.Range(-0.4, 0.4) * radius);
                Rock(x + Math.Cos(stretch) * along - Math.Sin(stretch) * across, y + Math.Sin(stretch) * along + Math.Cos(stretch) * across, radius * rng.Range(0.45, 0.9));
            }
        }

        /// <summary>One mountain, unless it would stand on the first buildings or too close to them.</summary>
        private void Rock(double cx, double cy, double radius)
        {
            if (Math.Sqrt((cx - _siteX) * (cx - _siteX) + (cy - _siteY) * (cy - _siteY)) < sector.Mountains.ClearRadius + radius) return;
            var reach = (int)Math.Ceiling(radius * (1 + RockNoise));
            for (var y = Math.Max(0, (int)cy - reach); y <= Math.Min(grid.Height - 1, (int)cy + reach); y++)
                for (var x = Math.Max(0, (int)cx - reach); x <= Math.Min(grid.Width - 1, (int)cx + reach); x++)
                {
                    var cell = grid.Index(x, y);
                    if (grid.Rock[cell] || Math.Sqrt((x - cx) * (x - cx) + (y - cy) * (y - cy)) >= radius * (1 + RockNoise * noise.At(x, y))) continue;
                    grid.Rock[cell] = true;
                    _rock++;
                }
        }
    }

    /// <summary>Neither walls one cell thick nor gaps where nobody could build a corridor.</summary>
    private static void Smooth(WorldGrid grid)
    {
        var before = (bool[])grid.Rock.Clone();
        for (var cell = 0; cell < grid.Count; cell++)
        {
            int x = grid.X(cell), y = grid.Y(cell), around = 0, total = 0;
            for (var ny = Math.Max(0, y - 1); ny <= Math.Min(grid.Height - 1, y + 1); ny++)
                for (var nx = Math.Max(0, x - 1); nx <= Math.Min(grid.Width - 1, x + 1); nx++)
                {
                    total++;
                    if (before[grid.Index(nx, ny)]) around++;
                }
            grid.Rock[cell] = around * 2 > total;
        }
    }

    private static bool IsPlayable(SectorDef sector, WorldGrid grid, int start)
    {
        var mountains = sector.Mountains;
        var site = sector.Site;
        for (var i = 0; i < site.Width * site.Height; i++)
            if (grid.Rock[grid.Index(sector.StartX + site.Dx + i % site.Width, sector.StartY + site.Dy + i / site.Width)]) return false;
        var near = grid.CellsWithin(start, mountains.NearRadius).ToList();
        var open = near.Count(grid.IsLand) / (double)near.Count;
        var rock = grid.Rock.Count(r => r) / (double)grid.Count;
        // All this without crossing any bridge, starting with where the looters arrive from, the west.
        var (home, waters) = (grid.Zone[start], sector.Waters);
        var west = Enumerable.Range(0, grid.Height).Count(y => grid.Zone[grid.Index(0, y)] == home);
        var close = grid.CellsWithin(start, waters.NearRadius).Where(c => grid.Zone[c] == home).ToList();
        if (grid.Zone.Count(z => z == home) < waters.HomeShare * Enumerable.Range(0, grid.Count).Count(grid.IsLand)) return false;
        if (close.Count(c => Around(c).Any(n => grid.Water[n] == WaterKind.River)) < waters.NearBank || close.Count(c => Around(c).Any(n => grid.Rock[n])) < waters.NearFoot) return false;
        return rock >= mountains.Share[0] && rock <= mountains.Share[1] && open >= mountains.NearOpen[0] && open <= mountains.NearOpen[1] && west >= 10;

        IEnumerable<int> Around(int cell) => grid.CellsWithin(cell, 1).Where(c => c != cell);
    }

    /// <summary>
    /// Ground enclosed by mountains becomes mountain, and so do the slivers that the water leaves: every free cell can be reached
    /// on foot or, on the other side of the water, with a bridge that is worth it.
    /// </summary>
    private static void FillPockets(SectorDef sector, WorldGrid grid, int start)
    {
        foreach (var piece in Pieces(grid, grid.IsLand).Where(p => p.Count < sector.Waters.MinIsland && !p.Contains(start)))
            foreach (var cell in piece) grid.Rock[cell] = true;
        foreach (var piece in Pieces(grid, cell => !grid.Rock[cell]).Where(p => !p.Contains(start)))
            foreach (var cell in piece) (grid.Rock[cell], grid.Water[cell]) = (true, WaterKind.None);
    }

    /// <summary>Groups of cells that touch each other by a side.</summary>
    private static List<List<int>> Pieces(WorldGrid grid, Func<int, bool> belongs)
    {
        var pieces = new List<List<int>>();
        var reached = new bool[grid.Count];
        for (var first = 0; first < grid.Count; first++)
        {
            if (reached[first] || !belongs(first)) continue;
            List<int> piece = [first];
            reached[first] = true;
            for (var i = 0; i < piece.Count; i++)
                foreach (var (dx, dy) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    int x = grid.X(piece[i]) + dx, y = grid.Y(piece[i]) + dy;
                    if (!grid.Contains(x, y) || reached[grid.Index(x, y)] || !belongs(grid.Index(x, y))) continue;
                    reached[grid.Index(x, y)] = true;
                    piece.Add(grid.Index(x, y));
                }
            pieces.Add(piece);
        }
        return pieces;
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

        public double At(double x, double y)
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
