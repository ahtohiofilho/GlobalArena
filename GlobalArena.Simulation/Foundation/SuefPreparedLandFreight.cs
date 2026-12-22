using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached quote in the mixed market's doubled monetary rate
/// coordinates. Never silently round odd half-micro rates to whole micro.
/// No settlement or authoritative world binding is implied.</summary>
public sealed record SuefFrozenLandRoute(ulong CostHalfMicro, IReadOnlyList<PhysicalTacticalTileId> Tiles)
{
    public ulong CostMicro => CostHalfMicro % 2UL == 0UL ? CostHalfMicro / 2UL :
        throw new InvalidOperationException("Fractional micro-money rate; consume CostHalfMicro.");
}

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
        :this(topology,inventory,false) { }

    // Raw edge IDs cannot attest recomposed natural stock provenance.
    internal static SuefPreparedLandFreight FromPreparedFault(SuefPreparedFaultConsumers consumers,
        out PhysicalTransportInfrastructureRuntimeState inventory)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        var topology=SuefPreparedLandTopology.FromPreparedFault(consumers.World);
        inventory=PhysicalTransportInfrastructureRuntimeState.CreateInitial(consumers.Logistics.Quotes.Select(q=>
            new PhysicalTransportEdgeRuntimeRecord(new(topology.PhysicalParameters,q.Edge),
                PhysicalTransportOwnershipKind.NoInfrastructure,null,q.Rate,q.Cargo,0UL,q.Capital)));
        return new(topology,inventory,true);
    }

    private SuefPreparedLandFreight(SuefPreparedLandTopology topology,
        PhysicalTransportInfrastructureRuntimeState inventory,bool recomposed)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(inventory);
        if(recomposed!=(topology.RecomposedBinding is not null))
            throw new ArgumentException("Recomposed land stock requires trusted prepared composition.",nameof(topology));
        if (!inventory.IsInitialized) throw new ArgumentException("Explicit stock required.", nameof(inventory));
        _topology = topology;
        _stock = inventory.Edges.ToDictionary(r => r.Edge);
        if (_stock.Values.Any(r => r.Edge.FineGoldbergParameters != topology.PhysicalParameters ||
            r.Edge.FineStrategicEdgeId.Value == 0 || r.Edge.FineStrategicEdgeId.Value > (ulong)topology.EdgeCount ||
            (r.ExternalTariffMicroPerWholeCargoUnit != 0 &&
                topology.ContainsTerrestrialCrossing(r.Edge))))
            throw new ArgumentException("Foreign edge or unsupported terrestrial toll.", nameof(inventory));
    }

    /// <summary>Use the same immutable, activation-checked inventory as
    /// coastal stock. Committed transport capital already means activated
    /// capital in the native construction transition; never add projects
    /// or subtract their funding again.</summary>
    internal static SuefPreparedLandFreight FromCapitalOpening(SuefPreparedLandTopology topology,
        SuefTransportCapitalOpening capital)
    {
        ArgumentNullException.ThrowIfNull(capital);
        return new(topology,capital.Inventory);
    }

    public SuefFrozenLandFreight Freeze(SuefMovementExplorationCandidate scout, CivilizationId seller) =>
        FreezeTerritory(SuefRevealedTerritorySnapshot.FromScout(scout), seller);

    public SuefFrozenLandFreight FreezeTerritory(SuefRevealedTerritorySnapshot territory, CivilizationId seller) =>
        FreezeCore(territory, seller, null, null, 0U);

    internal static FoundationLogisticsResourceProfile GroundProfile(PhysicalTransportEdgeRuntimeRecord row,uint sensitivity)
    {
        ulong free=checked(2UL*FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row));
        return new(new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,row.Edge.FineStrategicEdgeId.Value),
            free,free,row.CargoMicroAtReferenceLoad,sensitivity,row.CommittedInvestmentMoneyMicro.GetValueOrDefault(),row.NaturalConstructionCostMoneyMicro);
    }

    // Sparse derived capital view of already activated SUEF projects.
    // The prepared natural stock is immutable; no planet-wide reindex
    // per close and no second persistent capital balance.
    internal SuefFrozenLandFreight FreezeActivatedTerritory(SuefRevealedTerritorySnapshot territory,
        CivilizationId seller,IReadOnlyDictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)> active,
        IReadOnlyDictionary<(CivilizationId Owner,CivilizationId Seller),ulong>? paidRates=null,
        Func<SuefPreparedLandCrossing,CivilizationId?,bool>? access=null)
        => FreezeCore(territory,seller,null,null,0U,active,paidRates,access);

    /// <summary>Experimental opening history, scoped to this physical identity
    /// and explicit inventory. Histories are shared physical resources, not
    /// seller-specific traffic. Requote from unchanged free base; never compound
    /// congestion and consolidation or mutate a previously frozen graph.
    /// Identity is checked, not an authoritative economic-cycle attestation.</summary>
    internal SuefFrozenLandFreight FreezeOpening(SuefMovementExplorationCandidate scout, CivilizationId seller,
        SuefPhysicalGeographyIdentity historyIdentity,
        IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)> congestion,
        IReadOnlyDictionary<FoundationUseConsolidationKey, uint> memory, uint groundPenaltyMicro)
    {
        ArgumentNullException.ThrowIfNull(historyIdentity);
        ArgumentNullException.ThrowIfNull(congestion);
        ArgumentNullException.ThrowIfNull(memory);
        if (historyIdentity != _topology.Identity)
            throw new ArgumentException("Foreign opening history.", nameof(historyIdentity));
        bool Valid(ulong primary, ulong secondary)
        {
            if (primary == 0UL || primary > (ulong)_topology.EdgeCount || secondary != 0UL) return false;
            var id = new PhysicalTacticalEdgeId(_topology.Identity.PhysicalParameters, new StrategicEdgeId(primary));
            return _topology.ContainsTerrestrialCrossing(id) &&
                _stock.TryGetValue(id, out var row) && row.CargoMicroAtReferenceLoad != ulong.MaxValue;
        }
        if (congestion.Any(p => p.Key.Kind != FoundationLogisticsResourceKind.GroundCrossing ||
                !Valid(p.Key.Primary, p.Key.Secondary) || p.Value.Forward != p.Value.Reverse) ||
            memory.Any(p => p.Key.Kind != FoundationUseConsolidationKind.GroundCrossing ||
                !Valid(p.Key.Primary, p.Key.Secondary) || p.Value > FoundationGroundUseConsolidationPreview.ShareScale))
            throw new ArgumentException("Invalid or foreign ground opening resource.");
        return FreezeCore(SuefRevealedTerritorySnapshot.FromScout(scout), seller, congestion, memory, groundPenaltyMicro);
    }

    private SuefFrozenLandFreight FreezeCore(SuefRevealedTerritorySnapshot territory, CivilizationId seller,
        IReadOnlyDictionary<FoundationLogisticsResourceKey, (ulong Forward, ulong Reverse)>? congestion,
        IReadOnlyDictionary<FoundationUseConsolidationKey, uint>? memory, uint groundPenaltyMicro,
        IReadOnlyDictionary<PhysicalTacticalEdgeId,(CivilizationId Owner,ulong Money)>? active=null,
        IReadOnlyDictionary<(CivilizationId Owner,CivilizationId Seller),ulong>? paidRates=null,
        Func<SuefPreparedLandCrossing,CivilizationId?,bool>? access=null)
    {
        if (!seller.IsValid) throw new ArgumentException("Valid seller required.", nameof(seller));
        var known = _topology.CaptureTerritory(territory);
        var graph = new Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>>();
        var mixedLinks = new List<FoundationSpillMixedLink>();
        var profiles = new List<FoundationLogisticsResourceProfile>();
        int quoted = 0;
        foreach (var edge in known.Crossings)
        {
            if (!_stock.TryGetValue(edge.Edge, out var row)) continue;
            if (active is not null && active.TryGetValue(edge.Edge,out var capital))
            {
                if (row.OwnershipKind!=PhysicalTransportOwnershipKind.NoInfrastructure ||
                    row.CommittedInvestmentMoneyMicro.GetValueOrDefault()!=0UL ||
                    !capital.Owner.IsValid || capital.Money==0UL)
                    throw new InvalidOperationException("SUEF capital overlay requires uninvested natural stock.");
                row=row with { OwnershipKind=PhysicalTransportOwnershipKind.Owned,
                    InfrastructureOwner=capital.Owner,CommittedInvestmentMoneyMicro=capital.Money };
            }
            if(access is not null && !access(edge,row.InfrastructureOwner))continue;
            if (row.CargoMicroAtReferenceLoad == ulong.MaxValue)
                throw new ArgumentException("Land crossing cannot have unbounded capacity.");
            ulong free = checked(2UL * FoundationPhysicalAuthoritativeTransportProjector.EffectiveUnitFreightCost(row));
            if (free == 0) throw new InvalidOperationException("Nonpositive land rate.");
            var resource = new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                edge.Edge.FineStrategicEdgeId.Value);
            profiles.Add(GroundProfile(row,0U));
            var key = FoundationUniversalUseConsolidationPreview.Finite(resource);
            uint residual = memory?.GetValueOrDefault(key, FoundationGroundUseConsolidationPreview.ShareScale)
                ?? FoundationGroundUseConsolidationPreview.ShareScale;
            ulong surcharge = congestion?.GetValueOrDefault(resource).Forward ?? 0UL;
            ulong rate = checked(FoundationUniversalUseConsolidationPreview.Quote(
                key.Kind, free, groundPenaltyMicro, residual) + surcharge);
            // Only an explicitly agreed foreign commissioned service is charged.
            // Without an agreement the existing ground crossing remains available.
            ulong toll=row.InfrastructureOwner is { } owner && owner!=seller &&
                row.CommittedInvestmentMoneyMicro.GetValueOrDefault()!=0UL
                ? checked(2UL*(paidRates?.GetValueOrDefault((owner,seller)) ?? 0UL)) : 0UL;
            if (checked(rate+toll) == ulong.MaxValue) throw new OverflowException("Reserved unreachable rate.");
            void Add(PhysicalTacticalTileId a, PhysicalTacticalTileId b)
            {
                ulong from = a.FineStrategicCellId.Value;
                if (!graph.TryGetValue(from, out var list)) graph.Add(from, list = new());
                list.Add(new(b.FineStrategicCellId.Value, edge.Edge, rate, toll, row.InfrastructureOwner));
            }
            Add(edge.A, edge.B); Add(edge.B, edge.A);
            mixedLinks.Add(new(FoundationMixedLocation.Ground(edge.A.FineStrategicCellId),
                FoundationMixedLocation.Ground(edge.B.FineStrategicCellId), FoundationMixedFreightLinkKind.Ground,
                rate, rate, row.CargoMicroAtReferenceLoad, GroundEdge: edge.Edge.FineStrategicEdgeId,
                InventoryEdge: edge.Edge, InfrastructureOwner: row.InfrastructureOwner, SellerTariffHalfMicro:toll));
            quoted++;
        }
        var binding=_topology.RecomposedBinding;
        return new(binding is null?_topology.Identity:null,seller,territory.RiverCutoffRaw,
            known.Land,graph,quoted,mixedLinks,profiles,binding);
    }
}

