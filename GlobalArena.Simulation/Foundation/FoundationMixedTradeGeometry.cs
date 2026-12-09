using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Geometry anchors, not new routable positions. A river midpoint is the
// middle of its canonical boundary edge; a vertex is the actual junction.
public enum FoundationMixedTradeAnchorKind : byte
{
    TileCenter = 1, RiverMidpoint = 2, BoundaryVertex = 3
}

public readonly record struct FoundationMixedTradeAnchor(FoundationMixedTradeAnchorKind Kind, ulong Ordinal);
public sealed record FoundationMixedTradeCommodityCargo(CommodityId Commodity, ulong CargoMicro);
public sealed record FoundationMixedTradeGeometrySegment(FoundationMixedTradeAnchor A,
    FoundationMixedTradeAnchor B, ulong TotalCargoMicro,
    IReadOnlyList<FoundationMixedTradeCommodityCargo> ByCommodity);

/// <summary>Detached presentation projection of already selected mixed link
/// loads. No routing, market, freight adjustment, world mutation, disclosure
/// authorization or synthetic trade. A caller must provide the appropriate
/// participant-scoped evidence before a viewer may consume this geometry.
/// </summary>
public static class FoundationMixedTradeGeometry
{
    private static int Compare(FoundationMixedTradeAnchor a, FoundationMixedTradeAnchor b)
    {
        int kind = a.Kind.CompareTo(b.Kind);
        return kind != 0 ? kind : a.Ordinal.CompareTo(b.Ordinal);
    }

    public static IReadOnlyList<FoundationMixedTradeGeometrySegment> Project(
        FoundationSpillMixedFreightPreview graph, PhysicalTacticalIncidenceMap incidence,
        IEnumerable<FoundationMixedDirectedCargoLoad> loads)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(incidence);
        ArgumentNullException.ThrowIfNull(loads);
        if (graph.Topology.FineParameters != incidence.Refinement.FineParameters ||
            !graph.Topology.UsesSpillThermal || graph.Topology.SourceIdentity != graph.Thermal.SourceIdentity)
            throw new InvalidOperationException("Mixed trade geometry requires matching spill topology.");
        var known = new Dictionary<(FoundationMixedLocation, FoundationMixedLocation, FoundationMixedFreightLinkKind), FoundationSpillMixedLink>();
        foreach (var link in graph.Links)
        {
            known.Add((link.A, link.B, link.Kind), link);
            known.Add((link.B, link.A, link.Kind), link);
        }
        var edges = incidence.FineTopology.Edges.ToDictionary(e => e.Id.Value);
        var cells = incidence.FineTopology.Cells.Select(c => c.Id.Value).ToHashSet();
        // Use the actual frozen graph's eligible reaches, not the visual
        // classification. Old graphs have the same directional readings.
        var rivers = graph.Directional.Readings
            .ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value, r => r.River.Hydraulic.Edge.Flow);
        var quantities = new Dictionary<(FoundationMixedTradeAnchor A, FoundationMixedTradeAnchor B, CommodityId Item), ulong>();
        FoundationMixedTradeAnchor Anchor(FoundationMixedLocation n)
        {
            if (n.Kind == FoundationMixedLocationKind.RiverEdge && rivers.ContainsKey(n.Ordinal) && edges.ContainsKey(n.Ordinal))
                return new(FoundationMixedTradeAnchorKind.RiverMidpoint, n.Ordinal);
            if ((n.Kind == FoundationMixedLocationKind.GroundTile || n.Kind == FoundationMixedLocationKind.SeaTile) &&
                cells.Contains(n.Ordinal))
                return new(FoundationMixedTradeAnchorKind.TileCenter, n.Ordinal);
            throw new InvalidOperationException("Unknown geometric location.");
        }
        void Add(FoundationMixedTradeAnchor a, FoundationMixedTradeAnchor b, CommodityId item, ulong cargo)
        {
            if (a == b) throw new InvalidOperationException("Degenerate trade segment.");
            if (Compare(a, b) > 0) (a, b) = (b, a);
            var key = (a, b, item);
            quantities[key] = checked(quantities.GetValueOrDefault(key) + cargo);
        }
        foreach (var load in loads)
        {
            if (load is null || load.CargoMicro == 0UL || !load.Commodity.IsValid ||
                !known.TryGetValue((load.From, load.To, load.Kind), out var link))
                throw new InvalidOperationException("Trade geometry needs positive cargo on an existing mixed link.");
            var a = Anchor(load.From);
            var b = Anchor(load.To);
            bool ar = load.From.Kind == FoundationMixedLocationKind.RiverEdge;
            bool br = load.To.Kind == FoundationMixedLocationKind.RiverEdge;
            if (load.Kind == FoundationMixedFreightLinkKind.Aquatic && (ar || br))
            {
                StrategicVertexId junction;
                if (ar && br)
                {
                    var left = edges[load.From.Ordinal];
                    var right = edges[load.To.Ordinal];
                    junction = left.IncidentVertexIds.Intersect(right.IncidentVertexIds).Single();
                }
                else
                {
                    var river = ar ? load.From : load.To;
                    var sea = ar ? load.To : load.From;
                    junction = rivers[river.Ordinal].To;
                    var vertex = incidence.FineTopology.Vertices[checked((int)junction.Value - 1)];
                    if (sea.Kind != FoundationMixedLocationKind.SeaTile ||
                        !vertex.IncidentCellIds.Contains(new StrategicCellId(sea.Ordinal)))
                        throw new InvalidOperationException("River mouth lacks real sea incidence.");
                }
                var mid = new FoundationMixedTradeAnchor(FoundationMixedTradeAnchorKind.BoundaryVertex, junction.Value);
                Add(a, mid, load.Commodity, load.CargoMicro);
                Add(mid, b, load.Commodity, load.CargoMicro);
            }
            else
            {
                // Ground and open-sea links join centers. Bank entry joins
                // a land center to the midpoint; no along-river movement
                // is invented for a bank-to-bank transverse transfer.
                if (load.Kind == FoundationMixedFreightLinkKind.PortAccess && link.PortAccess is null)
                    throw new InvalidOperationException("Missing real bank access.");
                Add(a, b, load.Commodity, load.CargoMicro);
            }
        }
        var result = quantities.GroupBy(p => (p.Key.A, p.Key.B))
            .OrderBy(g => g.Key.A.Kind).ThenBy(g => g.Key.A.Ordinal)
            .ThenBy(g => g.Key.B.Kind).ThenBy(g => g.Key.B.Ordinal)
            .Select(g =>
            {
                var items = g.OrderBy(p => p.Key.Item.Value)
                    .Select(p => new FoundationMixedTradeCommodityCargo(p.Key.Item, p.Value)).ToArray();
                return new FoundationMixedTradeGeometrySegment(g.Key.A, g.Key.B,
                    items.Aggregate(0UL, (sum, row) => checked(sum + row.CargoMicro)),
                    Array.AsReadOnly(items));
            }).ToArray();
        return Array.AsReadOnly(result);
    }
}
