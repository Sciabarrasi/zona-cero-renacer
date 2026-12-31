namespace ZonaCero.Sim.Colony;

/// <summary>
/// Energy and water lose strength on their way. Around the place where the expedition landed they arrive whole; farther away
/// it takes distribution stations. What is out of everybody's reach works worse with every cell. Two stations help each other
/// when their areas touch, however far they are from the landing place.
/// </summary>
public static class DistributionSystem
{
    /// <param name="Reach">Cells around it with the same service.</param>
    /// <param name="Service">0 to 1, of the node itself: a station far from all the others passes on only what reaches it.</param>
    public readonly record struct Node(double X, double Y, double Reach, double Service, Building? Station);

    /// <summary>The landing place and every station that works.</summary>
    public static List<Node> Nodes(GameState state)
    {
        var config = state.Config.Balance.Distribution;
        List<Node> nodes = [new(state.Sector.StartX, state.Sector.StartY, config.StartReach, 1, null)];
        var stations = state.Buildings.Where(b => b.Def.Distribution && Passes(state, b)).ToList();
        while (stations.Count > 0)
        {
            // The best served first, so that nobody depends on one that has not been worked out yet.
            var best = stations.MaxBy(b => ServiceOfStation(state, nodes, b.CenterX, b.CenterY))!;
            stations.Remove(best);
            nodes.Add(new Node(best.CenterX, best.CenterY, config.StationReach, ServiceOfStation(state, nodes, best.CenterX, best.CenterY), best));
        }
        return nodes;
    }

    private static bool Passes(GameState state, Building station) =>
        station is { Completed: true, Connected: true, Enabled: true } && ProductionSystem.ConditionFactor(state, station) > 0;

    /// <summary>What a station would receive there, and so what it would pass on: everything, if its area touches another one.</summary>
    public static double ServiceOfStation(GameState state, List<Node> nodes, double x, double y) => ServiceAt(state, nodes, x, y, state.Config.Balance.Distribution.StationReach);

    /// <param name="reach">Of what is there, if it is a station.</param>
    public static double ServiceAt(GameState state, List<Node> nodes, double x, double y, double reach = 0)
    {
        var config = state.Config.Balance.Distribution;
        var best = config.MinService;
        foreach (var node in nodes)
            best = Math.Max(best, node.Service * (1 - config.LossPerCell * Math.Max(0, Distance(node, x, y) - node.Reach - reach)));
        return best;
    }

    public static double ServiceAt(GameState state, double x, double y) => ServiceAt(state, Nodes(state), x, y);

    public static bool IsWeak(GameState state, Building b) =>
        b is { Completed: true, Connected: true, Def.Distribution: false } && b.Service < state.Config.Balance.Distribution.WarnBelow && b.Stations.Any(s => s.UsesNetwork);

    public static void Step(GameState state)
    {
        var nodes = Nodes(state);
        foreach (var b in state.Buildings) b.Service = ServiceAt(state, nodes, b.CenterX, b.CenterY);
    }

    private static double Distance(Node node, double x, double y) => Math.Sqrt((node.X - x) * (node.X - x) + (node.Y - y) * (node.Y - y));
}
