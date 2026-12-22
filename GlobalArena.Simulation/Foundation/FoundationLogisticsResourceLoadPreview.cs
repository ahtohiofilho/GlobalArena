using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

public enum FoundationLogisticsResourceKind : byte
{
    GroundCrossing = 1, MaritimeAccess = 2, RiverBankAccess = 3, RiverHalfReach = 4, OpenWaterBorder = 5, InteriorWaterSeam = 6
}

/// <summary>World-scoped, direction-independent physical resource identity.
/// Ground: edge; port: land, water; half-reach: edge, endpoint.
/// Recombined open water: ordered incident tile pair. Legacy ocean stays unbounded.</summary>
public readonly record struct FoundationLogisticsResourceKey(
    FoundationLogisticsResourceKind Kind, ulong Primary, ulong Secondary = 0UL);

public sealed record FoundationLogisticsResourceLoad(
    FoundationLogisticsResourceKey Resource, ulong CargoMicro);

/// <summary>R246A2 detached projection of directed candidate/audit loads
/// onto shared physical resources. Does not certify settled provenance,
/// publish history, allocate cargo, or change any quote.</summary>
public static class FoundationLogisticsResourceLoadPreview
{
    public static IReadOnlyList<FoundationLogisticsResourceLoad> Project(
        FoundationCanonicalRiverCapacityPreview potential,
        FoundationSpillMixedFreightPreview graph,
        IEnumerable<FoundationMixedDirectedCargoLoad> directedLoads)
    {
        ArgumentNullException.ThrowIfNull(potential);
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(directedLoads);
        if (potential.PotentialTopology.SourceIdentity != graph.Topology.SourceIdentity ||
            potential.PotentialTopology.FineParameters != graph.Topology.FineParameters)
            throw new InvalidOperationException("Resource projection requires the same signed world.");
        var reaches = potential.Reaches.ToDictionary(r => r.FromHalf.Edge.Value);
        return ProjectCore(graph, directedLoads, id =>
            (reaches[id].FromHalf.Endpoint, reaches[id].ToHalf.Endpoint));
    }

    // Trusted caller already audited the seller-specific deliveries against
    // graphs from the same opening. Reuse the graph's hydrology, not a new
    // world generation, and do not infer physical loads from participant UI.
    internal static IReadOnlyList<FoundationLogisticsResourceLoad> ProjectAuditedGraph(
        FoundationSpillMixedFreightPreview graph,
        IEnumerable<FoundationMixedDirectedCargoLoad> directedLoads, bool includeRiverHalfReaches = true)
    {
        if (!includeRiverHalfReaches)
            return ProjectCore(graph, directedLoads, _ => throw new InvalidOperationException("Longitudinal congestion excluded."), false);
        var endpoints = graph.Thermal.Readings
            .Where(r => r.Kind == FoundationFineRiverKind.NavigableCandidate)
            .ToDictionary(r => r.Hydraulic.Edge.Flow.Edge.Value,
                r => (r.Hydraulic.Edge.Flow.From, r.Hydraulic.Edge.Flow.To));
        return ProjectCore(graph, directedLoads, id => endpoints[id]);
    }

    // R247E detached graph declares its own positive-flow directional
    // readings; do not reinstate the old navigation cut when auditing loads.
    internal static IReadOnlyList<FoundationLogisticsResourceLoad> ProjectProceduralResearch(
        FoundationSpillMixedFreightPreview graph, IEnumerable<FoundationMixedDirectedCargoLoad> directedLoads)
    {
        var endpoints = graph.Directional.Readings.ToDictionary(r => r.River.Hydraulic.Edge.Flow.Edge.Value,
            r => (r.River.Hydraulic.Edge.Flow.From, r.River.Hydraulic.Edge.Flow.To));
        return ProjectCore(graph, directedLoads, id => endpoints[id]);
    }

