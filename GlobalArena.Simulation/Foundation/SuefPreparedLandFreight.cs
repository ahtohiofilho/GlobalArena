using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached quote in existing whole-cargo-unit monetary coordinates.
/// No settlement or authoritative world binding is implied.</summary>
public sealed record SuefFrozenLandRoute(ulong CostMicro, IReadOnlyList<PhysicalTacticalTileId> Tiles);

/// <summary>Prepared terrestrial freight provider. The caller explicitly
/// supplies immutable inventory for this prepared world; its legacy row IDs
/// alone cannot prove world provenance. Index stock once per instance, then
/// freeze seller-specific known subsets. No cross-turn cache or runtime hook.</summary>
public sealed class SuefPreparedLandFreight
{
    private readonly SuefPreparedLandTopology _topology;
    private readonly Dictionary<PhysicalTacticalEdgeId, PhysicalTransportEdgeRuntimeRecord> _stock;

    public SuefPreparedLandFreight(SuefPreparedLandTopology topology,
        PhysicalTransportInfrastructureRuntimeState inventory)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(inventory);
        if (!inventory.IsInitialized) throw new ArgumentException("Explicit stock required.", nameof(inventory));
        _topology = topology;
        _stock = inventory.Edges.ToDictionary(r => r.Edge);
        if (_stock.Values.Any(r => r.Edge.FineGoldbergParameters != topology.Identity.PhysicalParameters ||
            r.Edge.FineStrategicEdgeId.Value == 0 || r.Edge.FineStrategicEdgeId.Value > (ulong)topology.EdgeCount ||
            r.ExternalTariffMicroPerWholeCargoUnit != 0))
            throw new ArgumentException("Foreign edge or unsupported toll.", nameof(inventory));
    }

    public SuefFrozenLandFreight Freeze(SuefMovementExplorationCandidate scout, CivilizationId seller)
    {
        if (!seller.IsValid) throw new ArgumentException("Valid seller required.", nameof(seller));
        var known = _topology.Capture(scout);
        var graph = new Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>>();
        int quoted = 0;
        foreach (var edge in known.Crossings)
        {
            if (!_stock.TryGetValue(edge.Edge, out var row)) continue;
            if (row.CargoMicroAtReferenceLoad == ulong.MaxValue)
                throw new ArgumentException("Land crossing cannot have unbounded capacity.");
            ulong rate = FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row);
            if (rate == 0) throw new InvalidOperationException("Nonpositive land rate.");
            void Add(PhysicalTacticalTileId a, PhysicalTacticalTileId b)
            {
                ulong from = a.FineStrategicCellId.Value;
                if (!graph.TryGetValue(from, out var list)) graph.Add(from, list = new());
                list.Add(new(b.FineStrategicCellId.Value, edge.Edge, rate, 0UL, null));
            }
            Add(edge.A, edge.B); Add(edge.B, edge.A);
            quoted++;
        }
        return new(_topology.Identity, seller, scout.RiverCutoffRaw, known.Land, graph, quoted);
    }
}

/// <summary>Frozen graph with no reference to mutable exploration. A new
/// capital or knowledge snapshot requires a new Freeze. No persistent
/// memoization. Existing monetary route tree serves all requested targets.</summary>
public sealed class SuefFrozenLandFreight
{
    private readonly HashSet<PhysicalTacticalTileId> _known;
    private readonly Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>> _graph;
    public SuefPhysicalGeographyIdentity Identity { get; }
    public CivilizationId Seller { get; }
    public long RiverCutoffRaw { get; }
    public int KnownLandCount => _known.Count;
    public int QuotedCrossingCount { get; }

    internal SuefFrozenLandFreight(SuefPhysicalGeographyIdentity identity, CivilizationId seller,
        long cutoff, IReadOnlyList<PhysicalTacticalTileId> known,
        Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>> graph, int quoted)
    {
        Identity = identity; Seller = seller; RiverCutoffRaw = cutoff;
        _known = known.ToHashSet(); _graph = graph; QuotedCrossingCount = quoted;
    }

    public IReadOnlyDictionary<PhysicalTacticalTileId, SuefFrozenLandRoute?> FindRoutes(
        PhysicalTacticalTileId source, IEnumerable<PhysicalTacticalTileId> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (!_known.Contains(source)) throw new ArgumentException("Unknown or non-land origin.", nameof(source));
        var ordered = targets.Distinct().OrderBy(t => t.FineStrategicCellId.Value).ToArray();
        if (ordered.Any(t => !t.IsValid || t.FineGoldbergParameters != Identity.PhysicalParameters ||
            t.FineStrategicCellId.Value > (ulong)Identity.TileCount))
            throw new ArgumentException("Foreign target.", nameof(targets));
        var tree = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(
            source.FineStrategicCellId.Value, Seller, _graph, Identity.TileCount);
        var result = new Dictionary<PhysicalTacticalTileId, SuefFrozenLandRoute?>();
        foreach (var target in ordered)
        {
            ulong rate = tree.TotalRate[checked((int)target.FineStrategicCellId.Value)];
            result.Add(target, !_known.Contains(target) || rate == ulong.MaxValue ? null :
                new(rate, Array.AsReadOnly(FoundationPhysicalTradeRouteCandidatePlanner.Reconstruct(source, target, tree))));
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<PhysicalTacticalTileId, SuefFrozenLandRoute?>(result);
    }
}
