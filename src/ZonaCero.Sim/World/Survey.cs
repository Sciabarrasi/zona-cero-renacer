using ZonaCero.Sim.Colony;

namespace ZonaCero.Sim.World;

/// <summary>A block of ground that the player wants measured.</summary>
public sealed class Survey
{
    public required int Id { get; init; }
    public required int X { get; init; }
    public required int Y { get; init; }
    public required int Width { get; init; }
    public required int Height { get; init; }
    /// <summary>0 to 1.</summary>
    public double Progress { get; set; }

    public double CenterX => X + (Width - 1) / 2.0;
    public double CenterY => Y + (Height - 1) / 2.0;
    public bool Covers(int x, int y) => x >= X && y >= Y && x < X + Width && y < Y + Height;
}

/// <summary>Teams of dosimetrists reveal the ground from the middle of the block outwards.</summary>
public static class SurveySystem
{
    /// <summary>speed = sum of the members × (1 + bonus × (members − 1)).</summary>
    public static double TeamSpeed(double efficiency, int members, double bonus) =>
        members == 0 ? 0 : efficiency * (1 + bonus * (members - 1));

    public static void Step(GameState state, double dt, List<SimEvent> events)
    {
        var config = state.Config.Balance.Survey;
        for (var i = state.Surveys.Count - 1; i >= 0; i--)
        {
            var survey = state.Surveys[i];
            var members = 0;
            var efficiency = 0.0;
            foreach (var c in state.Colonists)
                if (c.Job == JobType.Measure && c.Target == survey.Id && c.Arrived)
                {
                    members++;
                    efficiency += ColonistSystem.Efficiency(state, c);
                }
            if (members == 0) continue;

            var cells = survey.Width * survey.Height;
            var seconds = config.SecondsPerBlock * cells / (config.BlockCells * config.BlockCells);
            var before = (int)(survey.Progress * cells);
            survey.Progress = Math.Min(1, survey.Progress + TeamSpeed(efficiency, members, config.GroupBonus) * dt / seconds);
            if ((int)(survey.Progress * cells) > before || survey.Progress >= 1) Reveal(state, survey, cells, events);
            if (survey.Progress >= 1) state.Surveys.RemoveAt(i);
        }
    }

    /// <summary>Cells from one drum to another of the same dump.</summary>
    private const double SameDump = 9;

    private static void Reveal(GameState state, Survey survey, int cells, List<SimEvent> events)
    {
        var grid = state.Grid;
        var shown = survey.Progress >= 1 ? cells : (int)(survey.Progress * cells);
        var order = Enumerable.Range(0, cells)
            .Select(i => (X: survey.X + i % survey.Width, Y: survey.Y + i / survey.Width))
            .OrderBy(p => Math.Pow(p.X - survey.CenterX, 2) + Math.Pow(p.Y - survey.CenterY, 2));
        foreach (var (x, y) in order.Take(shown))
        {
            var cell = grid.Index(x, y);
            if (grid.Measured[cell]) continue;
            grid.Measured[cell] = true;
            grid.MeasuredCount++;
            if (grid.HasDrum[cell] && !grid.Drums.Any(d => d.Cell != cell && grid.Measured[d.Cell] && grid.Distance(d.Cell, cell) <= SameDump)) events.Add(new SimEvent(SimEventType.DumpFound, Cell: cell));
        }
    }

    /// <summary>Spot of the block for each member: spread out, where there is less radiation. -1 = they cannot get there from their zone.</summary>
    public static int StandingCell(GameState state, Survey survey, int member, int zone)
    {
        var grid = state.Grid;
        var wantedX = survey.X + survey.Width * (member % 2 == 0 ? 0.25 : 0.75);
        var wantedY = survey.Y + survey.Height * (member / 2 % 2 == 0 ? 0.25 : 0.75);
        int best = -1;
        var bestScore = double.MaxValue;
        for (var y = survey.Y; y < survey.Y + survey.Height; y++)
            for (var x = survey.X; x < survey.X + survey.Width; x++)
            {
                var cell = grid.Index(x, y);
                if (grid.Zone[cell] != zone) continue;
                var score = Math.Max(Math.Abs(x - wantedX), Math.Abs(y - wantedY)) + grid.Dose[cell];
                if (score >= bestScore) continue;
                bestScore = score;
                best = cell;
            }
        return best;
    }
}
