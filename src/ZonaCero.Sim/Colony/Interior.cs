using ZonaCero.Sim.Config;

namespace ZonaCero.Sim.Colony;

/// <summary>A piece of furniture of a building.</summary>
public sealed class Furniture
{
    /// <summary>Unique only inside its building.</summary>
    public required int Id { get; init; }
    public required FurnitureDef Def { get; init; }
    /// <summary>First tile, once turned.</summary>
    public int X { get; set; }
    public int Y { get; set; }
    /// <summary>Quarter turns, from 0 to 3.</summary>
    public int Turn { get; set; }
    public required Dictionary<ResourceType, double> Paid { get; init; }

    public bool Enabled { get; set; } = true;
    /// <summary>Like that of the building: its product does not fit anywhere.</summary>
    public bool OutputBlocked { get; set; }
    /// <summary>Somebody was working at it on the last tick. It keeps them unless something else is clearly more urgent.</summary>
    public bool Attended { get; set; }
    /// <summary>Of a crop, from 0 (just sown) to 1 (ready).</summary>
    public double Growth { get; set; }

    public int Width => Turn % 2 == 0 ? Def.Width : Def.Height;
    public int Height => Turn % 2 == 0 ? Def.Height : Def.Width;
    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
}

/// <summary>
/// The inside of a building, in tiles of half a cell. A strip of one tile along the walls is always free, so that every
/// door can be reached from everywhere.
/// </summary>
public static class Interior
{
    public const int TilesPerCell = 2;

    public static int Width(Building b) => TilesAcross(b.Width);
    public static int Height(Building b) => TilesAcross(b.Height);
    private static int TilesAcross(int cells) => cells * TilesPerCell - 2;

    public static bool Contains(int cellsWide, int cellsHigh, int x, int y) =>
        x >= 0 && y >= 0 && x < TilesAcross(cellsWide) && y < TilesAcross(cellsHigh);

    public static IEnumerable<(int X, int Y)> Tiles(FurnitureDef def, int x, int y, int turn)
    {
        var (width, height) = turn % 2 == 0 ? (def.Width, def.Height) : (def.Height, def.Width);
        for (var ty = y; ty < y + height; ty++)
            for (var tx = x; tx < x + width; tx++)
                yield return (tx, ty);
    }

    /// <summary>Whether somebody can stand in the middle of a cell of the building, counted from its corner, without treading on the furniture.</summary>
    public static bool IsClear(Building b, int cellX, int cellY)
    {
        for (var y = cellY * TilesPerCell - 1; y <= cellY * TilesPerCell; y++)
            for (var x = cellX * TilesPerCell - 1; x <= cellX * TilesPerCell; x++)
                if (b.Furniture.Any(f => f.Covers(x, y))) return false;
        return true;
    }

    /// <summary>None, or why it cannot go there.</summary>
    /// <param name="except">Piece that is being moved, whose own place counts as free.</param>
    public static Refusal Check(Building b, FurnitureDef def, int x, int y, int turn, Furniture? except = null)
    {
        if (!b.Def.Interior || !def.Rooms.Contains(b.Def.Id)) return Refusal.WrongRoom;
        foreach (var (tx, ty) in Tiles(def, x, y, turn))
        {
            if (!Contains(b.Width, b.Height, tx, ty)) return Refusal.DoesNotFit;
            if (b.Furniture.Any(f => f != except && f.Covers(tx, ty))) return Refusal.Occupied;
        }
        return Refusal.None;
    }

    /// <summary>First free place, by rows. When there is room, it leaves a free tile around the piece.</summary>
    public static (int X, int Y, int Turn)? FindSpot(Building b, FurnitureDef def)
    {
        for (var pass = 0; pass < 2; pass++)
            for (var turn = 0; turn < 2; turn++)
                for (var y = 0; y < Height(b); y++)
                    for (var x = 0; x < Width(b); x++)
                        if (Check(b, def, x, y, turn) == Refusal.None && (pass == 1 || IsLoose(b, def, x, y, turn))) return (x, y, turn);
        return null;
    }

    private static bool IsLoose(Building b, FurnitureDef def, int x, int y, int turn)
    {
        var (width, height) = turn % 2 == 0 ? (def.Width, def.Height) : (def.Height, def.Width);
        return !b.Furniture.Any(f => f.X <= x + width && f.X + f.Width >= x && f.Y <= y + height && f.Y + f.Height >= y);
    }

    /// <summary>Puts it inside without any check.</summary>
    public static Furniture Add(Building b, FurnitureDef def, int x, int y, int turn, Dictionary<ResourceType, double> paid)
    {
        var piece = new Furniture { Id = b.Furniture.Select(f => f.Id + 1).DefaultIfEmpty().Max(), Def = def, X = x, Y = y, Turn = turn, Paid = paid };
        b.Furniture.Add(piece);
        b.RefreshStations();
        return piece;
    }

    /// <summary>What comes with the building, turned with it. It was already paid for with it.</summary>
    public static void AddStarter(Building b, GameConfig config)
    {
        foreach (var s in b.Def.Starter)
        {
            var def = config.FurnitureOf(s.Id);
            var (x, y, turn) = (s.X, s.Y, s.Turn);
            // Depth of the inside before each quarter turn: it alternates, and after the last one it is the width it has now.
            for (var i = 0; i < b.Turn; i++)
            {
                var depth = (b.Turn - i) % 2 == 1 ? Width(b) : Height(b);
                (x, y, turn) = (depth - y - (turn % 2 == 0 ? def.Height : def.Width), x, (turn + 1) % 4);
            }
            Add(b, def, x, y, turn, []);
        }
    }
}