/// <summary>Frozen graph with no reference to mutable exploration. A new
/// capital or knowledge snapshot requires a new Freeze. No persistent
/// memoization. Existing monetary route tree serves all requested targets.</summary>
public sealed class SuefFrozenLandFreight
{
    private readonly HashSet<PhysicalTacticalTileId> _known;
    private readonly Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>> _graph;
    private readonly SuefPhysicalGeographyIdentity? _nativeIdentity;
    public SuefPhysicalGeographyIdentity Identity=>_nativeIdentity??
        throw new InvalidOperationException("Use the recomposed freight binding.");
    public SuefRecomposedGeographyBinding? RecomposedBinding {get;}
    private GoldbergParameters PhysicalParameters=>RecomposedBinding?.PhysicalParameters??Identity.PhysicalParameters;
    private int TileCount=>_nativeIdentity?.TileCount??checked((int)PhysicalParameters.StrategicCellCount);
    public CivilizationId Seller { get; }
    public long RiverCutoffRaw { get; }
    public int KnownLandCount => _known.Count;
    public int QuotedCrossingCount { get; }
    internal IReadOnlyList<PhysicalTacticalTileId> KnownLand { get; }
    internal IReadOnlyList<FoundationSpillMixedLink> MixedGroundLinks { get; }
    internal IReadOnlyList<FoundationLogisticsResourceProfile> GroundProfiles { get; }

