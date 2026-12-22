using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicitly permitted physical water adjacency. This is an input
/// to the detached graph, not a new discovery or operating authorization.</summary>
public readonly record struct SuefAdmittedWaterLink(FoundationAquaticLocation A, FoundationAquaticLocation B);

/// <summary>Immutable directed mixed quote on an explicit accessible subset.
/// Reuse the existing monetary route tree over dense internal node indices,
/// never reinterpret these indices as physical tiles or infrastructure.
/// No legacy signed graph is fabricated. Water permission is explicitly
/// supplied by caller, pending canonical discovery and vessel eligibility.
/// No maritime autonomy or authoritative temporal close yet. Seller-scoped
/// terminal tariffs may be bound by the detached opening inventory adapter.</summary>
public sealed class SuefFrozenMixedFreight
{
    private readonly Dictionary<FoundationMixedLocation, ulong> _nodes;
    private readonly FoundationMixedLocation[] _locations;
    private readonly Dictionary<ulong,List<FoundationPhysicalTradeRouteCandidatePlanner.GraphEdge>> _adj;
    private readonly Dictionary<(ulong From, ulong To), FoundationSpillMixedLink> _witnesses = new();
    private readonly Dictionary<FoundationAquaticBankAccess,(CivilizationId Owner,ulong Tariff)> _riverTitles=new();
    private readonly SuefPhysicalGeographyIdentity? _nativeIdentity;
    public SuefPhysicalGeographyIdentity Identity=>_nativeIdentity??
        throw new InvalidOperationException("Use the recomposed mixed freight binding.");
    public SuefRecomposedGeographyBinding? RecomposedBinding {get;}
    internal GoldbergParameters PhysicalParameters=>RecomposedBinding?.PhysicalParameters??Identity.PhysicalParameters;
    private int TileCount=>_nativeIdentity?.TileCount??checked((int)PhysicalParameters.StrategicCellCount);
    public CivilizationId Seller { get; }
    public IReadOnlyList<FoundationSpillMixedLink> Links { get; }
    public int LocationCount => _locations.Length;
    internal IReadOnlyList<FoundationMixedLocation> Locations => Array.AsReadOnly(_locations);

    public SuefFrozenMixedFreight(SuefFrozenLandFreight land, SuefPreparedAquaticFreight water,
        IEnumerable<FoundationAquaticPortQuote> permittedPorts,
        IEnumerable<SuefAdmittedWaterLink> permittedWaterLinks)
        : this(land, NativeIdentity(water), QuoteAquatic(water, permittedPorts, permittedWaterLinks),
            recomposedBinding:water.RecomposedBinding)
    { }

    private static SuefPhysicalGeographyIdentity? NativeIdentity(SuefPreparedAquaticFreight water)
    {
        ArgumentNullException.ThrowIfNull(water);
        return water.RecomposedBinding is null?water.Identity:null;
    }

    private static IEnumerable<FoundationSpillMixedLink> QuoteAquatic(SuefPreparedAquaticFreight water,
        IEnumerable<FoundationAquaticPortQuote> permittedPorts, IEnumerable<SuefAdmittedWaterLink> permittedWaterLinks)
    {
        ArgumentNullException.ThrowIfNull(water);
        ArgumentNullException.ThrowIfNull(permittedPorts);
        ArgumentNullException.ThrowIfNull(permittedWaterLinks);
        foreach (var port in permittedPorts)
            yield return water.QuotePortAccess(port) ?? throw new ArgumentException("Unquoted terminal.");
        foreach (var pair in permittedWaterLinks)
            yield return water.QuoteWaterLink(pair.A,pair.B) ?? throw new ArgumentException("Unquoted aquatic adjacency.");
    }

