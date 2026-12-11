namespace GlobalArena.World;

/// <summary>LAB-06A detached capital ledger for terrestrial physical crossings.
/// Regional routes are read-only references, never independent capital stocks.
/// Does not finance, schedule, price, complete or depreciate construction:
/// the caller supplies an already completed positive investment increment.
/// No player-facing fog API or production authority.</summary>
public sealed class SuefPhysicalInfrastructureCandidate
{
    private readonly SuefRetentionIntegratedCandidate _surface;
    private readonly StrategicTopology _topology;
    private readonly Dictionary<PhysicalTacticalEdgeId, long> _completed = new();
    public long TotalCompletedCapital { get; private set; }
    public int InvestedEdgeCount => _completed.Count;

    public SuefPhysicalInfrastructureCandidate(SuefRetentionIntegratedCandidate surface)
    {
        ArgumentNullException.ThrowIfNull(surface);
        _surface = surface;
        _topology = surface.Source.World.PhysicalTopology;
    }

    /// <summary>Distinct undirected physical crossings of a known land route.
    /// Traversal order belongs to the original route, not this asset set.
    /// A river crossing uses the transverse edge identity, not its
    /// longitudinal navigational corridor.</summary>
    public IReadOnlyList<PhysicalTacticalEdgeId> KnownFootprint(
        SuefMovementExplorationCandidate scout, IReadOnlyList<PhysicalTacticalTileId> route)
    {
        ArgumentNullException.ThrowIfNull(scout);
        ArgumentNullException.ThrowIfNull(route);
        if (!ReferenceEquals(scout.PhysicalSurface, _surface))
            throw new ArgumentException("Scout belongs to a different physical world.", nameof(scout));
        if (route.Count < 2)
            throw new ArgumentException("A crossing footprint needs at least two tiles.", nameof(route));
        var ids = new HashSet<PhysicalTacticalEdgeId>();
        for (int i = 1; i < route.Count; i++)
        {
            var a = route[i - 1];
            var b = route[i];
            if (!scout.KnownStepEffort(a, b).HasValue)
                throw new ArgumentException("Each crossing must be known and terrestrially traversable.", nameof(route));
            var cell = _topology.Cells[checked((int)a.FineStrategicCellId.Value - 1)];
            var edge = cell.IncidentEdgeIds.Single(e => _topology.Edges[checked((int)e.Value - 1)]
                .IncidentCellIds.Contains(b.FineStrategicCellId));
            ids.Add(new PhysicalTacticalEdgeId(_topology.Parameters, edge));
        }
        return Array.AsReadOnly(ids.OrderBy(e => e.FineStrategicEdgeId.Value).ToArray());
    }

    public long CompletedCapitalAt(PhysicalTacticalEdgeId edge)
    {
        if (!edge.IsValid || edge.FineGoldbergParameters != _topology.Parameters)
            throw new ArgumentException("Edge identity must belong to the physical topology.", nameof(edge));
        return _completed.GetValueOrDefault(edge);
    }

    /// <summary>Apply one externally completed increment on a physical edge.
    /// A failed validation or arithmetic overflow changes no capital.</summary>
    public PhysicalTacticalEdgeId RecordCompletedIncrement(
        SuefMovementExplorationCandidate scout, PhysicalTacticalTileId from,
        PhysicalTacticalTileId to, long amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        var edge = KnownFootprint(scout, new[] { from, to }).Single();
        long next = checked(CompletedCapitalAt(edge) + amount);
        long total = checked(TotalCompletedCapital + amount);
        _completed[edge] = next;
        TotalCompletedCapital = total;
        return edge;
    }

    /// <summary>Existing stock on distinct crossings, not route price,
    /// financing requirement, or sum of per-traversal costs.</summary>
    public long ExistingFootprintCapital(SuefMovementExplorationCandidate scout,
        IReadOnlyList<PhysicalTacticalTileId> route)
    {
        long total = 0;
        foreach (var edge in KnownFootprint(scout, route))
            total = checked(total + CompletedCapitalAt(edge));
        return total;
    }
}