    internal SuefFrozenLandFreight(SuefPhysicalGeographyIdentity? identity, CivilizationId seller,
        long cutoff, IReadOnlyList<PhysicalTacticalTileId> known,
        Dictionary<ulong, List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>> graph, int quoted,
        IReadOnlyList<FoundationSpillMixedLink> mixedLinks,
        IReadOnlyList<FoundationLogisticsResourceProfile> profiles,SuefRecomposedGeographyBinding? recomposedBinding=null)
    {
        if((identity is null)==(recomposedBinding is null))
            throw new ArgumentException("Exactly one physical freight identity required.");
        _nativeIdentity=identity;RecomposedBinding=recomposedBinding;Seller = seller; RiverCutoffRaw = cutoff;
        _known = known.ToHashSet(); _graph = graph; QuotedCrossingCount = quoted;
        KnownLand = Array.AsReadOnly(known.ToArray());
        MixedGroundLinks = Array.AsReadOnly(mixedLinks.ToArray());
        GroundProfiles=Array.AsReadOnly(profiles.ToArray());
    }

    internal SuefFrozenLandFreight RepriceGround(
        IReadOnlyDictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceQuote> prior,
        IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory,uint penalty)
    {
        var profiles=GroundProfiles.ToDictionary(p=>p.Resource);
        var graph=new Dictionary<ulong,List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>>();
        var links=new List<FoundationSpillMixedLink>();
        foreach(var link in MixedGroundLinks)
        {
            var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                link.GroundEdge!.Value.Value);
            var profile=profiles[resource];
            var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
            var surcharge=prior.GetValueOrDefault(resource)?.ForwardNextSurchargeHalfMicro ?? 0UL;
            ulong rate=checked(FoundationUniversalUseConsolidationPreview.Quote(key.Kind,profile.ForwardFreeHalfMicro,
                penalty,memory.GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale))+surcharge);
            if (checked(rate+link.SellerTariffHalfMicro)==ulong.MaxValue) throw new OverflowException("Reserved unreachable rate.");
            var priced=link with { AtoBHalfMicro=rate,BtoAHalfMicro=rate };
            links.Add(priced);
            void Add(FoundationMixedLocation from,FoundationMixedLocation to)
            {
                if (!graph.TryGetValue(from.Ordinal,out var list)) graph.Add(from.Ordinal,list=new());
                list.Add(new(to.Ordinal,link.InventoryEdge!.Value,rate,link.SellerTariffHalfMicro,link.InfrastructureOwner));
            }
            Add(link.A,link.B); Add(link.B,link.A);
        }
        return new(_nativeIdentity,Seller,RiverCutoffRaw,KnownLand,graph,QuotedCrossingCount,links,GroundProfiles,RecomposedBinding);
    }

    public IReadOnlyDictionary<PhysicalTacticalTileId, SuefFrozenLandRoute?> FindRoutes(
        PhysicalTacticalTileId source, IEnumerable<PhysicalTacticalTileId> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (!_known.Contains(source)) throw new ArgumentException("Unknown or non-land origin.", nameof(source));
        var ordered = targets.Distinct().OrderBy(t => t.FineStrategicCellId.Value).ToArray();
        if (ordered.Any(t => !t.IsValid || t.FineGoldbergParameters != PhysicalParameters ||
            t.FineStrategicCellId.Value > (ulong)TileCount))
            throw new ArgumentException("Foreign target.", nameof(targets));
        var tree = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(
            source.FineStrategicCellId.Value, Seller, _graph, TileCount);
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