    private static IReadOnlyList<FoundationLogisticsResourceLoad> ProjectCore(
        FoundationSpillMixedFreightPreview graph,
        IEnumerable<FoundationMixedDirectedCargoLoad> directedLoads,
        Func<ulong, (StrategicVertexId From, StrategicVertexId To)> endpoints, bool includeRiverHalfReaches = true)
    {
        var links = new Dictionary<(FoundationMixedLocation, FoundationMixedLocation), FoundationSpillMixedLink>();
        foreach (var link in graph.Links)
        {
            links.Add((link.A, link.B), link);
            links.Add((link.B, link.A), link);
        }
        var totals = new Dictionary<FoundationLogisticsResourceKey, ulong>();
        void Add(FoundationLogisticsResourceKey key, ulong cargo) =>
            totals[key] = checked(totals.GetValueOrDefault(key) + cargo);
        foreach (var row in directedLoads)
        {
            if (row is null || !row.Commodity.IsValid || row.CargoMicro == 0 ||
                !links.TryGetValue((row.From, row.To), out var link) || row.Kind != link.Kind)
                throw new ArgumentException("Invalid directed cargo or unknown frozen link.", nameof(directedLoads));
            foreach (var key in ResourcesForLink(link, endpoints, includeRiverHalfReaches))
                Add(key, row.CargoMicro);
        }
        return Array.AsReadOnly(totals.OrderBy(x => x.Key.Kind)
            .ThenBy(x => x.Key.Primary).ThenBy(x => x.Key.Secondary)
            .Select(x => new FoundationLogisticsResourceLoad(x.Key, x.Value)).ToArray());
    }

    // The same physical decomposition is used by load and quote projections.
    internal static IEnumerable<FoundationLogisticsResourceKey> ResourcesForLink(
        FoundationSpillMixedLink link,
        IReadOnlyDictionary<ulong, FoundationCanonicalRiverCapacityReading> reaches, bool includeRiverHalfReaches = true) =>
        ResourcesForLink(link, id => (reaches[id].FromHalf.Endpoint, reaches[id].ToHalf.Endpoint), includeRiverHalfReaches);

    private static IEnumerable<FoundationLogisticsResourceKey> ResourcesForLink(
        FoundationSpillMixedLink link,
        Func<ulong, (StrategicVertexId From, StrategicVertexId To)> endpoints, bool includeRiverHalfReaches)
    {
        switch (link.Kind)
        {
            case FoundationMixedFreightLinkKind.Ground:
                if (link.GroundEdge is not { } ground)
                    throw new InvalidOperationException("Ground crossing lacks physical identity.");
                yield return new(FoundationLogisticsResourceKind.GroundCrossing, ground.Value);
                break;
            case FoundationMixedFreightLinkKind.PortAccess:
                if (link.PortAccess is not { } port)
                    throw new InvalidOperationException("Port lacks bank identity.");
                var kind = port.Water.Kind switch
                {
                    FoundationAquaticLocationKind.SeaTile => FoundationLogisticsResourceKind.MaritimeAccess,
                    FoundationAquaticLocationKind.RiverEdge => FoundationLogisticsResourceKind.RiverBankAccess,
                    _ => throw new InvalidOperationException("Unknown port water kind.")
                };
                yield return new(kind, port.Land.Value, port.Water.Ordinal);
                break;
            case FoundationMixedFreightLinkKind.Aquatic:
                if (!includeRiverHalfReaches) break;
                bool ar = link.A.Kind == FoundationMixedLocationKind.RiverEdge;
                bool br = link.B.Kind == FoundationMixedLocationKind.RiverEdge;
                if (!ar && !br) break;
                var a = ar ? endpoints(link.A.Ordinal) : default;
                var b = br ? endpoints(link.B.Ordinal) : default;
                StrategicVertexId junction;
                if (ar && br)
                    junction = new[] { a.From, a.To }
                        .Intersect(new[] { b.From, b.To }).Single();
                else
                    junction = ar ? a.To : b.To;
                if (ar)
                    yield return new(FoundationLogisticsResourceKind.RiverHalfReach,
                        link.A.Ordinal, junction.Value);
                if (br)
                    yield return new(FoundationLogisticsResourceKind.RiverHalfReach,
                        link.B.Ordinal, junction.Value);
                break;
            default:
                throw new InvalidOperationException("Unknown freight link kind.");
        }
    }
}
