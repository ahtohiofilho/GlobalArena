using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>One physical witness between two potential aquatic locations.
/// A river joint consumes half-reach identities at its actual endpoint;
/// adjacent open-water tiles use their shared border. No traffic is settled.</summary>
public sealed record SuefAquaticJoinObservation(
    StrategicVertexId? Junction, PhysicalTacticalEdgeId? OpenWaterBorder,
    IReadOnlyList<FoundationRiverHalfReachKey> RiverHalves);

/// <summary>LAB-06E local, read-only potential continuity on the integrated
/// SUEF surface. Uses the same visible-river domain as LAB-06D, not an
/// operating navigability cutoff. No fog, ship eligibility, costs, route
/// optimization, transfer authorization or authoritative state.</summary>
public sealed class SuefAquaticContinuityProbe
{
    private readonly SuefRetentionIntegratedCandidate _surface;
    private readonly StrategicTopology _topology;
    private readonly Dictionary<StrategicEdgeId, SuefIntegratedRiverReading> _rivers;

    public SuefAquaticContinuityProbe(SuefRetentionIntegratedCandidate surface, long cutoffRaw)
    {
        ArgumentNullException.ThrowIfNull(surface);
        _surface = surface;
        _topology = surface.Source.World.PhysicalTopology;
        _rivers = surface.MaterializedRivers(cutoffRaw).Where(r =>
            Edge(r.Residual.Edge).IncidentCellIds.All(IsLand)).ToDictionary(r => r.Residual.Edge);
    }

    private StrategicEdge Edge(StrategicEdgeId id) => _topology.Edges[checked((int)id.Value - 1)];
    private StrategicVertex Vertex(StrategicVertexId id) => _topology.Vertices[checked((int)id.Value - 1)];
    private StrategicCell Cell(StrategicCellId id) => _topology.Cells[checked((int)id.Value - 1)];
    private bool IsLand(StrategicCellId id) => id.IsValid && id.Value <= (ulong)_topology.Cells.Count &&
        _surface.SurfaceAt(id) == FoundationFineSurfaceKind.Land;
    private bool IsWater(StrategicCellId id) => id.IsValid && id.Value <= (ulong)_topology.Cells.Count &&
        _surface.SurfaceAt(id) == FoundationFineSurfaceKind.OpenWater;
    private bool Exists(FoundationAquaticLocation node) => node.Ordinal > 0 && (node.Kind switch
    {
        FoundationAquaticLocationKind.SeaTile => IsWater(new StrategicCellId(node.Ordinal)),
        FoundationAquaticLocationKind.RiverEdge => _rivers.ContainsKey(new StrategicEdgeId(node.Ordinal)),
        _ => false
    });

    public bool IsPotentialAccess(FoundationAquaticBankAccess access)
    {
        if (!IsLand(access.Land) || !Exists(access.Water)) return false;
        return access.Water.Kind == FoundationAquaticLocationKind.SeaTile
            ? Cell(access.Land).AdjacentCellIds.Contains(new StrategicCellId(access.Water.Ordinal))
            : Edge(new StrategicEdgeId(access.Water.Ordinal)).IncidentCellIds.Contains(access.Land);
    }

    public SuefAquaticJoinObservation? LinkBetween(FoundationAquaticLocation a, FoundationAquaticLocation b)
    {
        if (a == b || !Exists(a) || !Exists(b)) return null;
        if (a.Kind == FoundationAquaticLocationKind.SeaTile && b.Kind == a.Kind)
        {
            var left = new StrategicCellId(a.Ordinal);
            var right = new StrategicCellId(b.Ordinal);
            if (!Cell(left).AdjacentCellIds.Contains(right)) return null;
            var border = Cell(left).IncidentEdgeIds.Single(id => Edge(id).IncidentCellIds.Contains(right));
            return new(null, new PhysicalTacticalEdgeId(_topology.Parameters, border),
                Array.Empty<FoundationRiverHalfReachKey>());
        }
        if (a.Kind == FoundationAquaticLocationKind.RiverEdge && b.Kind == a.Kind)
        {
            var first = new StrategicEdgeId(a.Ordinal);
            var second = new StrategicEdgeId(b.Ordinal);
            var endpoint = Edge(first).IncidentVertexIds.Intersect(Edge(second).IncidentVertexIds).SingleOrDefault();
            if (!endpoint.IsValid) return null;
            var halves = new[] { first, second }.OrderBy(id => id.Value)
                .Select(id => new FoundationRiverHalfReachKey(id, endpoint)).ToArray();
            return new(endpoint, null, Array.AsReadOnly(halves));
        }
        var river = a.Kind == FoundationAquaticLocationKind.RiverEdge ? a : b;
        var water = a.Kind == FoundationAquaticLocationKind.SeaTile ? a : b;
        var flow = _rivers[new StrategicEdgeId(river.Ordinal)].Residual;
        var tile = new StrategicCellId(water.Ordinal);
        // Ocean connection at downstream endpoint; a newly retained lake
        // can also be an upstream contact. This is a geometric hypothesis,
        // not a claim that the lake outlet is operational or navigable.
        StrategicVertexId contact = default;
        if (Vertex(flow.To).IncidentCellIds.Contains(tile)) contact = flow.To;
        else if (_surface.IsProposedLake(tile) && Vertex(flow.From).IncidentCellIds.Contains(tile))
            contact = flow.From;
        if (!contact.IsValid) return null;
        return new(contact, null, Array.AsReadOnly(new[] { new FoundationRiverHalfReachKey(flow.Edge, contact) }));
    }

    /// <summary>Validate the exact proposed ordered water leg between two
    /// geographically valid land access identities. No free transfer
    /// through a bank, region, ice or missing aquatic junction.</summary>
    public bool IsPotentialVoyage(FoundationAquaticBankAccess entry,
        IReadOnlyList<FoundationAquaticLocation> waterLeg, FoundationAquaticBankAccess exit)
    {
        ArgumentNullException.ThrowIfNull(waterLeg);
        if (waterLeg.Count == 0 || entry.Water != waterLeg[0] || exit.Water != waterLeg[^1] ||
            !IsPotentialAccess(entry) || !IsPotentialAccess(exit)) return false;
        for (int i = 1; i < waterLeg.Count; i++)
            if (LinkBetween(waterLeg[i - 1], waterLeg[i]) is null) return false;
        return true;
    }
}
