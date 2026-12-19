namespace GlobalArena.World;

public readonly record struct SuefConservativeVertexReading(StrategicVertexId Vertex,
    long LocalRaw, long IncomingRaw, long RequestedLossRaw, long AppliedLossRaw,
    long RemainingRaw, bool IsCoastalTerminal);

/// <summary>LAB-03G: experimental conservative replay of the original B.2
/// vertex DAG. Loss requests must use runoff units, not the LAB-03D level proxy.
/// No lake contraction, new routing, storage model or authoritative mutation.</summary>
public sealed class SuefConservativeFlowCandidate
{
    public IReadOnlyList<SuefConservativeVertexReading> Vertices { get; }
    public IReadOnlyList<FoundationBoundaryHydrologyEdge> Edges { get; }
    public long TotalAppliedLossRaw { get; }
    public long CoastalRunoffRaw { get; }

    private SuefConservativeFlowCandidate(SuefConservativeVertexReading[] vertices,
        FoundationBoundaryHydrologyEdge[] edges, long loss, long coast)
    {
        Vertices = Array.AsReadOnly(vertices);
        Edges = Array.AsReadOnly(edges);
        TotalAppliedLossRaw = loss;
        CoastalRunoffRaw = coast;
    }

    public static SuefConservativeFlowCandidate Generate(SuefEdgeDrainageCandidate drainage,
        IReadOnlyDictionary<StrategicVertexId, long> requestedLoss)
    {
        ArgumentNullException.ThrowIfNull(drainage);
        ArgumentNullException.ThrowIfNull(requestedLoss);
        var sources=drainage.Edges.Select(r=>r.Flow.From).ToHashSet();
        foreach(var (vertex,demand) in requestedLoss)
            if(demand<0||!sources.Contains(vertex))throw new ArgumentOutOfRangeException(nameof(requestedLoss));
        return Replay(drainage,(vertex,available)=>requestedLoss.GetValueOrDefault(vertex));
    }

    // The callback sees actual residual inflow after all upstream losses.
    // Called exactly once per active vertex in topological order.
    internal static SuefConservativeFlowCandidate Replay(SuefEdgeDrainageCandidate drainage,
        Func<StrategicVertexId,long,long> lossAt)
    {
        var topology = drainage.World.PhysicalTopology;
        var world = drainage.World;
        int V(StrategicVertexId id) => checked((int)id.Value - 1);
        int C(StrategicCellId id) => checked((int)id.Value - 1);
        bool Land(StrategicCellId id) =>
            world.Tiles[C(id)].SurfaceCandidate == FoundationFineSurfaceKind.Land;
        var active = drainage.SpillLevelsSumRaw.Keys.OrderBy(v => v.Value).ToArray();
        var outgoing = drainage.Edges.ToDictionary(r => r.Flow.From, r => r.Flow);

        int n = topology.Vertices.Count;
        var local = drainage.VertexLocalRunoffRaw;
        var incoming = new long[n];
        var indegree = new int[n];
        if (local.Sum() != drainage.TotalLiquidRunoffRaw ||
            active.Sum(v => local[V(v)]) != drainage.TotalLiquidRunoffRaw)
            throw new InvalidOperationException("Original local runoff allocation mismatch.");
        foreach (var row in drainage.Edges)
        {
            var f = row.Flow;
            if (!drainage.SpillLevelsSumRaw.ContainsKey(f.From) ||
                !drainage.SpillLevelsSumRaw.ContainsKey(f.To))
                throw new InvalidOperationException("Edge outside original active drainage.");
            indegree[V(f.To)]++;
        }
        var ready = new Queue<StrategicVertexId>(active.Where(v => indegree[V(v)] == 0));
        var readings = new List<SuefConservativeVertexReading>(active.Length);
        var flows = new List<FoundationBoundaryHydrologyEdge>(drainage.Edges.Count);
        long totalLoss = 0, coast = 0;
        while (ready.TryDequeue(out var id))
        {
            int i = V(id);
            long available = checked(local[i] + incoming[i]);
            long demand = lossAt(id,available);
            if(demand<0||(!outgoing.ContainsKey(id)&&demand!=0))throw new InvalidOperationException("Invalid replay loss.");
            long loss = Math.Min(available, demand);
            long remain = available - loss;
            totalLoss = checked(totalLoss + loss);
            bool hasNext = outgoing.TryGetValue(id, out var edge);
            readings.Add(new(id, local[i], incoming[i], demand, loss, remain, !hasNext));
            if (!hasNext)
            {
                var cells = topology.Vertices[i].IncidentCellIds;
                if (!cells.Any(Land) || cells.All(Land))
                    throw new InvalidOperationException("Unexpected noncoastal terminal.");
                coast = checked(coast + remain);
                continue;
            }
            if (remain > edge.FlowRaw)
                throw new InvalidOperationException("Loss-only replay increased original flow.");
            flows.Add(new(edge.Edge, edge.From, edge.To, remain));
            int target = V(edge.To);
            incoming[target] = checked(incoming[target] + remain);
            if (--indegree[target] == 0) ready.Enqueue(edge.To);
        }
        if (readings.Count != active.Length || flows.Count != drainage.Edges.Count ||
            checked(coast + totalLoss) != drainage.TotalLiquidRunoffRaw)
            throw new InvalidOperationException("Replay cycle or runoff imbalance.");
        return new(readings.OrderBy(v => v.Vertex.Value).ToArray(),
            flows.OrderBy(f => f.Edge.Value).ToArray(), totalLoss, coast);
    }
}
