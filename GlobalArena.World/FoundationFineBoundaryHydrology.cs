namespace GlobalArena.World;

public enum FoundationBoundaryHydrologyVertexKind : byte
{
    Marine = 0, CoastalOutlet = 1, InlandSink = 2, Downstream = 3
}

public readonly record struct FoundationBoundaryHydrologyVertex(
    StrategicVertexId Vertex, FoundationBoundaryHydrologyVertexKind Kind,
    long ElevationSumRaw, long LocalRunoffRaw, long AccumulatedRunoffRaw,
    StrategicVertexId? Downstream);

public readonly record struct FoundationBoundaryHydrologyEdge(
    StrategicEdgeId Edge, StrategicVertexId From, StrategicVertexId To, long FlowRaw);

/// <summary>Detached raw hydrology on the fine polygon boundary graph.
/// Independent candidate routing, not a projection of cell-to-cell transfer
/// directions. No canonized river mask, channel geometry or economic rule.</summary>
public sealed class FoundationFineBoundaryHydrology
{
    public FoundationFineFirstWorldgenIdentity SourceIdentity { get; }
    public IReadOnlyList<FoundationBoundaryHydrologyVertex> Vertices { get; }
    public IReadOnlyList<FoundationBoundaryHydrologyEdge> Edges { get; }

    private FoundationFineBoundaryHydrology(FoundationFineFirstWorldgenIdentity identity,
        FoundationBoundaryHydrologyVertex[] vertices, FoundationBoundaryHydrologyEdge[] edges)
    {
        SourceIdentity = identity;
        Vertices = Array.AsReadOnly(vertices);
        Edges = Array.AsReadOnly(edges);
    }

    public static FoundationFineBoundaryHydrology Generate(FoundationFineHydrology hydrology)
    {
        ArgumentNullException.ThrowIfNull(hydrology);
        var fields = hydrology.Fields;
        var raw = GenerateRaw(fields.Elevation, fields.LandWater, fields.WaterAvailability);
        return new FoundationFineBoundaryHydrology(hydrology.SourceIdentity, raw.Vertices, raw.Edges);
    }

    // Shared raw algorithm: no strategic incidence or world signature required.
    internal static (FoundationBoundaryHydrologyVertex[] Vertices, FoundationBoundaryHydrologyEdge[] Edges)
        GenerateRaw(StrategicScalarField elevation, StrategicLandWaterMap landWater,
            StrategicScalarField availability)
    {
        var topology = elevation.SurfaceGraph.StrategicTopology;
        int V(StrategicVertexId id) => checked((int)id.Value - 1);
        int E(StrategicEdgeId id) => checked((int)id.Value - 1);
        int C(StrategicCellId id) => checked((int)id.Value - 1);
        bool Land(StrategicCellId id) => landWater.GetKind(C(id)) == StrategicLandWaterKind.Land;
        int n = topology.Vertices.Count;
        var heights = new long[n];
        var landCounts = new int[n];
        var local = new long[n];
        var next = Enumerable.Repeat(-1, n).ToArray();
        var nextEdge = Enumerable.Repeat(-1, n).ToArray();
        var kinds = new FoundationBoundaryHydrologyVertexKind[n];

        // All Goldberg vertices have exactly three incident cells: comparing
        // their elevation sums is equivalent to comparing their mean heights.
        foreach (var vertex in topology.Vertices)
        {
            int i = V(vertex.Id);
            heights[i] = vertex.IncidentCellIds.Sum(id => elevation.GetRawValue(C(id)));
            landCounts[i] = vertex.IncidentCellIds.Count(Land);
            kinds[i] = landCounts[i] == 0 ? FoundationBoundaryHydrologyVertexKind.Marine :
                landCounts[i] < 3 ? FoundationBoundaryHydrologyVertexKind.CoastalOutlet :
                FoundationBoundaryHydrologyVertexKind.InlandSink;
        }

        // Split each land cell's effective liquid runoff once among its incident edges,
        // then divide each share among the two endpoints. Canonical remainder
        // assignment preserves integer runoff exactly, including coastal edges.
        foreach (var cell in topology.Cells)
        {
            if (!Land(cell.Id)) continue;
            long water = availability.GetRawValue(C(cell.Id));
            var edges = cell.IncidentEdgeIds;
            long quotient = water / edges.Count, remainder = water % edges.Count;
            for (int j = 0; j < edges.Count; j++)
            {
                long share = quotient + (j < remainder ? 1L : 0L);
                var edge = topology.Edges[E(edges[j])];
                int a = V(edge.IncidentVertexIds[0]), b = V(edge.IncidentVertexIds[1]);
                local[a] = checked(local[a] + share / 2 + share % 2);
                local[b] = checked(local[b] + share / 2);
            }
        }

        // Only interior vertices route. A mixed land/water vertex is a
        // terminal shore outlet; no routing along or through the open sea.
        foreach (var vertex in topology.Vertices)
        {
            int i = V(vertex.Id);
            if (landCounts[i] != 3) continue;
            foreach (var edgeId in vertex.IncidentEdgeIds)
            {
                var edge = topology.Edges[E(edgeId)];
                int target = V(edge.IncidentVertexIds.Single(id => id != vertex.Id));
                if (landCounts[target] == 0 || heights[target] >= heights[i]) continue;
                if (next[i] < 0 || heights[target] < heights[next[i]] ||
                    (heights[target] == heights[next[i]] && target < next[i]))
                {
                    next[i] = target;
                    nextEdge[i] = E(edgeId);
                }
            }
            if (next[i] >= 0) kinds[i] = FoundationBoundaryHydrologyVertexKind.Downstream;
        }

        var accumulated = (long[])local.Clone();
        var directed = new List<FoundationBoundaryHydrologyEdge>();
        foreach (int i in Enumerable.Range(0, n).OrderByDescending(i => heights[i]).ThenBy(i => i))
        {
            int target = next[i];
            if (target < 0) continue;
            accumulated[target] = checked(accumulated[target] + accumulated[i]);
            directed.Add(new FoundationBoundaryHydrologyEdge(topology.Edges[nextEdge[i]].Id,
                topology.Vertices[i].Id, topology.Vertices[target].Id, accumulated[i]));
        }
        var vertices = Enumerable.Range(0, n).Select(i => new FoundationBoundaryHydrologyVertex(
            topology.Vertices[i].Id, kinds[i], heights[i], local[i], accumulated[i],
            next[i] < 0 ? null : topology.Vertices[next[i]].Id)).ToArray();
        return (vertices, directed.OrderBy(e => e.Edge.Value).ToArray());
    }
}
