namespace GlobalArena.World;

public readonly record struct FoundationSpillVertexReading(
    StrategicVertexId Vertex, long ChannelFloorSumRaw, long SpillLevelSumRaw,
    int EscapeRank, StrategicVertexId? Downstream, long LocalRunoffRaw, long AccumulatedRunoffRaw)
{
    public long RetentionPotentialSumRaw => checked(SpillLevelSumRaw - ChannelFloorSumRaw);
}

public readonly record struct FoundationSpillEdgeReading(
    FoundationBoundaryHydrologyEdge Flow, long BankSillSumRaw);

/// <summary>Plan B: detached minimum-spill drainage on the real boundary
/// graph. A two-bank elevation sum is a channel-sill proxy, not surveyed
/// riverbed height. Coastal terminals use sea level, not ocean-floor
/// altitude. Filled depressions have potential overflow, not actual lakes.
/// The predecessor tree is acyclic by construction, including flat basins.
/// No navigation classification, climate correction or gameplay change.</summary>
public sealed class FoundationFineSpillDrainage
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public IReadOnlyList<FoundationSpillVertexReading> Vertices { get; }
    public IReadOnlyList<FoundationSpillEdgeReading> Edges { get; }

    private FoundationFineSpillDrainage(FoundationFineFirstWorldgenIdentity identity,
        FoundationSpillVertexReading[] vertices, FoundationSpillEdgeReading[] edges)
    {
        SourceIdentity = identity;
        Vertices = Array.AsReadOnly(vertices);
        Edges = Array.AsReadOnly(edges);
    }

    public static FoundationFineSpillDrainage Generate(FoundationFineHydrology hydrology)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        var fields = hydrology.Fields;
        var raw = GenerateRaw(fields.Elevation, fields.LandWater, fields.WaterAvailability);
        return new(hydrology.SourceIdentity, raw.Vertices, raw.Edges);
    }

    internal static (FoundationSpillVertexReading[] Vertices, FoundationSpillEdgeReading[] Edges)
        GenerateRaw(StrategicScalarField elevation, StrategicLandWaterMap landWater,
            StrategicScalarField availability, IReadOnlyList<long>? sampledSills=null, IReadOnlyList<long>? sampledFloors=null,IReadOnlyList<long>? localRunoff=null)
    {
        var raw = FoundationFineBoundaryHydrology.GenerateRaw(elevation, landWater, availability,localRunoff);
        var topology = elevation.SurfaceGraph.StrategicTopology;
        int V(StrategicVertexId id) => checked((int)id.Value - 1);
        int E(StrategicEdgeId id) => checked((int)id.Value - 1);
        int C(StrategicCellId id) => checked((int)id.Value - 1);
        bool Land(StrategicCellId id) => landWater.GetKind(C(id)) == StrategicLandWaterKind.Land;
        int n = topology.Vertices.Count;
        long coast = checked(2L * landWater.SeaLevel.RawValue);
        var sill = new long[topology.Edges.Count];
        var eligible = new bool[sill.Length];
        foreach (var edge in topology.Edges)
        {
            if (!edge.IncidentCellIds.All(Land)) continue;
            int index = E(edge.Id);
            eligible[index] = true;
            sill[index] = sampledSills?[index] ?? edge.IncidentCellIds.Sum(id => elevation.GetRawValue(C(id)));
        }
        var floor = new long[n];
        var levels = Enumerable.Repeat(long.MaxValue, n).ToArray();
        var parent = Enumerable.Repeat(-1, n).ToArray();
        var parentEdge = Enumerable.Repeat(-1, n).ToArray();
        var rank = Enumerable.Repeat(-1, n).ToArray();
        var order = new List<int>();
        var queue = new PriorityQueue<int, (long Level, int Index)>();
        foreach (var v in raw.Vertices)
        {
            int i = V(v.Vertex);
            if (v.Kind == FoundationBoundaryHydrologyVertexKind.Marine) continue;
            if (v.Kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet)
            {
                floor[i] = coast;
                levels[i] = coast;
                queue.Enqueue(i, (coast, i));
            }
            else
                floor[i] = sampledFloors?[i] ?? topology.Vertices[i].IncidentEdgeIds.Select(E)
                    .Where(e => eligible[e]).Min(e => sill[e]);
        }
        // Minimax flood from the shore: crossing a higher sill requires
        // raising the upstream water level. Never use a settled vertex as
        // an upstream child, even when levels are equal.
        while (queue.TryDequeue(out int current, out var priority))
        {
            if (rank[current] >= 0 || levels[current] != priority.Level) continue;
            rank[current] = order.Count;
            order.Add(current);
            var vertex = topology.Vertices[current];
            foreach (var edgeId in vertex.IncidentEdgeIds)
            {
                int e = E(edgeId);
                if (!eligible[e]) continue;
                int next = V(topology.Edges[e].IncidentVertexIds.Single(id => id != vertex.Id));
                var kind = raw.Vertices[next].Kind;
                if (rank[next] >= 0 || kind == FoundationBoundaryHydrologyVertexKind.Marine ||
                    kind == FoundationBoundaryHydrologyVertexKind.CoastalOutlet) continue;
                long candidate = Math.Max(levels[current], sill[e]);
                if (candidate >= levels[next]) continue;
                levels[next] = candidate;
                parent[next] = current;
                parentEdge[next] = e;
                queue.Enqueue(next, (candidate, next));
            }
        }
        if (raw.Vertices.Any(v => v.Kind != FoundationBoundaryHydrologyVertexKind.Marine && rank[V(v.Vertex)] < 0))
            throw new InvalidOperationException("Boundary basin has no coastal spill path.");
        var accumulation = raw.Vertices.Select(v => v.LocalRunoffRaw).ToArray();
        var flows = new List<FoundationSpillEdgeReading>();
        for (int j = order.Count - 1; j >= 0; j--)
        {
            int i = order[j];
            int to = parent[i];
            if (to < 0) continue;
            accumulation[to] = checked(accumulation[to] + accumulation[i]);
            int e = parentEdge[i];
            flows.Add(new(new FoundationBoundaryHydrologyEdge(topology.Edges[e].Id,
                topology.Vertices[i].Id, topology.Vertices[to].Id, accumulation[i]), sill[e]));
        }
        var readings = raw.Vertices.Where(v => rank[V(v.Vertex)] >= 0).Select(v =>
        {
            int i = V(v.Vertex);
            return new FoundationSpillVertexReading(v.Vertex, floor[i], levels[i], rank[i],
                parent[i] < 0 ? null : topology.Vertices[parent[i]].Id, v.LocalRunoffRaw, accumulation[i]);
        }).ToArray();
        return (readings, flows.OrderBy(e => e.Flow.Edge.Value).ToArray());
    }
}