    internal SuefFrozenMixedFreight(SuefFrozenLandFreight land, SuefPhysicalGeographyIdentity? identity,
        IEnumerable<FoundationSpillMixedLink> aquaticQuotes, SuefRiverBankInventory? riverBanks=null,
        IEnumerable<FoundationMixedLocation>? stationaryWater=null,SuefRecomposedGeographyBinding? recomposedBinding=null)
    {
        ArgumentNullException.ThrowIfNull(land);
        if((identity is null)==(recomposedBinding is null)||
            land.RecomposedBinding!=recomposedBinding||
            (recomposedBinding is null&&land.Identity!=identity)||
            (riverBanks is not null&&(riverBanks.RecomposedBinding!=recomposedBinding||
                (recomposedBinding is null&&riverBanks.Identity!=identity))))
            throw new ArgumentException("Mixed providers must describe the same physical geography.");
        _nativeIdentity=identity;RecomposedBinding=recomposedBinding;Seller=land.Seller;
        var groundNodes = land.KnownLand.Select(t => FoundationMixedLocation.Ground(t.FineStrategicCellId)).ToHashSet();
        var links = land.MixedGroundLinks.ToList();
        foreach (var quote in aquaticQuotes)
        {
            if (quote.Kind == FoundationMixedFreightLinkKind.PortAccess && !groundNodes.Contains(quote.A))
                throw new ArgumentException("Unknown terminal.");
            if (quote.Kind is not (FoundationMixedFreightLinkKind.PortAccess or FoundationMixedFreightLinkKind.Aquatic))
                throw new ArgumentException("Expected aquatic service.");
            links.Add(quote);
        }
        static FoundationSpillMixedLink Canonical(FoundationSpillMixedLink l) =>
            ((int)l.A.Kind, l.A.Ordinal).CompareTo(((int)l.B.Kind, l.B.Ordinal)) <= 0 ? l :
                l with { A = l.B, B = l.A, AtoBHalfMicro = l.BtoAHalfMicro, BtoAHalfMicro = l.AtoBHalfMicro };
        var ordered = links.Select(Canonical).OrderBy(l => l.A.Kind).ThenBy(l => l.A.Ordinal)
            .ThenBy(l => l.B.Kind).ThenBy(l => l.B.Ordinal).ToArray();
        Links = Array.AsReadOnly(ordered);
        // Isolated known coastal water may have a stationary resource but
        // no navigable adjacency. Register position only, never a route.
        var stationary=stationaryWater?.ToArray() ?? Array.Empty<FoundationMixedLocation>();
        if (stationary.Any(n=>n.Kind!=FoundationMixedLocationKind.SeaTile || n.Ordinal==0UL ||
            n.Ordinal>(ulong)TileCount))
            throw new ArgumentException("Invalid stationary water position.",nameof(stationaryWater));
        _locations = groundNodes.Concat(ordered.SelectMany(l => new[] { l.A,l.B })).Concat(stationary).Distinct()
            .OrderBy(n => n.Kind).ThenBy(n => n.Ordinal).ToArray();
        _nodes = _locations.Select((n,i) => (n,Id:(ulong)i+1UL)).ToDictionary(x => x.n,x => x.Id);
        _adj = new();
        foreach (var link in ordered)
        {
            if (link.A == link.B || link.AtoBHalfMicro == 0UL || link.BtoAHalfMicro == 0UL ||
                link.AtoBHalfMicro == ulong.MaxValue || link.BtoAHalfMicro == ulong.MaxValue ||
                (link.SellerTariffHalfMicro != 0UL && !ValidatePaidService(link,riverBanks)) ||
                checked(link.AtoBHalfMicro+link.SellerTariffHalfMicro)==ulong.MaxValue ||
                checked(link.BtoAHalfMicro+link.SellerTariffHalfMicro)==ulong.MaxValue)
                throw new ArgumentException("Invalid mixed quote.");
            ulong a = _nodes[link.A], b = _nodes[link.B];
            void Add(ulong from,ulong to,ulong rate)
            {
                if (!_witnesses.TryAdd((from,to),link))
                    throw new ArgumentException("Duplicate physical adjacency.");
                if (!_adj.TryGetValue(from,out var list)) _adj.Add(from,list = new());
                // RouteFrom uses Other/rate only; Edge is not consulted.
                // Non-ground links have no transport-edge identity. Use
                // default strictly inside the search adapter, never in the
                // route witness or physical resource ledger.
                list.Add(new(to,link.InventoryEdge.GetValueOrDefault(),rate,link.SellerTariffHalfMicro,link.InfrastructureOwner));
            }
            Add(a,b,link.AtoBHalfMicro); Add(b,a,link.BtoAHalfMicro);
        }
    }

