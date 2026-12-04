namespace GlobalArena.World;

public readonly record struct FoundationFineDepressionReading(
    StrategicVertexId Vertex, long ElevationSumRaw, long EscapeLevelSumRaw,
    StrategicVertexId? EscapeNext)
{
    public long RetentionDepthSumRaw => checked(EscapeLevelSumRaw - ElevationSumRaw);
}

/// <summary>Detached minimax escape-level projection of boundary topography.
/// Positive retention depth is geometric potential, not standing water,
/// physical depth, volume, a lake or a new navigable surface.</summary>
public sealed class FoundationFineDepressionPotential
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public IReadOnlyList<FoundationFineDepressionReading> Readings { get; }

    private FoundationFineDepressionPotential(FoundationFineFirstWorldgenIdentity identity,
        FoundationFineDepressionReading[] readings)
    {
        SourceIdentity = identity;
        Readings = Array.AsReadOnly(readings);
    }

    public static FoundationFineDepressionPotential Generate(FoundationFineHydrology hydrology,
        FoundationFineBoundaryHydrology boundary)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        ArgumentNullException.ThrowIfNull(boundary);
        if (hydrology.SourceIdentity != boundary.SourceIdentity)
            throw new ArgumentException("Foreign boundary hydrology.", nameof(boundary));
        var topology = hydrology.Fields.SurfaceGraph.StrategicTopology;
        int n = topology.Vertices.Count;
        if (boundary.Vertices.Count != n)
            throw new ArgumentException("Incomplete boundary hydrology.", nameof(boundary));
        int V(StrategicVertexId id) => checked((int)id.Value - 1);
        int E(StrategicEdgeId id) => checked((int)id.Value - 1);
        var levels = Enumerable.Repeat(long.MaxValue, n).ToArray();
        var parent = Enumerable.Repeat(-1, n).ToArray();
        var settled = new bool[n];
        var queue = new PriorityQueue<int, (long Level, int Index)>();
        // Coastal vertices are open escape terminals. Marine vertices are
        // excluded. No depression filling or rerouting of the raw flow.
        foreach (var v in boundary.Vertices)
        {
            if (v.Kind != FoundationBoundaryHydrologyVertexKind.CoastalOutlet) continue;
            int i = V(v.Vertex);
            levels[i] = v.ElevationSumRaw;
            queue.Enqueue(i, (levels[i], i));
        }
        while (queue.TryDequeue(out int current, out var priority))
        {
            if (settled[current] || priority.Level != levels[current]) continue;
            settled[current] = true;
            var vertex = topology.Vertices[current];
            foreach (var edgeId in vertex.IncidentEdgeIds)
            {
                var edge = topology.Edges[E(edgeId)];
                int next = V(edge.IncidentVertexIds.Single(id => id != vertex.Id));
                var target = boundary.Vertices[next];
                if (settled[next] || target.Kind == FoundationBoundaryHydrologyVertexKind.Marine ||
                    target.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet) continue;
                long candidate = Math.Max(levels[current], target.ElevationSumRaw);
                if (candidate >= levels[next]) continue;
                levels[next] = candidate;
                parent[next] = current;
                queue.Enqueue(next, (candidate, next));
            }
        }
        var readings = new List<FoundationFineDepressionReading>();
        foreach (var vertex in boundary.Vertices)
        {
            if (vertex.Kind == FoundationBoundaryHydrologyVertexKind.Marine) continue;
            int i = V(vertex.Vertex);
            if (!settled[i]) throw new InvalidOperationException("Land vertex has no coastal escape path.");
            readings.Add(new FoundationFineDepressionReading(vertex.Vertex, vertex.ElevationSumRaw, levels[i],
                parent[i] < 0 ? null : topology.Vertices[parent[i]].Id));
        }
        return new FoundationFineDepressionPotential(boundary.SourceIdentity, readings.ToArray());
    }
}