    private bool ValidatePaidService(FoundationSpillMixedLink link,SuefRiverBankInventory? riverBanks)
    {
        // Ground links originate exclusively from the frozen land provider.
        // Retain the canonical crossing identity in the existing audit receipt.
        if (link.Kind==FoundationMixedFreightLinkKind.Ground)
            return link.A.Kind==FoundationMixedLocationKind.GroundTile && link.B.Kind==FoundationMixedLocationKind.GroundTile &&
                !link.PortAccess.HasValue && link.GroundEdge.HasValue &&
                link.InventoryEdge is { IsValid:true } ground && ground.FineGoldbergParameters==PhysicalParameters &&
                ground.FineStrategicEdgeId==link.GroundEdge.Value &&
                link.InfrastructureOwner is { IsValid:true } groundOwner && groundOwner!=Seller;
        if (link.Kind!=FoundationMixedFreightLinkKind.PortAccess || link.GroundEdge.HasValue ||
            link.PortAccess is not { } access ||
            link.InfrastructureOwner is not { IsValid:true } owner || owner==Seller ||
            !MatchesTerminal(link.A,link.B,access)) return false;
        if (access.Water.Kind==FoundationAquaticLocationKind.SeaTile)
            return link.InventoryEdge is { IsValid:true } edge &&
                edge.FineGoldbergParameters==PhysicalParameters;
        if (access.Water.Kind!=FoundationAquaticLocationKind.RiverEdge || link.InventoryEdge.HasValue ||
            riverBanks?.Read(access) is not { } bank ||
            bank.Stock.Ownership!=PhysicalTransportOwnershipKind.Owned || bank.Stock.Owner!=owner ||
            checked(2UL*bank.ExternalTariffMicroPerWholeCargoUnit)!=link.SellerTariffHalfMicro)
            return false;
        return _riverTitles.TryAdd(access,(owner,link.SellerTariffHalfMicro));
    }

    private static bool MatchesTerminal(FoundationMixedLocation a,FoundationMixedLocation b,
        FoundationAquaticBankAccess access)
    {
        var ground=FoundationMixedLocation.Ground(access.Land);
        var water=FoundationMixedLocation.Water(access.Water);
        return (a==ground && b==water) || (a==water && b==ground);
    }

    // Only titles checked against an independent bank roster during graph
    // construction are admitted by the native auditor's detached entry point.
    internal bool HasRiverBankTitle(FoundationMixedDirectedStep step) =>
        step.Kind==FoundationMixedFreightLinkKind.PortAccess &&
        !step.InventoryEdge.HasValue && !step.GroundEdge.HasValue &&
        step.PortAccess is { } access && _riverTitles.TryGetValue(access,out var title) &&
        step.InfrastructureOwner==title.Owner && step.TariffHalfMicro==title.Tariff &&
        MatchesTerminal(step.From,step.To,access);

    // Exact quote membership without rescanning the frozen graph.
    internal FoundationSpillMixedLink? LinkBetween(FoundationMixedLocation from,FoundationMixedLocation to)
        =>_nodes.TryGetValue(from,out ulong a)&&_nodes.TryGetValue(to,out ulong b)
            ?_witnesses.GetValueOrDefault((a,b)):null;

    public IReadOnlyDictionary<FoundationMixedLocation,FoundationSpillMixedRoute?> FindRoutes(
        FoundationMixedLocation source, IEnumerable<FoundationMixedLocation> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);
        if (!_nodes.TryGetValue(source,out ulong start))
            throw new ArgumentException("Unknown mixed origin.",nameof(source));
        var ordered = targets.Distinct().OrderBy(t => t.Kind).ThenBy(t => t.Ordinal).ToArray();
        var tree = FoundationPhysicalTradeRouteCandidatePlanner.RouteFrom(start,Seller,_adj,_locations.Length);
        var result = new Dictionary<FoundationMixedLocation,FoundationSpillMixedRoute?>();
        foreach (var target in ordered)
        {
            if (!_nodes.TryGetValue(target,out ulong at) || tree.TotalRate[checked((int)at)] == ulong.MaxValue)
            {
                result.Add(target,null); continue;
            }
            ulong total = tree.TotalRate[checked((int)at)];
            var route = new List<FoundationSpillMixedLink>();
            ulong audited = 0UL;
            while (at != start)
            {
                ulong previous = tree.Previous[checked((int)at)];
                var link = _witnesses[(previous,at)];
                audited = checked(audited + (link.A == _locations[checked((int)previous-1)]
                    ? link.AtoBHalfMicro : link.BtoAHalfMicro) + link.SellerTariffHalfMicro);
                route.Add(link);
                at = previous;
            }
            if (total != audited) throw new InvalidOperationException("Mixed witness cost mismatch.");
            route.Reverse();
            result.Add(target,new(total,Array.AsReadOnly(route.ToArray())));
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationMixedLocation,FoundationSpillMixedRoute?>(result);
    }
}
