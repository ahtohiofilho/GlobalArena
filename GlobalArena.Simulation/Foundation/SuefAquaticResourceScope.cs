using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Detached aquatic resource scope for an explicitly admitted graph.
/// Uses existing finite profiles, directional surcharge and universal memory.
/// No authoritative settlement, vessel permission, or cross-turn cache.</summary>
internal sealed class SuefAquaticResourceScope
{
    private sealed record SuefAquaticRatePart(FoundationUseConsolidationKey MemoryKey,
        FoundationLogisticsResourceProfile? Profile, ulong FreeAB, ulong FreeBA, bool ForwardAB);
    private sealed record SuefAquaticQuotedService(FoundationSpillMixedLink Link, SuefAquaticRatePart[] Parts);
    private readonly List<SuefAquaticQuotedService> _services = new();
    private readonly Dictionary<(FoundationMixedLocation From,FoundationMixedLocation To),SuefAquaticQuotedService> _serviceIndex = new();
    private readonly Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> _profiles = new();
    private readonly Dictionary<FoundationUseConsolidationKey,ulong> _references = new();
    private readonly SuefPhysicalGeographyIdentity? _identity;
    private readonly SuefRecomposedGeographyBinding? _recomposedBinding;
    private bool Matches(SuefFrozenLandFreight land)=>land.RecomposedBinding==_recomposedBinding&&
        (_recomposedBinding is not null||land.Identity==_identity);
    private bool Matches(SuefFrozenMixedFreight graph)=>graph.RecomposedBinding==_recomposedBinding&&
        (_recomposedBinding is not null||graph.Identity==_identity);
    private readonly CivilizationId? _seller;
    private readonly SuefRiverBankInventory? _riverBanks;
    private readonly ulong _seaReference;
    private readonly FoundationLogisticsSensitivityReferences _sensitivity;
    private readonly long _referenceFlow;
    private readonly ulong _referenceCargo;
    private readonly ulong _seaLearningCargo;
    private readonly Dictionary<FoundationAquaticBankAccess,ulong> _capabilities=new();
    private readonly HashSet<FoundationAquaticBankAccess> _ownActivatedPorts=new();
    private readonly SuefPreparedAquaticFreight _waterFreight;
    private readonly bool _shorelineResources;
    internal bool UsesShorelineResources=>_shorelineResources;
    private readonly Dictionary<FoundationUseConsolidationKey,FoundationDirectAutonomyRoutePreview.SeaMeasure> _shorelineMeasures=new();
    private readonly Dictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.ShorelineResource> _shorelineContacts=new();
    internal SuefInteriorWaterTransit? Interior=>_waterFreight.Interior;
    private readonly Dictionary<FoundationAquaticBankAccess,SuefCoastalScaleQuote> _scales=new();

    internal SuefAquaticResourceScope(SuefPreparedAquaticFreight provider,
        IEnumerable<FoundationAquaticPortQuote> ports, IEnumerable<SuefAdmittedWaterLink> water,
        FoundationLogisticsSensitivityReferences sensitivity, long referenceFlow, ulong referenceCargo, ulong seaLearningCargo,
        IReadOnlyDictionary<FoundationAquaticBankAccess,FoundationSpillMixedLink>? paidPorts=null,
        CivilizationId? seller=null, SuefRiverBankInventory? riverBanks=null,
        IEnumerable<SuefCoastalScaleQuote>? coastalScales=null,bool shorelineResources=false)
    {
        _shorelineResources=shorelineResources;
        _waterFreight=provider;
        _recomposedBinding=provider.RecomposedBinding;
        _identity=_recomposedBinding is null?provider.Identity:null;
         _seaReference=provider.SeaReference;
        _sensitivity=sensitivity;
        _referenceFlow=referenceFlow;
        _referenceCargo=referenceCargo;
        _seaLearningCargo=seaLearningCargo;
        _seller=seller;
        _riverBanks=riverBanks;
        if (riverBanks is not null && (riverBanks.RecomposedBinding!=_recomposedBinding||
            (_recomposedBinding is null&&riverBanks.Identity!=_identity)))
            throw new ArgumentException("Foreign river-bank geography.",nameof(riverBanks));
        if (paidPorts is not null && seller is not { IsValid: true })
            throw new ArgumentException("Paid terminals require explicit seller scope.");
        var remainingPaid=paidPorts?.Keys.ToHashSet() ?? new HashSet<FoundationAquaticBankAccess>();
        if (seaLearningCargo == 0UL || seaLearningCargo == ulong.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(seaLearningCargo));
        _ = FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(referenceFlow,referenceFlow,referenceCargo);
        SuefAquaticRatePart Finite(FoundationLogisticsResourceProfile p, bool forward)
        {
            if (_profiles.TryGetValue(p.Resource,out var old) && old != p)
                throw new ArgumentException("Conflicting finite resource profiles.");
            _profiles[p.Resource] = p;
            var key = FoundationUniversalUseConsolidationPreview.Finite(p.Resource);
            _references[key] = p.NaturalReferenceCargoMicro;
            return new(key,p,forward ? p.ForwardFreeHalfMicro : p.ReverseFreeHalfMicro,
                forward ? p.ReverseFreeHalfMicro : p.ForwardFreeHalfMicro,forward);
        }
        void Add(FoundationSpillMixedLink link, SuefAquaticRatePart[] parts)
        {
            if (parts.Aggregate(0UL,(sum,p) => checked(sum+p.FreeAB)) != link.AtoBHalfMicro ||
                parts.Aggregate(0UL,(sum,p) => checked(sum+p.FreeBA)) != link.BtoAHalfMicro)
                throw new InvalidOperationException("Physical resource split disagrees with free quote.");
            var service = new SuefAquaticQuotedService(link,parts);
            if (!_serviceIndex.TryAdd((link.A,link.B),service) || !_serviceIndex.TryAdd((link.B,link.A),service))
                throw new ArgumentException("Duplicate aquatic service.");
            _services.Add(service);
        }
        foreach (var p in ports)
        {
            var link = provider.QuotePortAccess(p) ?? throw new ArgumentException("Unquoted port.");
            if (!_capabilities.TryAdd(p.Access,FoundationMaritimeAutonomyPreview.Capability(
                p.HypotheticalActivatedCapitalMicro,p.ReferenceConstructionMoneyMicro)))
                throw new ArgumentException("Duplicate terminal capability.");
            if(seller.HasValue&&p.HypotheticalOwner==seller&&p.HypotheticalActivatedCapitalMicro>0UL)
                _ownActivatedPorts.Add(p.Access);
            if (paidPorts is not null && paidPorts.TryGetValue(p.Access,out var paid))
            {
                if (!remainingPaid.Remove(p.Access) || paid.SellerTariffHalfMicro==0UL ||
                    paid.InfrastructureOwner!=p.HypotheticalOwner || paid.InfrastructureOwner==seller ||
                    (p.Access.Water.Kind==FoundationAquaticLocationKind.RiverEdge
                        ? paid.InventoryEdge.HasValue || riverBanks?.Read(p.Access) is not { } bank ||
                          bank.Stock.Owner!=p.HypotheticalOwner ||
                          bank.Stock.ActivatedCapitalMicro!=p.HypotheticalActivatedCapitalMicro ||
                          bank.Stock.NaturalQuote!=(p with { HypotheticalOwner=null,HypotheticalActivatedCapitalMicro=0UL }) ||
                          checked(2UL*bank.ExternalTariffMicroPerWholeCargoUnit)!=paid.SellerTariffHalfMicro
                        : paid.InventoryEdge is not { IsValid: true }) ||
                    (paid with { SellerTariffHalfMicro=0UL, InfrastructureOwner=null, InventoryEdge=null }) != link)
                    throw new ArgumentException("Paid terminal does not match physical quote.");
                link=paid;
            }
            var key = new FoundationLogisticsResourceKey(
                p.Access.Water.Kind == FoundationAquaticLocationKind.RiverEdge
                    ? FoundationLogisticsResourceKind.RiverBankAccess : FoundationLogisticsResourceKind.MaritimeAccess,
                p.Access.Land.Value,p.Access.Water.Ordinal);
            Add(link,new[] { Finite(new(key,link.AtoBHalfMicro,link.BtoAHalfMicro,p.ReferenceCargoMicro,
                sensitivity.PortMicro,p.HypotheticalActivatedCapitalMicro,p.ReferenceConstructionMoneyMicro),true) });
        }
        if (remainingPaid.Count!=0) throw new ArgumentException("Paid terminal absent from physical scope.");
        var portLinks=_services.Where(x=>x.Link.PortAccess.HasValue).ToDictionary(x=>x.Link.PortAccess!.Value,x=>x.Link);
        foreach(var stop in coastalScales ?? Enumerable.Empty<SuefCoastalScaleQuote>())
        {
            if (stop is null || seller is not { IsValid:true } || stop.Seller!=seller.Value || stop.Geography!=_identity ||
                stop.RecomposedBinding!=_recomposedBinding ||
                stop.Access.Water.Kind!=FoundationAquaticLocationKind.SeaTile ||
                stop.Resource!=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                    stop.Access.Land.Value,stop.Access.Water.Ordinal) || !stop.InventoryEdge.IsValid ||
                stop.PhysicalHalfMicro==0UL || stop.ReferenceConstructionMoneyMicro==0UL ||
                stop.ReferenceCargoMicro==0UL || stop.ReferenceCargoMicro==ulong.MaxValue ||
                stop.InfrastructureOwner==seller || (stop.TariffHalfMicro!=0UL)!=(stop.InfrastructureOwner is { IsValid:true }) ||
                !_scales.TryAdd(stop.Access,stop))
                throw new ArgumentException("Invalid or duplicate admitted coastal scale.",nameof(coastalScales));
            if (portLinks.TryGetValue(stop.Access,out var port) &&
                (port.AtoBHalfMicro!=stop.PhysicalHalfMicro || port.BtoAHalfMicro!=stop.PhysicalHalfMicro ||
                 port.SellerTariffHalfMicro!=stop.TariffHalfMicro || port.InfrastructureOwner!=stop.InfrastructureOwner ||
                 (port.InventoryEdge.HasValue && port.InventoryEdge!=stop.InventoryEdge)))
                throw new ArgumentException("Scale and transfer disagree on shared coastal price or title.",nameof(coastalScales));
            // Reuse the exact existing finite profile. Register a stop-only
            // coast without inventing a traversable port link.
            _=Finite(new(stop.Resource,stop.PhysicalHalfMicro,stop.PhysicalHalfMicro,stop.ReferenceCargoMicro,
                sensitivity.PortMicro,stop.ActivatedCapitalMicro,stop.ReferenceConstructionMoneyMicro),true);
        }
        foreach (var pair in water)
        {
            var link = provider.QuoteWaterLink(pair.A,pair.B) ?? throw new ArgumentException("Unquoted water adjacency.");
            var join = provider.ObserveJoin(pair.A,pair.B)!;
            var parts = new List<SuefAquaticRatePart>();
            foreach (var half in join.RiverHalves)
            {
                var reach=provider.QuoteCommercialReach(half.Edge,referenceFlow,referenceCargo)
                    ?? throw new InvalidOperationException("Admitted water adjacency lacks an available reach.");
                bool leaving = pair.A.Kind == FoundationAquaticLocationKind.RiverEdge && pair.A.Ordinal == half.Edge.Value;
                bool forward = provider.DownstreamAt(half.Edge,half.Endpoint,leaving);
                var part=Finite(reach.Profile(half,sensitivity.RiverMicro),forward);
                // Geometry changes carrying scale, not familiarity.
                _references[part.MemoryKey]=FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(
                    reach.FlowRaw,referenceFlow,referenceCargo);
                parts.Add(part);
            }
            if (join.OpenWaterBorder.HasValue || pair.A.Kind != pair.B.Kind)
            {
                var key = join.OpenWaterBorder.HasValue
                    ? FoundationUniversalUseConsolidationPreview.Sea(link.A,link.B)
                    : FoundationUniversalUseConsolidationPreview.MouthSea(link.A,link.B);
                _references[key] = seaLearningCargo;
                ulong ab = checked(link.AtoBHalfMicro - parts.Aggregate(0UL,(sum,p)=>checked(sum+p.FreeAB)));
                ulong ba = checked(link.BtoAHalfMicro - parts.Aggregate(0UL,(sum,p)=>checked(sum+p.FreeBA)));
                if (ab == 0UL || ab != ba) throw new InvalidOperationException("Invalid open-water component.");
                var geometric=join.OpenWaterBorder is { } border?
                    provider.OpenWaterProfile(border,referenceCargo,sensitivity.RiverMicro):null;
                if(geometric is { } profile)
                {
                    // Same ocean learning key and reference as before.
                    // Register exactly one shared finite border for both
                    // directions and all sellers; no duplicate sea charge.
                    var part=Finite(profile,true);
                    if(part.MemoryKey!=key||part.FreeAB!=ab||part.FreeBA!=ba)
                        throw new InvalidOperationException("Geometric border split disagrees with open-water quote.");
                    _references[key]=seaLearningCargo;
                    parts.Add(part);
                }
                else parts.Add(new(key,null,ab,ba,true));
            }
            Add(link,parts.ToArray());
        }
        if(shorelineResources)ApplyShorelineResources(provider.ShorelineResources());
    }

    // Transform the existing verified natural service graph rather than
    // recapturing rights, port prices, fog or capital. One implementation
    // for explicit detached construction and the shadow market adapter.
    private void ApplyShorelineResources(
        IReadOnlyDictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.ShorelineResource> shorelines)
    {
        // The upstream half of the last river edge has the same corrected
        // longitudinal gradient as its downstream half. Apply globally by
        // resource identity, even in a seller graph lacking the mouth link.
        // Retain its original transverse capacity and learning reference.
        var corrected=new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile>();
        foreach(var mouth in shorelines.Values)
        {
            if(mouth.UpstreamCorrection is not { } upstream)continue;
            var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,
                upstream.Half.Edge.Value,upstream.Half.Endpoint.Value);
            if(!_profiles.TryGetValue(resource,out var old))continue;
            var profile=old with {ForwardFreeHalfMicro=upstream.Rate.DownstreamUnitCostMicro,
                ReverseFreeHalfMicro=upstream.Rate.UpstreamUnitCostMicro};
            if(corrected.TryGetValue(resource,out var existing)&&existing!=profile)
                throw new InvalidOperationException("Conflicting corrected upstream gradient.");
            corrected[resource]=profile;
        }
        foreach(var entry in corrected)_profiles[entry.Key]=entry.Value;
        for(int index=0;index<_services.Count;index++)
        {
            var service=_services[index];
            if(!service.Parts.Any(p=>p.Profile is { } profile&&corrected.ContainsKey(profile.Resource)))continue;
            var parts=service.Parts.Select(p=>p.Profile is { } profile&&corrected.TryGetValue(profile.Resource,out var replacement)?
                p with {Profile=replacement,FreeAB=p.ForwardAB?replacement.ForwardFreeHalfMicro:replacement.ReverseFreeHalfMicro,
                    FreeBA=p.ForwardAB?replacement.ReverseFreeHalfMicro:replacement.ForwardFreeHalfMicro}:p).ToArray();
            var link=service.Link with {AtoBHalfMicro=parts.Aggregate(0UL,(sum,p)=>checked(sum+p.FreeAB)),
                BtoAHalfMicro=parts.Aggregate(0UL,(sum,p)=>checked(sum+p.FreeBA))};
            var updated=new SuefAquaticQuotedService(link,parts);
            _services[index]=updated;
            _serviceIndex[(link.A,link.B)]=updated;
            _serviceIndex[(link.B,link.A)]=updated;
        }
        for(int serviceIndex=0;serviceIndex<_services.Count;serviceIndex++)
        {
            var service=_services[serviceIndex];var link=service.Link;
            if(link.Kind!=FoundationMixedFreightLinkKind.Aquatic||
                !FoundationUniversalUseConsolidationPreview.Mouth(link.A,link.B))continue;
            var key=FoundationUniversalUseConsolidationPreview.MouthSea(link.A,link.B);
            if(!shorelines.TryGetValue((key.Primary,key.Secondary),out var resolved))continue;
            var half=resolved.Half;
            var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,
                half.Edge.Value,half.Endpoint.Value);
            if(service.Parts.Length!=2||service.Parts.Count(p=>p.Profile?.Resource==resource)!=1||
                service.Parts.Count(p=>p.Profile is null&&p.MemoryKey==key)!=1||
                _services.Any(s=>!ReferenceEquals(s,service)&&s.Parts.Any(p=>p.Profile?.Resource==resource)))
                throw new InvalidOperationException("Nonexclusive shoreline resource in verified graph.");
            var profile=_profiles[resource] with
            {
                ForwardFreeHalfMicro=resolved.Split.RiverDownHalfMicro,
                ReverseFreeHalfMicro=resolved.Split.RiverUpHalfMicro
                // Capacity and learning reference remain those of the
                // actual last reach. The ocean gate is not a river section.
            };
            _profiles[resource]=profile;
            // Keep the old flow-based learning reference and the same
            // unbounded sea familiarity key; only physical work changes.
            var parts=service.Parts.Select(p=>p.Profile is null?
                p with {FreeAB=resolved.Split.OceanHalfMicro,FreeBA=resolved.Split.OceanHalfMicro}:
                p with {Profile=profile,FreeAB=p.ForwardAB?profile.ForwardFreeHalfMicro:profile.ReverseFreeHalfMicro,
                    FreeBA=p.ForwardAB?profile.ReverseFreeHalfMicro:profile.ForwardFreeHalfMicro}).ToArray();
            bool riverFirst=link.A.Kind==FoundationMixedLocationKind.RiverEdge;
            link=link with {AtoBHalfMicro=riverFirst?resolved.Split.DownHalfMicro:resolved.Split.UpHalfMicro,
                BtoAHalfMicro=riverFirst?resolved.Split.UpHalfMicro:resolved.Split.DownHalfMicro};
            if(parts.Aggregate(0UL,(sum,p)=>checked(sum+p.FreeAB))!=link.AtoBHalfMicro||
                parts.Aggregate(0UL,(sum,p)=>checked(sum+p.FreeBA))!=link.BtoAHalfMicro)
                throw new InvalidOperationException("Shoreline physical split does not reconcile.");
            ulong d=checked((ulong)(((UInt128)(ulong)resolved.Split.OceanDistanceNumerator*
                FoundationMaritimeAutonomyPreview.DistanceScale+(ulong)resolved.Split.OceanDistanceDenominator-1)/
                (ulong)resolved.Split.OceanDistanceDenominator));
            _shorelineMeasures.Add(key,new(d,resolved.Split.OceanHalfMicro));
            _shorelineContacts.Add((key.Primary,key.Secondary),resolved);
            var replacement=new SuefAquaticQuotedService(link,parts);
            _services[serviceIndex]=replacement;
            _serviceIndex[(link.A,link.B)]=replacement;
            _serviceIndex[(link.B,link.A)]=replacement;
        }
    }

    private SuefAquaticResourceScope(SuefAquaticResourceScope source,
        IReadOnlyDictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.ShorelineResource> shorelines)
    {
        if(source._shorelineResources||source._recomposedBinding is null)
            throw new ArgumentException("Require ordinary recomposed scope.");
        _shorelineResources=true;
        _waterFreight=source._waterFreight;_identity=source._identity;_recomposedBinding=source._recomposedBinding;
        _seller=source._seller;_riverBanks=source._riverBanks;_seaReference=source._seaReference;
        _sensitivity=source._sensitivity;_referenceFlow=source._referenceFlow;
        _referenceCargo=source._referenceCargo;_seaLearningCargo=source._seaLearningCargo;
        foreach(var p in source._profiles)_profiles.Add(p.Key,p.Value);
        foreach(var p in source._references)_references.Add(p.Key,p.Value);
        foreach(var p in source._capabilities)_capabilities.Add(p.Key,p.Value);
        foreach(var p in source._scales)_scales.Add(p.Key,p.Value);
        _ownActivatedPorts.UnionWith(source._ownActivatedPorts);
        foreach(var service in source._services)
        {
            _services.Add(service);
            _serviceIndex.Add((service.Link.A,service.Link.B),service);
            _serviceIndex.Add((service.Link.B,service.Link.A),service);
        }
        ApplyShorelineResources(shorelines);
    }

    // Apply only to a freshly prepared private scope, before sharing or
    // repricing. Retain physical profiles/references for dormant history.
    internal void RestrictTerminals(Func<FoundationAquaticBankAccess,bool> allowed)
    {
        foreach(var access in _capabilities.Keys.Concat(_scales.Keys).Distinct().Where(a=>!allowed(a)).ToArray())
        {
            _capabilities.Remove(access);_scales.Remove(access);_ownActivatedPorts.Remove(access);
        }
        _services.RemoveAll(service=>
        {
            if(service.Link.PortAccess is not { } a || allowed(a))return false;
            _serviceIndex.Remove((service.Link.A,service.Link.B));
            _serviceIndex.Remove((service.Link.B,service.Link.A));
            return true;
        });
    }

    internal sealed class SuefAquaticHistory
    {
        internal SuefAquaticResourceScope Scope { get; }
        internal IReadOnlyList<FoundationLogisticsResourceQuote> Quotes { get; }
        internal IReadOnlyDictionary<FoundationUseConsolidationKey,uint> Memory { get; }
        internal SuefAquaticHistory(SuefAquaticResourceScope scope,IReadOnlyList<FoundationLogisticsResourceQuote> quotes,
            IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory)
        {
            Scope=scope; Quotes=Array.AsReadOnly(quotes.ToArray());
            Memory=new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationUseConsolidationKey,uint>(
                memory.ToDictionary(p=>p.Key,p=>p.Value));
        }
    }

    private void RequireHistory(SuefAquaticHistory? prior)
    {
        if (prior is not null && !ReferenceEquals(prior.Scope,this))
            throw new ArgumentException("History belongs to another prepared resource scope.");
    }

    private static ulong Rate(SuefAquaticRatePart part,bool ab,SuefAquaticHistory? prior,uint penalty,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceQuote>? quotes)
    {
        return ExactRate(part,ab,prior,penalty,quotes).ToUInt64();
    }

    private static FoundationWideMoney ExactRate(SuefAquaticRatePart part,bool ab,SuefAquaticHistory? prior,uint penalty,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceQuote>? quotes)
    {
        ulong free=ab?part.FreeAB:part.FreeBA;
        uint residual=prior?.Memory.GetValueOrDefault(part.MemoryKey,FoundationGroundUseConsolidationPreview.ShareScale)
            ?? FoundationGroundUseConsolidationPreview.ShareScale;
        FoundationWideMoney surcharge=default;
        if (part.Profile is { } p && quotes is not null && quotes.TryGetValue(p.Resource,out var q))
            surcharge=ab==part.ForwardAB?q.ForwardExact:q.ReverseExact;
        return new FoundationWideMoney(FoundationUniversalUseConsolidationPreview.Quote(part.MemoryKey.Kind,free,penalty,residual))+surcharge;
    }

    internal bool OwnActivatedSupplyPort(FoundationAquaticBankAccess access)
        =>_ownActivatedPorts.Contains(access)&&_capabilities.ContainsKey(access);
    internal bool IsMilitaryWater(FoundationAquaticLocation at)=>_waterFreight.IsMilitaryWater(at);

    internal IReadOnlyList<FoundationAquaticBankAccess> AdmittedPorts =>
        Array.AsReadOnly(_capabilities.Keys.OrderBy(a=>a.Land.Value).ThenBy(a=>a.Water.Kind)
            .ThenBy(a=>a.Water.Ordinal).ToArray());

    internal IReadOnlyList<SuefCoastalScaleQuote> RepriceScales(SuefAquaticHistory? prior,uint penalty)
    {
        RequireHistory(prior);
        var quotes=prior?.Quotes.ToDictionary(q=>q.Profile.Resource);
        return Array.AsReadOnly(_scales.Values.OrderBy(p=>p.Access.Land.Value).ThenBy(p=>p.Access.Water.Ordinal)
            .Select(p=>
            {
                var profile=_profiles[p.Resource];
                var part=new SuefAquaticRatePart(FoundationUniversalUseConsolidationPreview.Finite(p.Resource),
                    profile,profile.ForwardFreeHalfMicro,profile.ReverseFreeHalfMicro,true);
                return p with { PhysicalHalfMicro=Rate(part,true,prior,penalty,quotes) };
            }).ToArray());
    }

    private FoundationSpillMixedLink[] Reprice(SuefAquaticHistory? prior,uint penalty)
    {
        RequireHistory(prior);
        var quotes=prior?.Quotes.ToDictionary(q=>q.Profile.Resource);
        return _services.Select(s =>
        {
            // The native nonlinear auditor separates the mouth's ocean
            // learning surcharge from its directional river component.
            ulong mouthMemory=s.Parts.Where(p=>p.MemoryKey.Kind==FoundationUseConsolidationKind.MouthSeaHalf)
                .Aggregate(0UL,(sum,p)=>checked(sum+Rate(p,true,prior,penalty,quotes)-p.FreeAB));
            return s.Link with { AtoBHalfMicro=s.Parts.Aggregate(0UL,(sum,p)=>checked(sum+Rate(p,true,prior,penalty,quotes))),
                BtoAHalfMicro=s.Parts.Aggregate(0UL,(sum,p)=>checked(sum+Rate(p,false,prior,penalty,quotes))),
                MouthSeaConsolidationHalfMicro=mouthMemory };
        }).ToArray();
    }

    internal SuefFrozenMixedFreight Freeze(SuefFrozenLandFreight land,SuefAquaticHistory? prior,uint penalty)
    {
        if (_seller.HasValue && _seller.Value!=land.Seller) throw new ArgumentException("Foreign seller scope.");
        return new(land,_identity,Reprice(prior,penalty),_riverBanks,_scales.Values.Select(p=>p.At),_recomposedBinding);
    }

    // Exact civilian search adapter. Baseline graph links carry identity
    // and admission only, never a substitute wide physical rate. Until
    // independent exact audit and settlement are migrated, expose only
    // exact chronological search evidence, not a market opening.
    internal FoundationDirectAutonomyRoutePreview FreezeExactSearch(SuefFrozenLandFreight land,
        ulong referenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw law,
        SuefAquaticHistory? prior=null,uint penalty=0U)
        =>FreezeExactOpening(land,referenceAutonomyHalfEdges,law,prior,penalty).CreateSearch();

    internal SuefExactAutonomyOpening FreezeExactOpening(SuefFrozenLandFreight land,
        ulong referenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw law,
        SuefAquaticHistory? prior=null,uint penalty=0U,bool shorelineExperiment=false)
    {
        RequireHistory(prior);
        if(shorelineExperiment&&(_shorelineResources||prior is not null||penalty!=0U))
            throw new ArgumentException("Detached shoreline experiment cannot use legacy resource history.");
        if(!Matches(land))throw new ArgumentException("Foreign exact search geography.");
        _=FoundationMaritimeAutonomyPreview.Quote(_seaReference,0UL,referenceAutonomyHalfEdges,
            FoundationMaritimeAutonomyPreview.CapabilityScale,law);
        var graph=Freeze(land,null,0U);
        var quotes=prior?.Quotes.ToDictionary(q=>q.Profile.Resource);
        FoundationWideMoney Directed(FoundationMixedLocation from,FoundationMixedLocation to)
        {
            if(!_serviceIndex.TryGetValue((from,to),out var service))
            {
                var link=graph.LinkBetween(from,to)??throw new InvalidOperationException("Unknown exact physical adjacency.");
                if(link.Kind!=FoundationMixedFreightLinkKind.Ground)
                    throw new InvalidOperationException("Unknown exact aquatic service.");
                return new(from==link.A?link.AtoBHalfMicro:link.BtoAHalfMicro);
            }
            bool ab=from==service.Link.A;
            FoundationWideMoney sum=default;
            foreach(var part in service.Parts)sum+=ExactRate(part,ab,prior,penalty,quotes);
            return sum;
        }
        var book=Interior;
        var interior=book?.ExactPrice(prior?.Quotes??Array.Empty<FoundationLogisticsResourceQuote>());
        // Eagerly bind directed prices and terminal capability to the
        // frozen identity graph. Audit does not read mutable scope lists
        // or trust a price supplied by the frontier's witness.
        var rates=graph.Links.SelectMany(l=>new[]{(From:l.A,To:l.B),(From:l.B,To:l.A)})
            .ToDictionary(p=>(p.From,p.To),p=>Directed(p.From,p.To));
        Dictionary<FoundationSpillMixedLink,FoundationDirectAutonomyRoutePreview.SeaMeasure>? measures=null;
        if(_shorelineResources)
        {
            measures=graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Aquatic&&
                FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B))
                .Where(l=>_shorelineMeasures.ContainsKey(FoundationUniversalUseConsolidationPreview.MouthSea(l.A,l.B)))
                .ToDictionary(l=>l,l=>_shorelineMeasures[FoundationUniversalUseConsolidationPreview.MouthSea(l.A,l.B)]);
        }
        else if(shorelineExperiment)
        {
            measures=new();
            var splits=_waterFreight.ShorelineSplits();
            foreach(var link in graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Aquatic&&
                FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B)))
            {
                bool riverFirst=link.A.Kind==FoundationMixedLocationKind.RiverEdge;
                if(!splits.TryGetValue((riverFirst?link.A.Ordinal:link.B.Ordinal,
                    riverFirst?link.B.Ordinal:link.A.Ordinal),out var split))continue;
                // The existing fixed-point length unit bounds error to
                // less than one micro half-edge, without a hard cutoff.
                ulong d=checked((ulong)(((UInt128)(ulong)split.OceanDistanceNumerator*
                    FoundationMaritimeAutonomyPreview.DistanceScale+(ulong)split.OceanDistanceDenominator-1)/
                    (ulong)split.OceanDistanceDenominator));
                measures.Add(link,new(d,split.OceanHalfMicro));
                rates[(link.A,link.B)]=new(riverFirst?split.DownHalfMicro:split.UpHalfMicro);
                rates[(link.B,link.A)]=new(riverFirst?split.UpHalfMicro:split.DownHalfMicro);
            }
        }
        var ports=_shorelineResources?_capabilities.Keys.Where(k=>k.Water.Kind==FoundationAquaticLocationKind.SeaTile)
            .Select(k=>(Access:k,Contact:_waterFreight.ReadNaturalPortContact(k)))
            .Where(p=>p.Contact is not null).ToDictionary(p=>p.Access,p=>p.Contact!):null;
        Dictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.NaturalRiverContact>? directWet=null;
        if(_shorelineResources&&book is not null)
        {
            directWet=new();
            foreach(var link in graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Aquatic&&
                FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B)))
            {
                var key=FoundationUniversalUseConsolidationPreview.MouthSea(link.A,link.B);
                if(_shorelineContacts.ContainsKey((key.Primary,key.Secondary)))continue;
                var contact=_waterFreight.ReadDirectWetRiverContact(new(key.Primary),new(key.Secondary));
                if(contact is not null)directWet.Add((key.Primary,key.Secondary),contact);
            }
        }
        var shoreline=_shorelineResources&&book is not null?new SuefShorelineTransit(book,_shorelineContacts,
            prior?.Quotes??Array.Empty<FoundationLogisticsResourceQuote>(),ports,directWet):null;
        return new(this,prior,penalty,graph,_capabilities,_seaReference,referenceAutonomyHalfEdges,law,
            RepriceScales(prior,penalty),rates,book,interior,measures,shoreline);
    }

    /// <summary>Detached nonlinear opening over the same admitted resources,
    /// seller, lagged history and learning penalty as additive freight.
    /// Origin capacity remains fixed by the opening capital. No authority.</summary>
    internal SuefAutonomyOpening FreezeAutonomy(SuefFrozenLandFreight land,
        ulong referenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw law,
        SuefAquaticHistory? prior=null,uint penalty=0U)
    {
        _=FoundationMaritimeAutonomyPreview.Quote(_seaReference,0UL,referenceAutonomyHalfEdges,
            FoundationMaritimeAutonomyPreview.CapabilityScale,law);
        if(_shorelineResources)throw new InvalidOperationException("Shoreline resources require exact autonomy.");
        var graph=Freeze(land,prior,penalty);
        return new SuefAutonomyOpening(this,prior,penalty,graph,_capabilities,_seaReference,referenceAutonomyHalfEdges,law);
    }

    /// <summary>Freeze registered stop and transfer prices on the same
    /// lagged physical scope. Stop-only resources never become port links.</summary>
    internal SuefCoastalScaleOpening FreezeCoastalScales(SuefFrozenLandFreight land,
        ulong referenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw law,
        SuefAquaticHistory? prior=null,uint penalty=0U)
        => new(FreezeAutonomy(land,referenceAutonomyHalfEdges,law,prior,penalty),
            RepriceScales(prior,penalty),historyBound:true);

    internal SuefAquaticHistory NextCoastalScales(SuefCoastalScaleOpening opening,string cargoUnitCode,
        IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries,uint congestionRelaxation,uint learningRelaxation)
    {
        ArgumentNullException.ThrowIfNull(opening);
        var autonomy=opening.Autonomy;
        if (!ReferenceEquals(autonomy.Scope,this) || !opening.HistoryBound)
            throw new ArgumentException("Coastal scale opening is not bound to this resource scope.",nameof(opening));
        RequireOpening(autonomy.Graph,autonomy.Prior,autonomy.Penalty);
        var audit=FoundationMixedRouteAuditor.AuditSuefCoastalScales(opening,cargoUnitCode,deliveries);
        return ProjectNext(audit.Loads,autonomy.Prior,congestionRelaxation,learningRelaxation,audit.CoastalScaleLoads,audit.InteriorTransits);
    }

    /// <summary>Project hypothetical cargo from selected, cost-audited graph
    /// witnesses. Ground crossings remain the separate terrestrial ledger.
    /// Both directions consume the same physical resource once per traversal.</summary>
    internal SuefAquaticHistory Next(SuefFrozenMixedFreight graph,
        IEnumerable<(FoundationMixedLocation Origin, FoundationSpillMixedRoute Route,ulong Cargo)> traffic,
        SuefAquaticHistory? prior,uint penalty,uint congestionRelaxation,uint learningRelaxation)
    {
        RequireOpening(graph,prior,penalty);
        var graphLinks=graph.Links.ToHashSet();
        var traversals=new List<FoundationMixedDirectedCargoLoad>();
        foreach(var row in traffic)
        {
            if (row.Cargo==0UL) throw new ArgumentException("Positive cargo required.");
            var at=row.Origin; ulong cost=0;
            foreach(var link in row.Route.Links)
            {
                if (!graphLinks.Contains(link) || (at!=link.A && at!=link.B))
                    throw new ArgumentException("Unquoted or disconnected route witness.");
                var from=at;
                bool ab=at==link.A; at=ab?link.B:link.A;
                cost=checked(cost+(ab?link.AtoBHalfMicro:link.BtoAHalfMicro)+link.SellerTariffHalfMicro);
                // Commodity is irrelevant to the shared physical resource projection.
                traversals.Add(new(from,at,link.Kind,default,row.Cargo));
            }
            if(cost!=row.Route.CostHalfMicro) throw new ArgumentException("Route cost mismatch.");
        }
        return ProjectNext(traversals,prior,congestionRelaxation,learningRelaxation);
    }

    /// <summary>Re-audit nonlinear delivery evidence before projecting physical
    /// cargo. Never treat the market's geometry projection as additive money.</summary>
    internal SuefAquaticHistory NextAutonomy(SuefAutonomyOpening opening,string cargoUnitCode,
        IEnumerable<FoundationAutonomyDeliveryEvidence> deliveries,uint congestionRelaxation,uint learningRelaxation)
    {
        ArgumentNullException.ThrowIfNull(opening);
        if (!ReferenceEquals(opening.Scope,this))
            throw new ArgumentException("Foreign autonomy opening.",nameof(opening));
        RequireOpening(opening.Graph,opening.Prior,opening.Penalty);
        var audit=FoundationMixedRouteAuditor.AuditSuefAutonomy(opening,cargoUnitCode,deliveries);
        return ProjectNext(audit.Loads,opening.Prior,congestionRelaxation,learningRelaxation,interior:audit.InteriorTransits);
    }

    private void RequireOpening(SuefFrozenMixedFreight graph,SuefAquaticHistory? prior,uint penalty)
    {
        if(_shorelineResources)throw new InvalidOperationException("Shoreline resources require exact shared close.");
        if (!Matches(graph) || (_seller.HasValue && graph.Seller!=_seller.Value))
            throw new ArgumentException("Foreign graph or seller scope.");
        var quoted=Reprice(prior,penalty);
        bool Same(FoundationSpillMixedLink a,FoundationSpillMixedLink b) =>
            a==b || a==(b with { A=b.B,B=b.A,AtoBHalfMicro=b.BtoAHalfMicro,BtoAHalfMicro=b.AtoBHalfMicro });
        var admitted=graph.Links.Where(l=>l.Kind!=FoundationMixedFreightLinkKind.Ground)
            .SelectMany(l=>new[] { (Key:(l.A,l.B),Link:l),(Key:(l.B,l.A),Link:l) })
            .ToDictionary(p=>p.Key,p=>p.Link);
        if (admitted.Count!=2*quoted.Length || quoted.Any(q=>!admitted.TryGetValue((q.A,q.B),out var l) || !Same(l,q)))
            throw new ArgumentException("Graph does not match opening aquatic quotes.");
    }

    private SuefAquaticHistory ProjectNext(IEnumerable<FoundationMixedDirectedCargoLoad> traffic,
        SuefAquaticHistory? prior,uint congestionRelaxation,uint learningRelaxation,
        IEnumerable<FoundationCoastalScaleCargoLoad>? coastalLoads=null,
        IEnumerable<SuefInteriorWaterTransit.Receipt>? interior=null)
    {
        var loads=new Dictionary<FoundationLogisticsResourceKey,ulong>();
        var observed=new Dictionary<FoundationUseConsolidationKey,ulong>();
        Accumulate(traffic,coastalLoads,loads,observed);
        var profiles=_profiles.ToDictionary(p=>p.Key,p=>p.Value);
        foreach(var q in prior?.Quotes??Array.Empty<FoundationLogisticsResourceQuote>())
            if(q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam)profiles[q.Profile.Resource]=q.Profile;
        AccumulateInterior(interior??Array.Empty<SuefInteriorWaterTransit.Receipt>(),profiles,loads);
        var next=FoundationLogisticsResourceCongestionPreview.NextSparseExact(profiles.Values,
            loads.Select(p=>new FoundationLogisticsResourceLoad(p.Key,p.Value)),congestionRelaxation,
            prior?.Quotes.ToDictionary(q=>q.Profile.Resource,q=>(q.ForwardExact,q.ReverseExact))??new());
        var memory=FoundationUniversalUseConsolidationPreview.Next(_references,observed,
            prior?.Memory ?? new Dictionary<FoundationUseConsolidationKey,uint>(),learningRelaxation);
        return new(this,next,memory);
    }

    // Detached projection of the already replayed exact aquatic witness.
    // Same shared resource identities as NextExact, without advancing
    // learning/congestion or publishing an economic close.
    internal IReadOnlyList<FoundationLogisticsResourceLoad> ReadAuditedAquaticLoads(FoundationMixedRouteAuditResult audit)
    {
        var loads=new Dictionary<FoundationLogisticsResourceKey,ulong>();
        var observed=new Dictionary<FoundationUseConsolidationKey,ulong>();
        var profiles=new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile>();
        Accumulate(audit.Loads,audit.CoastalScaleLoads,loads,observed);
        AccumulateInterior(audit.InteriorTransits,profiles,loads);
        if(UsesShorelineResources)
            AccumulateInteriorLoads(audit.ShorelineTransits.SelectMany(r=>r.Allocation.OceanLoads),profiles,loads);
        return Array.AsReadOnly(loads.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary)
            .Select(p=>new FoundationLogisticsResourceLoad(p.Key,p.Value)).ToArray());
    }

    private void AccumulateInterior(IEnumerable<SuefInteriorWaterTransit.Receipt> receipts,
        Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> profiles,
        Dictionary<FoundationLogisticsResourceKey,ulong> loads)
    {
        if(Interior is not { } book)
        {
            if(receipts.Any())throw new ArgumentException("Interior receipts require recomposed geometry.");
            return;
        }
        AccumulateInteriorLoads(book.Project(receipts),profiles,loads);
    }

    // Both kinds of audited interior traversal consume the same natural
    // seam profile and contribute to one shared observed cargo total.
    private void AccumulateInteriorLoads(IEnumerable<SuefInteriorWaterTransit.Load> traffic,
        Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> profiles,
        Dictionary<FoundationLogisticsResourceKey,ulong> loads)
    {
        foreach(var load in traffic)
        {
            var book=Interior??throw new InvalidOperationException("Interior loads require recomposed geometry.");
            var profile=book.Profile(load,_referenceCargo,_sensitivity.RiverMicro,_seaReference);
            if(profiles.TryGetValue(profile.Resource,out var old)&&old!=profile)
                throw new InvalidOperationException("Conflicting physical seam profile.");
            profiles[profile.Resource]=profile;
            loads[profile.Resource]=checked(loads.GetValueOrDefault(profile.Resource)+load.CargoMicro);
        }
    }

    private void Accumulate(IEnumerable<FoundationMixedDirectedCargoLoad> traffic,
        IEnumerable<FoundationCoastalScaleCargoLoad>? coastalLoads,
        Dictionary<FoundationLogisticsResourceKey,ulong> loads,
        Dictionary<FoundationUseConsolidationKey,ulong> observed)
    {
        foreach(var row in traffic)
        {
            if (row.Kind==FoundationMixedFreightLinkKind.Ground) continue;
            foreach(var part in _serviceIndex[(row.From,row.To)].Parts)
            {
                observed[part.MemoryKey]=checked(observed.GetValueOrDefault(part.MemoryKey)+row.CargoMicro);
                if(part.Profile is { } p)
                    loads[p.Resource]=checked(loads.GetValueOrDefault(p.Resource)+row.CargoMicro);
            }
        }
        foreach(var row in coastalLoads ?? Enumerable.Empty<FoundationCoastalScaleCargoLoad>())
        {
            if (!_scales.TryGetValue(row.Access,out var stop) || row.CargoMicro==0UL)
                throw new InvalidOperationException("Unknown or empty audited coastal load.");
            // Provisional one-operation full cargo equivalent; add once to
            // the same key as port transfers, not to two directed traversals.
            loads[stop.Resource]=checked(loads.GetValueOrDefault(stop.Resource)+row.CargoMicro);
            var key=FoundationUniversalUseConsolidationPreview.Finite(stop.Resource);
            observed[key]=checked(observed.GetValueOrDefault(key)+row.CargoMicro);
        }
    }

    /// <summary>Fixed-roster detached cross-seller aquatic history. Physical
    /// profiles and learning references form a union, not a sum of capacities.
    /// Each opening sees only its own scope and the corresponding prior rows.
    /// Rebase preserves physical history through roster/capital changes.
    /// Canonical turn persistence remains outside this increment.</summary>
    internal sealed class Shared
    {
        private readonly Dictionary<CivilizationId,SuefAquaticResourceScope> _scopes;
        private readonly Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> _profiles=new();
        private readonly Dictionary<FoundationUseConsolidationKey,ulong> _references=new();

        private readonly Dictionary<CivilizationId,SuefFrozenLandFreight>? _land;
        private readonly uint _groundSensitivity;
        private bool ShorelineResources=>_scopes.Values.First()._shorelineResources;

        // Detached worker-market shadow. Only a verified civilian
        // capture can supply the original scopes; no new access or work.
        internal Shared ForShorelineShadow()
        {
            if(ShorelineResources||_land is null||
                _scopes.Values.Any(s=>s._recomposedBinding is null||
                    !ReferenceEquals(s._waterFreight,_scopes.Values.First()._waterFreight)))
                throw new ArgumentException("Require a common prepared civilian land and water capture.");
            var shorelines=_scopes.Values.First()._waterFreight.ShorelineResources();
            var candidate=new Shared(_scopes.ToDictionary(p=>p.Key,
                p=>new SuefAquaticResourceScope(p.Value,shorelines)),_land,_groundSensitivity);
            if(!_profiles.Keys.ToHashSet().SetEquals(candidate._profiles.Keys)||
                !_references.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary)
                    .SequenceEqual(candidate._references.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary)))
                throw new InvalidOperationException("Shadow must preserve verified resource inventory and learning references.");
            return candidate;
        }

        // Detached physical diagnostics; no new pricing or service rights.
        internal IReadOnlyList<FoundationLogisticsResourceProfile> ReadProfiles()=>Array.AsReadOnly(
            _profiles.Values.OrderBy(p=>p.Resource.Kind).ThenBy(p=>p.Resource.Primary)
                .ThenBy(p=>p.Resource.Secondary).ToArray());
        private readonly Dictionary<CivilizationId,Dictionary<(FoundationMixedLocation,FoundationMixedLocation),FoundationLogisticsResourceKey>> _groundIndex=new();

        internal Shared(IReadOnlyDictionary<CivilizationId,SuefAquaticResourceScope> scopes,
            IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight>? land=null,uint groundSensitivity=0U,
            IReadOnlyList<FoundationLogisticsResourceProfile>? militaryGroundProfiles=null,
            IReadOnlyList<FoundationLogisticsResourceProfile>? militaryCoastalProfiles=null)
        {
            ArgumentNullException.ThrowIfNull(scopes);
            _scopes=scopes.ToDictionary(p=>p.Key,p=>p.Value);
            if (_scopes.Count==0 || _scopes.Any(p=>!p.Key.IsValid || p.Value is null || p.Value._seller!=p.Key) ||
                _scopes.Values.Select(p=>(p._identity,p._recomposedBinding)).Distinct().Count()!=1 ||
                _scopes.Values.Select(p=>p._seaReference).Distinct().Count()!=1)
                throw new ArgumentException("Shared aquatic history requires one geography and explicit distinct seller scopes.",nameof(scopes));
            if(_scopes.Values.Select(s=>s._shorelineResources).Distinct().Count()!=1||
                (ShorelineResources&&(militaryGroundProfiles is {Count:>0}||militaryCoastalProfiles is {Count:>0})))
                throw new ArgumentException("Keep experimental shoreline history separate from legacy and military scopes.");
            foreach(var scope in _scopes.Values)
            {
                foreach(var p in scope._profiles)
                {
                    if (_profiles.TryGetValue(p.Key,out var old) && old!=p.Value)
                        throw new ArgumentException("Conflicting shared physical resource profiles.",nameof(scopes));
                    _profiles[p.Key]=p.Value;
                }
                foreach(var p in scope._references)
                {
                    if (_references.TryGetValue(p.Key,out ulong old) && old!=p.Value)
                        throw new ArgumentException("Conflicting shared learning references.",nameof(scopes));
                    _references[p.Key]=p.Value;
                }
            }
            if (land is null)
            {
                if(militaryGroundProfiles is {Count:>0}||militaryCoastalProfiles is {Count:>0})throw new ArgumentException("Military movement history requires integrated scope.");
                return;
            }
            if (!_scopes.Keys.ToHashSet().SetEquals(land.Keys) ||
                groundSensitivity>FoundationCapitalSensitiveCongestionPreview.SensitivityScale ||
                land.Any(p=>p.Value is null || p.Key!=p.Value.Seller || !_scopes[p.Key].Matches(p.Value)))
                throw new ArgumentException("Ground history requires matching seller and geography.",nameof(land));
            _land=land.ToDictionary(p=>p.Key,p=>p.Value);
            _groundSensitivity=groundSensitivity;
            foreach(var pair in _land)
            {
                var local=pair.Value.GroundProfiles.ToDictionary(p=>p.Resource,
                    p=>p with { PrimitiveSensitivityMicro=groundSensitivity });
                var edges=new Dictionary<(FoundationMixedLocation,FoundationMixedLocation),FoundationLogisticsResourceKey>();
                foreach(var link in pair.Value.MixedGroundLinks)
                {
                    var key=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                        link.GroundEdge!.Value.Value);
                    if (!local.TryGetValue(key,out var p) || link.AtoBHalfMicro!=p.ForwardFreeHalfMicro ||
                        link.BtoAHalfMicro!=p.ReverseFreeHalfMicro ||
                        (link.SellerTariffHalfMicro!=0UL && (p.ActivatedCapitalMoneyMicro==0UL ||
                            link.InfrastructureOwner is not { IsValid:true } owner || owner==pair.Key)))
                        throw new ArgumentException("Ground history requires unrepriced opening links.",nameof(land));
                    edges.Add((link.A,link.B),key); edges.Add((link.B,link.A),key);
                }
                if (edges.Count!=2*local.Count) throw new ArgumentException("Incomplete ground profile coverage.",nameof(land));
                _groundIndex.Add(pair.Key,edges);
                foreach(var p in local)
                {
                    if (_profiles.TryGetValue(p.Key,out var old) && old!=p.Value)
                        throw new ArgumentException("Conflicting shared ground profile.",nameof(land));
                    _profiles[p.Key]=p.Value;
                    _references[FoundationUniversalUseConsolidationPreview.Finite(p.Key)]=p.Value.NaturalReferenceCargoMicro;
                }
            }
            foreach(var p in militaryGroundProfiles??Array.Empty<FoundationLogisticsResourceProfile>())
            {
                if(p.Resource.Kind!=FoundationLogisticsResourceKind.GroundCrossing||p.PrimitiveSensitivityMicro!=groundSensitivity||
                    (_profiles.TryGetValue(p.Resource,out var old)&&old!=p))
                    throw new ArgumentException("Conflicting verified military ground profile.");
                _profiles[p.Resource]=p;
                _references[FoundationUniversalUseConsolidationPreview.Finite(p.Resource)]=p.NaturalReferenceCargoMicro;
            }
            foreach(var p in militaryCoastalProfiles??Array.Empty<FoundationLogisticsResourceProfile>())
            {
                if(p.Resource.Kind is not (FoundationLogisticsResourceKind.MaritimeAccess or FoundationLogisticsResourceKind.RiverBankAccess or FoundationLogisticsResourceKind.RiverHalfReach)||
                    _scopes.Values.Any(s=>(p.Resource.Kind==FoundationLogisticsResourceKind.RiverHalfReach?
                        s._sensitivity.RiverMicro:s._sensitivity.PortMicro)!=p.PrimitiveSensitivityMicro)||
                    (_profiles.TryGetValue(p.Resource,out var old)&&old!=p))
                    throw new ArgumentException("Conflicting verified military coastal profile.");
                _profiles[p.Resource]=p;
                _references[FoundationUniversalUseConsolidationPreview.Finite(p.Resource)]=p.NaturalReferenceCargoMicro;
            }
        }

        /// <summary>Detached sparse checkpoint, independent of seller graph
        /// object identity. Retain exact sparse surcharge magnitudes and native residual rows. Retain physical profile/reference metadata only for keys
        /// with nonzero history, so dormant resources can recover without
        /// being admitted. This is not a treasury state or save-file schema.</summary>
        internal sealed class Checkpoint
        {
            private readonly SuefPhysicalGeographyIdentity? _nativeIdentity;
            internal SuefPhysicalGeographyIdentity Identity=>_nativeIdentity??
                throw new InvalidOperationException("Use the recomposed history binding.");
            internal SuefRecomposedGeographyBinding? RecomposedBinding {get;}
            internal SuefPhysicalGeographyIdentity? NativeIdentity=>_nativeIdentity;
            internal ulong SeaReference { get; }
            internal bool ShorelineResources {get;}
            private IReadOnlyDictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)> Rows {get;}
            private IReadOnlyList<CivilizationUniversalResidual> Residuals { get; }

            // Exact detached monetary history; no new Runtime save-file fields.
            internal IReadOnlyDictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)> ReadExactSurcharges()=>Rows;
            // Legacy Runtime and military consumers must not silently
            // truncate a wide amount. This projection remains checked.
            internal IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)> ReadSurcharges() =>
                Rows.ToDictionary(r=>r.Key,r=>(r.Value.Forward.ToUInt64(),r.Value.Reverse.ToUInt64()));

            internal IReadOnlyDictionary<FoundationUseConsolidationKey,uint> ReadResiduals() =>
                Residuals.ToDictionary(r=>new FoundationUseConsolidationKey(
                    (FoundationUseConsolidationKind)r.Kind,r.Primary,r.Secondary),r=>r.ResidualMicro);
            internal IReadOnlyList<FoundationLogisticsResourceProfile> Profiles { get; }
            internal IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> References { get; }

            internal Checkpoint(History history)
            {
                var scope=history.Owner._scopes.Values.First();
                _nativeIdentity=scope._identity;RecomposedBinding=scope._recomposedBinding;
                SeaReference=scope._seaReference;
                ShorelineResources=scope._shorelineResources;
                Rows=new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)>(
                    history.Quotes.Where(q=>q.HasSurcharge).OrderBy(q=>q.Profile.Resource.Kind)
                    .ThenBy(q=>q.Profile.Resource.Primary).ThenBy(q=>q.Profile.Resource.Secondary)
                    .ToDictionary(q=>q.Profile.Resource,q=>(q.ForwardExact,q.ReverseExact)));
                Residuals=Array.AsReadOnly(history.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary)
                    .ThenBy(p=>p.Key.Secondary).Select(p=>new CivilizationUniversalResidual(
                        (byte)p.Key.Kind,p.Key.Primary,p.Key.Secondary,p.Value)).ToArray());
                Profiles=Array.AsReadOnly(history.Quotes.Where(q=>q.HasSurcharge ||
                    (q.Profile.Resource.Kind!=FoundationLogisticsResourceKind.InteriorWaterSeam&&
                    history.Memory.ContainsKey(FoundationUniversalUseConsolidationPreview.Finite(q.Profile.Resource))))
                    .Select(q=>q.Profile).OrderBy(p=>p.Resource.Kind).ThenBy(p=>p.Resource.Primary)
                    .ThenBy(p=>p.Resource.Secondary).ToArray());
                References=new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationUseConsolidationKey,ulong>(
                    history.Memory.Keys.OrderBy(k=>k.Kind).ThenBy(k=>k.Primary).ThenBy(k=>k.Secondary)
                        .ToDictionary(k=>k,k=>history.References[k]));
            }
        }

        internal sealed class History
        {
            internal Shared Owner { get; }
            internal IReadOnlyList<FoundationLogisticsResourceQuote> Quotes { get; }
            internal IReadOnlyDictionary<FoundationUseConsolidationKey,uint> Memory { get; }
            internal IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> References { get; }
            private readonly Dictionary<CivilizationId,SuefAquaticHistory> _views;
            internal History(Shared owner,IReadOnlyList<FoundationLogisticsResourceQuote> quotes,
                IReadOnlyDictionary<FoundationUseConsolidationKey,uint> memory,
                IReadOnlyDictionary<FoundationUseConsolidationKey,ulong>? references=null)
            {
                Owner=owner;
                // Retain a newly dormant actual observation for this close,
                // even if its smoothing produced no residual. The sparse
                // checkpoint still retains only nonzero history.
                Quotes=Array.AsReadOnly(quotes.Where(q=>owner._profiles.ContainsKey(q.Profile.Resource) ||
                    q.ObservedCargoMicro!=0UL ||
                    q.HasSurcharge ||
                    (q.Profile.Resource.Kind!=FoundationLogisticsResourceKind.InteriorWaterSeam&&
                    memory.ContainsKey(FoundationUniversalUseConsolidationPreview.Finite(q.Profile.Resource))))
                    .ToArray());
                Memory=new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationUseConsolidationKey,uint>(
                    memory.ToDictionary(p=>p.Key,p=>p.Value));
                References=new System.Collections.ObjectModel.ReadOnlyDictionary<FoundationUseConsolidationKey,ulong>(
                    (references ?? owner._references).Where(p=>owner._references.ContainsKey(p.Key) ||
                        Memory.ContainsKey(p.Key)).ToDictionary(p=>p.Key,p=>p.Value));
                var index=Quotes.ToDictionary(q=>q.Profile.Resource);
                // Project using local keys rather than scanning the full
                // shared union again for every civilization.
                var interior=Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam).ToArray();
                _views=owner._scopes.ToDictionary(p=>p.Key,p=>new SuefAquaticHistory(p.Value,
                    p.Value._profiles.Keys.OrderBy(k=>k.Kind).ThenBy(k=>k.Primary).ThenBy(k=>k.Secondary)
                        .Select(k=>index[k]).Concat(interior).ToArray(),
                    p.Value._references.Keys.Where(Memory.ContainsKey).ToDictionary(k=>k,k=>Memory[k])));
            }
            internal SuefAquaticHistory View(CivilizationId seller)=>_views[seller];
            internal Checkpoint CaptureCheckpoint()=>new(this);
        }

        internal sealed class Opening
        {
            internal Shared Owner { get; }
            internal History? Prior { get; }
            internal uint Penalty { get; }
            internal IReadOnlyDictionary<CivilizationId,SuefCoastalScaleOpening> Sellers { get; }
            internal Opening(Shared owner,History? prior,uint penalty,
                Dictionary<CivilizationId,SuefCoastalScaleOpening> sellers)
            {
                Owner=owner; Prior=prior; Penalty=penalty;
                Sellers=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefCoastalScaleOpening>(sellers);
            }
        }

        /// <summary>Explicit transition of a closed physical history to a
        /// new prepared roster. No time advances here. Current profiles
        /// replace old capital/free rates, absolute lagged surcharge and
        /// learning remain; dormant history is never an admitted service.
        /// Stable natural references are required within the same geography.
        /// This is detached evidence, not a canonical turn journal.</summary>
        internal History Rebase(History previous)
        {
            ArgumentNullException.ThrowIfNull(previous);
            var oldScope=previous.Owner._scopes.Values.First();
            if(oldScope._shorelineResources!=ShorelineResources)throw new ArgumentException("Incompatible shoreline history.");
            return RebasePhysical(oldScope._identity,oldScope._recomposedBinding,oldScope._seaReference,previous.Quotes,
                previous.Memory,previous.References);
        }

        /// <summary>Rebuild opening history from sparse physical memory.
        /// Previous observed cargo is not a pricing input, and is not
        /// serialized in this memory checkpoint. The next actual close
        /// computes it again. Never reconstruct rights or known territory
        /// from memory rows. No decay or calendar advance on restore.</summary>
        internal History Restore(Checkpoint checkpoint)
        {
            ArgumentNullException.ThrowIfNull(checkpoint);
            if(checkpoint.ShorelineResources!=ShorelineResources)throw new ArgumentException("Incompatible shoreline history.");
            var surcharge=checkpoint.ReadExactSurcharges();
            var memory=checkpoint.ReadResiduals();
            var old=checkpoint.Profiles.Select(p=>FoundationLogisticsResourceCongestionPreview.RebaseOpening(p)).Select(q=>
                    surcharge.TryGetValue(q.Profile.Resource,out var r)
                        ? q with { ForwardExact=r.Forward,ReverseExact=r.Reverse }
                        : q).ToArray();
            return RebasePhysical(checkpoint.NativeIdentity,checkpoint.RecomposedBinding,checkpoint.SeaReference,old,memory,checkpoint.References);
        }

        private History RebasePhysical(SuefPhysicalGeographyIdentity? identity,SuefRecomposedGeographyBinding? recomposedBinding,ulong seaReference,
            IReadOnlyList<FoundationLogisticsResourceQuote> previousQuotes,
            IReadOnlyDictionary<FoundationUseConsolidationKey,uint> previousMemory,
            IReadOnlyDictionary<FoundationUseConsolidationKey,ulong> previousReferences)
        {
            var newScope=_scopes.Values.First();
            if (identity!=newScope._identity || recomposedBinding!=newScope._recomposedBinding || seaReference!=newScope._seaReference)
                throw new ArgumentException("History belongs to a different physical preparation or sea law.");
            var old=previousQuotes.ToDictionary(q=>q.Profile.Resource);
            foreach(var p in _profiles)
            {
                if (!old.TryGetValue(p.Key,out var quote)) continue;
                var prior=quote.Profile; var current=p.Value;
                if (prior.NaturalReferenceCargoMicro!=current.NaturalReferenceCargoMicro ||
                    prior.FractionalReference!=current.FractionalReference ||
                    prior.ReferenceConstructionMoneyMicro!=current.ReferenceConstructionMoneyMicro ||
                    prior.PrimitiveSensitivityMicro!=current.PrimitiveSensitivityMicro ||
                    (prior.ActivatedCapitalMoneyMicro==current.ActivatedCapitalMoneyMicro &&
                        (prior.ForwardFreeHalfMicro!=current.ForwardFreeHalfMicro ||
                         prior.ReverseFreeHalfMicro!=current.ReverseFreeHalfMicro)))
                    throw new ArgumentException("Incompatible physical profile across openings.");
            }
            var references=previousReferences.ToDictionary(p=>p.Key,p=>p.Value);
            foreach(var p in _references)
            {
                if (references.TryGetValue(p.Key,out ulong reference) && reference!=p.Value)
                    throw new ArgumentException("Incompatible learning reference across openings.");
                references[p.Key]=p.Value;
            }
            // Recompute capacity from surviving capital, but preserve the
            // lagged absolute surcharge and learning exactly. A reduction
            // in stock is not itself an observation of cargo; only Next
            // updates congestion once from the next audited actual loads.
            var quotes=_profiles.Values.Select(p=>
                    FoundationLogisticsResourceCongestionPreview.RebaseOpening(p,old.GetValueOrDefault(p.Resource)))
                .Concat(previousQuotes.Where(q=>!_profiles.ContainsKey(q.Profile.Resource)))
                .OrderBy(q=>q.Profile.Resource.Kind).ThenBy(q=>q.Profile.Resource.Primary)
                .ThenBy(q=>q.Profile.Resource.Secondary).ToArray();
            return new(this,quotes,previousMemory,references);
        }

        // All prepared scopes must reflect the same fixed cycle policy,
        // including references for resources not yet discovered or used.
        internal void RequireCyclePolicy(SuefEconomicCyclePolicy policy)
        {
            if (ShorelineResources!=policy.ExperimentalShorelineMarket || _land is null || _groundSensitivity!=policy.Sensitivity.GroundMicro ||
                _scopes.Values.Any(s=>s._sensitivity!=policy.Sensitivity ||
                    s._referenceFlow!=policy.RiverReferenceFlowRaw ||
                    s._referenceCargo!=policy.RiverReferenceCargoMicro ||
                    s._seaLearningCargo!=policy.SeaLearningCargoMicro))
                throw new ArgumentException("Integrated resource scopes must match the fixed cycle policy.",nameof(policy));
        }

        internal Opening Freeze(IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> land,
            ulong referenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw law,History? prior=null,uint penalty=0U)
        {
            ArgumentNullException.ThrowIfNull(land);
            if (!_scopes.Keys.ToHashSet().SetEquals(land.Keys) ||
                (prior is not null && !ReferenceEquals(prior.Owner,this)))
                throw new ArgumentException("Shared opening must use its own complete roster and history.");
            if (_land is not null && _land.Any(p=>!ReferenceEquals(p.Value,land[p.Key])))
                throw new ArgumentException("Integrated opening requires its registered free ground graph.",nameof(land));
            var groundQuotes=prior?.Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing)
                .ToDictionary(q=>q.Profile.Resource) ?? new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceQuote>();
            var groundMemory=prior?.Memory ?? new Dictionary<FoundationUseConsolidationKey,uint>();
            return new(this,prior,penalty,_scopes.ToDictionary(p=>p.Key,p=>p.Value.FreezeCoastalScales(
                _land is null ? land[p.Key] : land[p.Key].RepriceGround(groundQuotes,groundMemory,penalty),
                referenceAutonomyHalfEdges,law,prior?.View(p.Key),penalty)));
        }

        // Explicit civilian-only pilot, not a new default economic cycle.
        internal sealed class ExactOpening
        {
            internal Shared Owner {get;}
            internal History? Prior {get;}
            internal uint Penalty {get;}
            internal IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> Sellers {get;}
            internal ExactOpening(Shared owner,History? prior,uint penalty,
                Dictionary<CivilizationId,SuefExactAutonomyOpening> sellers)
            {
                Owner=owner;Prior=prior;Penalty=penalty;
                Sellers=new System.Collections.ObjectModel.ReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening>(sellers);
            }
        }

        internal ExactOpening FreezeExact(IReadOnlyDictionary<CivilizationId,SuefFrozenLandFreight> land,
            ulong referenceAutonomyHalfEdges,FoundationMaritimeAutonomyLaw law,History? prior=null,uint penalty=0U)
        {
            ArgumentNullException.ThrowIfNull(land);
            if(!_scopes.Keys.ToHashSet().SetEquals(land.Keys)||(prior is not null&&!ReferenceEquals(prior.Owner,this))||
                (_land is not null&&_land.Any(p=>!ReferenceEquals(p.Value,land[p.Key]))))
                throw new ArgumentException("Exact shared opening requires its registered roster and prior.");
            var groundQuotes=prior?.Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing)
                .ToDictionary(q=>q.Profile.Resource)??new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceQuote>();
            var groundMemory=prior?.Memory??new Dictionary<FoundationUseConsolidationKey,uint>();
            return new(this,prior,penalty,_scopes.ToDictionary(p=>p.Key,p=>p.Value.FreezeExactOpening(
                _land is null?land[p.Key]:land[p.Key].RepriceGround(groundQuotes,groundMemory,penalty),
                referenceAutonomyHalfEdges,law,prior?.View(p.Key),penalty)));
        }

        // Re-audit accepted sales rather than treating all candidate
        // quotations as traffic. Idle and rejected routes contribute zero.
        internal History NextExact(ExactOpening opening,string unit,
            IReadOnlyDictionary<CivilizationId,IReadOnlyList<FoundationExactAutonomyDeliveryEvidence>> deliveries,
            uint congestionRelaxation,uint learningRelaxation,bool referenceAuditStorage=false)
        {
            if(!ReferenceEquals(opening.Owner,this)||(opening.Prior is not null&&!ReferenceEquals(opening.Prior.Owner,this))||
                !_scopes.Keys.ToHashSet().SetEquals(deliveries.Keys)||!_scopes.Keys.ToHashSet().SetEquals(opening.Sellers.Keys))
                throw new ArgumentException("Exact shared close requires every registered seller.");
            var loads=new Dictionary<FoundationLogisticsResourceKey,ulong>();
            var observed=new Dictionary<FoundationUseConsolidationKey,ulong>();
            var interiorProfiles=new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile>();
            var ordinals=new HashSet<ulong>();
            foreach(var pair in _scopes.OrderBy(p=>p.Key.Value))
            {
                var seller=pair.Key;var scope=pair.Value;var service=opening.Sellers[seller];
                if(service.UsesFractionalSea!=ShorelineResources||!ReferenceEquals(service.Scope,scope)||!ReferenceEquals(service.Prior,opening.Prior?.View(seller))||
                    service.Penalty!=opening.Penalty||service.Graph.Seller!=seller)
                    throw new ArgumentException("Foreign exact opening.");
                var rows=deliveries[seller];
                if(rows is null||rows.Any(row=>row is null||!ordinals.Add(row.DeliveryOrdinal)))
                    throw new ArgumentException("Duplicate or invalid global exact delivery ordinal.");
                var audit=FoundationMixedRouteAuditor.AuditSuefExact(service,unit,rows,referenceAuditStorage);
                if(ShorelineResources)
                    scope.AccumulateInteriorLoads(audit.ShorelineTransits.SelectMany(r=>r.Allocation.OceanLoads),
                        interiorProfiles,loads);
                AccumulateCivilian(seller,scope,audit,loads,observed,interiorProfiles);
            }
            return FinishCivilian(opening.Prior,loads,observed,interiorProfiles,congestionRelaxation,learningRelaxation);
        }

        // Detached provincial close: use the existing audited water
        // receipts and retained ground edge flows. No bilateral fine
        // sale reconstruction, second route audit, or new learning law.
        internal History NextProvincial(ExactOpening opening,SuefProvinceGroundFlowAudit flow,
            SuefProvinceFinancialClose close,uint congestionRelaxation,uint learningRelaxation)
        {
            if(_land is null||!ReferenceEquals(opening.Owner,this)||
                opening.Prior is not null&&!ReferenceEquals(opening.Prior.Owner,this)||
                flow.SourceCycle!=close.Cycle||close.Cycle==0UL||
                flow.Receipts.Any(r=>r.NetScaled.Sign<0)||
                flow.Receipts.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.FreightScaled)!=close.FreightScaled||
                flow.Receipts.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.TollScaled)!=close.TollScaled||
                flow.Receipts.Aggregate(BigInteger.Zero,(sum,r)=>sum+r.NetScaled)!=close.NetScaled)
                throw new ArgumentException("Require matching qualified provincial flow and financial close.");
            var loads=new Dictionary<FoundationLogisticsResourceKey,ulong>();
            var observed=new Dictionary<FoundationUseConsolidationKey,ulong>();
            var interiorProfiles=new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile>();
            var sellers=new HashSet<CivilizationId>();
            foreach(var audit in flow.AquaticAudits)
            {
                if(!sellers.Add(audit.Seller)||!opening.Sellers.TryGetValue(audit.Seller,out var service)||
                    !_scopes.TryGetValue(audit.Seller,out var scope)||!ReferenceEquals(service.Scope,scope)||
                    service.UsesFractionalSea!=ShorelineResources||
                    !ReferenceEquals(service.Prior,opening.Prior?.View(audit.Seller))||service.Penalty!=opening.Penalty||
                    audit.Loads.Any(l=>l.Kind==FoundationMixedFreightLinkKind.Ground))
                    throw new ArgumentException("Foreign or duplicated provincial aquatic audit.");
                if(ShorelineResources)
                    scope.AccumulateInteriorLoads(audit.ShorelineTransits.SelectMany(r=>r.Allocation.OceanLoads),
                        interiorProfiles,loads);
                AccumulateCivilian(audit.Seller,scope,audit,loads,observed,interiorProfiles);
            }
            // Resource history is shared across sellers. Retain the
            // total surviving directed cargo, not a net across sellers.
            // The physical auditor already verified seller-specific routes.
            var admitted=_groundIndex.Values.SelectMany(index=>index.Values).ToHashSet();
            foreach(var edge in flow.Edges)
            {
                var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                    edge.Edge.FineStrategicEdgeId.Value);
                if(!admitted.Contains(resource)||edge.TotalCargo==0UL||!loads.TryAdd(resource,edge.TotalCargo))
                    throw new ArgumentException("Invalid retained provincial ground resource.");
                observed.Add(FoundationUniversalUseConsolidationPreview.Finite(resource),edge.TotalCargo);
            }
            // Reconcile the two independent resource projections exactly.
            if(loads.Count!=flow.Resources.Count||flow.Resources.Select(r=>r.Resource).Distinct().Count()!=loads.Count||
                flow.Resources.Any(r=>!loads.TryGetValue(r.Resource,out var cargo)||cargo!=r.CargoMicro))
                throw new InvalidOperationException("Provincial resource memory does not reconcile to actual audited loads.");
            return FinishCivilian(opening.Prior,loads,observed,interiorProfiles,congestionRelaxation,learningRelaxation);
        }

        private void AccumulateCivilian(CivilizationId seller,SuefAquaticResourceScope scope,
            FoundationMixedRouteAuditResult audit,Dictionary<FoundationLogisticsResourceKey,ulong> loads,
            Dictionary<FoundationUseConsolidationKey,ulong> observed,
            Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> interiorProfiles)
        {
            scope.Accumulate(audit.Loads,audit.CoastalScaleLoads,loads,observed);
            scope.AccumulateInterior(audit.InteriorTransits,interiorProfiles,loads);
            if(_land is null)return;
            var index=_groundIndex[seller];
            foreach(var row in audit.Loads.Where(r=>r.Kind==FoundationMixedFreightLinkKind.Ground))
            {
                if(!index.TryGetValue((row.From,row.To),out var resource))
                    throw new InvalidOperationException("Audited ground traversal absent from registered opening.");
                loads[resource]=checked(loads.GetValueOrDefault(resource)+row.CargoMicro);
                var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
                observed[key]=checked(observed.GetValueOrDefault(key)+row.CargoMicro);
            }
        }

        private Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> ClosingProfiles(
            History? prior,Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> interiorProfiles)
        {
            var profiles=_profiles.Values.Concat(prior?.Quotes
                .Where(q=>!_profiles.ContainsKey(q.Profile.Resource)).Select(q=>q.Profile)??
                Enumerable.Empty<FoundationLogisticsResourceProfile>()).ToDictionary(p=>p.Resource);
            foreach(var p in interiorProfiles)
            {
                if(profiles.TryGetValue(p.Key,out var old)&&old!=p.Value)
                    throw new InvalidOperationException("Interior profile changed across openings.");
                profiles[p.Key]=p.Value;
            }
            return profiles;
        }

        private History FinishCivilian(History? prior,Dictionary<FoundationLogisticsResourceKey,ulong> loads,
            Dictionary<FoundationUseConsolidationKey,ulong> observed,
            Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile> interiorProfiles,
            uint congestionRelaxation,uint learningRelaxation)
        {
            var profiles=ClosingProfiles(prior,interiorProfiles);
            var references=prior?.References??_references;
            var next=FoundationLogisticsResourceCongestionPreview.NextSparseExact(profiles.Values,
                loads.Select(p=>new FoundationLogisticsResourceLoad(p.Key,p.Value)),congestionRelaxation,
                prior?.CaptureCheckpoint().ReadExactSurcharges()??
                    new Dictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)>());
            var memory=FoundationUniversalUseConsolidationPreview.Next(references,observed,
                prior?.Memory??new Dictionary<FoundationUseConsolidationKey,uint>(),learningRelaxation);
            return new(this,next,memory,references);
        }

        // Finalize only the resources touched by successful deferred arrivals.
        // Use opening memory and the provisional observed cargo, never relax
        // from the already-relaxed provisional quote.
        internal History CompleteGroundAdvances(History provisional,Checkpoint? prior,
            IReadOnlyList<SuefMilitaryGroundTraversal> arrivals,uint congestionRelaxation,uint learningRelaxation)
        {
            if(!ReferenceEquals(provisional.Owner,this))
                throw new ArgumentException("Finalization requires the original shared scope.");
            if(arrivals.Count==0)return provisional;
            var added=arrivals.GroupBy(t=>new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,
                t.Edge.FineStrategicEdgeId.Value)).ToDictionary(g=>g.Key,
                g=>g.Aggregate(0UL,(sum,t)=>checked(sum+t.CargoMicro)));
            if(arrivals.Any(t=>!_scopes.ContainsKey(t.Owner)||!t.Unit.IsValid||t.CargoMicro==0UL)||
                added.Keys.Any(k=>!_profiles.ContainsKey(k)||!_references.ContainsKey(FoundationUniversalUseConsolidationPreview.Finite(k))))
                throw new InvalidOperationException("Deferred arrival lacks its verified opening profile.");
            var old=prior?.ReadExactSurcharges();
            var oldMemory=prior?.ReadResiduals();
            var quotes=provisional.Quotes.ToDictionary(q=>q.Profile.Resource);
            var memory=provisional.Memory.ToDictionary(p=>p.Key,p=>p.Value);
            foreach(var pair in added)
            {
                var quote=quotes[pair.Key];
                var profile=quote.Profile;
                ulong load=checked(quote.ObservedCargoMicro+pair.Value);
                var previous=old?.GetValueOrDefault(pair.Key)??default;
                var updated=FoundationLogisticsResourceCongestionPreview.NextSparseExact(new[]{profile},
                    new[]{new FoundationLogisticsResourceLoad(pair.Key,load)},congestionRelaxation,
                    new Dictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)>{{pair.Key,previous}});
                quotes[pair.Key]=updated.Single();
                var key=FoundationUniversalUseConsolidationPreview.Finite(pair.Key);
                uint residual=FoundationGroundUseConsolidationPreview.NextResidualShare(
                    oldMemory?.GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale)??FoundationGroundUseConsolidationPreview.ShareScale,
                    load,_references[key],learningRelaxation);
                if(residual==FoundationGroundUseConsolidationPreview.ShareScale)memory.Remove(key);
                else memory[key]=residual;
            }
            return new(this,quotes.Values.OrderBy(q=>q.Profile.Resource.Kind).ThenBy(q=>q.Profile.Resource.Primary)
                .ThenBy(q=>q.Profile.Resource.Secondary).ToArray(),memory,provisional.References);
        }

        internal History Next(Opening opening,string cargoUnitCode,
            IReadOnlyDictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>> deliveries,
            uint congestionRelaxation,uint learningRelaxation,IReadOnlyList<SuefMilitarySeaFreight.Charge>? militaryFreight=null,
            IReadOnlyList<SuefMilitaryGroundTraversal>? groundTraversals=null,
            IReadOnlyList<SuefMilitaryCoastalTraversal>? coastalTraversals=null,
            Opening? militarySupplyOpening=null,
            IReadOnlyList<SuefMilitaryNauticalTraversal>? nauticalTraversals=null)
        {
            ArgumentNullException.ThrowIfNull(opening);
            ArgumentNullException.ThrowIfNull(deliveries);
            if (!ReferenceEquals(opening.Owner,this) ||
                (opening.Prior is not null && !ReferenceEquals(opening.Prior.Owner,this)) ||
                !_scopes.Keys.ToHashSet().SetEquals(deliveries.Keys) ||
                !_scopes.Keys.ToHashSet().SetEquals(opening.Sellers.Keys))
                throw new ArgumentException("Shared close requires every seller exactly once, including idle sellers.");
            var supplyOpening=militarySupplyOpening??opening;
            if(!ReferenceEquals(supplyOpening,opening))
            {
                // Both captures must refer to the same physical world,
                // roster, policy and preceding closed history. Differences
                // in actual terminal capital/admission are allowed.
                var source=supplyOpening.Owner;
                var left=_scopes.Values.First();var right=source._scopes.Values.First();
                if(left._identity!=right._identity||left._recomposedBinding!=right._recomposedBinding||left._seaReference!=right._seaReference||
                    left._sensitivity!=right._sensitivity||left._referenceFlow!=right._referenceFlow||
                    left._referenceCargo!=right._referenceCargo||left._seaLearningCargo!=right._seaLearningCargo||
                    !source._scopes.Keys.ToHashSet().SetEquals(_scopes.Keys)||
                    !supplyOpening.Sellers.Keys.ToHashSet().SetEquals(_scopes.Keys)||
                    supplyOpening.Penalty!=opening.Penalty||
                    (supplyOpening.Prior is null)!=(opening.Prior is null)||
                    (supplyOpening.Prior is not null&&!ReferenceEquals(supplyOpening.Prior.Owner,source)))
                    throw new ArgumentException("Foreign military procurement opening.");
                if(opening.Prior is { } closingPrior && supplyOpening.Prior is { } supplyPrior)
                {
                    var old=closingPrior.CaptureCheckpoint();var other=supplyPrior.CaptureCheckpoint();
                    static bool Same<TKey,TValue>(IReadOnlyDictionary<TKey,TValue> a,IReadOnlyDictionary<TKey,TValue> b) where TKey:notnull
                        =>a.Count==b.Count&&a.All(p=>b.TryGetValue(p.Key,out var v)&&EqualityComparer<TValue>.Default.Equals(p.Value,v));
                    if(!Same(old.ReadExactSurcharges(),other.ReadExactSurcharges())||!Same(old.ReadResiduals(),other.ReadResiduals()))
                        throw new ArgumentException("Military procurement does not share the preceding physical history.");
                }
            }
            var loads=new Dictionary<FoundationLogisticsResourceKey,ulong>();
            var observed=new Dictionary<FoundationUseConsolidationKey,ulong>();
            var interiorProfiles=new Dictionary<FoundationLogisticsResourceKey,FoundationLogisticsResourceProfile>();
            var ordinals=new HashSet<ulong>();
            foreach(var pair in _scopes.OrderBy(p=>p.Key.Value))
            {
                var seller=pair.Key; var scope=pair.Value; var service=opening.Sellers[seller];
                var autonomy=service.Autonomy;
                if (!service.HistoryBound || !ReferenceEquals(autonomy.Scope,scope) ||
                    !ReferenceEquals(autonomy.Prior,opening.Prior?.View(seller)) || autonomy.Penalty!=opening.Penalty)
                    throw new ArgumentException("Seller opening does not match shared prior.");
                scope.RequireOpening(autonomy.Graph,autonomy.Prior,autonomy.Penalty);
                var rows=deliveries[seller];
                if (rows is null || rows.Any(row=>row is null || !ordinals.Add(row.DeliveryOrdinal)))
                    throw new ArgumentException("Duplicate or invalid global delivery ordinal.");
                FoundationMixedRouteAuditResult audit;
                using(FoundationTurnProfiler.Measure("suef_history_route_audit"))
                    audit=FoundationMixedRouteAuditor.AuditSuefCoastalScales(service,cargoUnitCode,rows);
                AccumulateCivilian(seller,scope,audit,loads,observed,interiorProfiles);
            }
            // Remote military receipts use the same finite port and
            // open-sea learning keys, once per actual cargo traversal.
            foreach(var row in militaryFreight??Array.Empty<SuefMilitarySeaFreight.Charge>())
            {
                if(row.CargoMicro==0UL)continue;
                var scope=_scopes[row.Owner];
                if(row.AquaticRoute is { } route)
                {
                    if(row.Path is not null||!row.Unit.IsValid||row.GoodsMicro==0UL||
                        row.RateHalfMicro!=route.TotalHalfMicro||
                        row.BurdenScaled!=SuefMilitarySeaFreight.Burden(row.CargoMicro,row.RateHalfMicro))
                        throw new InvalidOperationException("Invalid military aquatic receipt.");
                    var service=supplyOpening.Sellers[row.Owner];
                    var supplyScope=supplyOpening.Owner._scopes[row.Owner];
                    if(!service.HistoryBound||!ReferenceEquals(service.Autonomy.Scope,supplyScope)||
                        !ReferenceEquals(service.Autonomy.Prior,supplyOpening.Prior?.View(row.Owner))||
                        service.Autonomy.Penalty!=supplyOpening.Penalty)
                        throw new InvalidOperationException("Military receipt requires its registered procurement opening.");
                    var traffic=service.Autonomy.AuditMilitaryAquaticSupply(
                        row.Anchor,route,row.Item,row.CargoMicro);
                    // Exactly the same transfer and half-reach resource
                    // accumulator used by independently audited civilian cargo.
                    supplyScope.Accumulate(traffic,null,loads,observed);
                    continue;
                }
                var path=row.Path??throw new InvalidOperationException("Missing verified sea path.");
                var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,
                    row.Anchor.FineStrategicCellId.Value,path.Water[0].FineStrategicCellId.Value);
                var portKey=FoundationUniversalUseConsolidationPreview.Finite(resource);
                if(!scope._profiles.ContainsKey(resource) || !scope._references.ContainsKey(portKey))
                    throw new InvalidOperationException("Military port is outside shared physical scope.");
                loads[resource]=checked(loads.GetValueOrDefault(resource)+row.CargoMicro);
                observed[portKey]=checked(observed.GetValueOrDefault(portKey)+row.CargoMicro);
                foreach(var key in SuefMilitarySeaFreight.SeaKeys(path))
                {
                    if(!scope._references.ContainsKey(key))throw new InvalidOperationException("Military sea crossing is outside shared physical scope.");
                    observed[key]=checked(observed.GetValueOrDefault(key)+row.CargoMicro);
                }
            }
            // Completed movement payload shares precisely the ground
            // resource and learning key already used by commercial cargo.
            foreach(var row in groundTraversals??Array.Empty<SuefMilitaryGroundTraversal>())
            {
                var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,row.Edge.FineStrategicEdgeId.Value);
                var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
                if(!_scopes.ContainsKey(row.Owner)||!row.Unit.IsValid||row.CargoMicro==0UL||
                    !_profiles.ContainsKey(resource)||!_references.ContainsKey(key))
                    throw new InvalidOperationException("Military ground traversal is outside verified shared scope.");
                loads[resource]=checked(loads.GetValueOrDefault(resource)+row.CargoMicro);
                observed[key]=checked(observed.GetValueOrDefault(key)+row.CargoMicro);
            }
            // Payload moved through the exact coastal access, in addition
            // to distinct actually delivered military maintenance cargo.
            foreach(var row in coastalTraversals??Array.Empty<SuefMilitaryCoastalTraversal>())
            {
                var resource=new FoundationLogisticsResourceKey(row.Access.Water.Kind==FoundationAquaticLocationKind.RiverEdge
                    ?FoundationLogisticsResourceKind.RiverBankAccess:FoundationLogisticsResourceKind.MaritimeAccess,
                    row.Access.Land.Value,row.Access.Water.Ordinal);
                var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
                if(row.Access.Water.Kind is not (FoundationAquaticLocationKind.SeaTile or FoundationAquaticLocationKind.RiverEdge)||!_scopes.ContainsKey(row.Owner)||
                    !row.Unit.IsValid||row.CargoMicro==0UL||!_profiles.ContainsKey(resource)||!_references.ContainsKey(key))
                    throw new InvalidOperationException("Military coastal traversal is outside verified shared scope.");
                loads[resource]=checked(loads.GetValueOrDefault(resource)+row.CargoMicro);
                observed[key]=checked(observed.GetValueOrDefault(key)+row.CargoMicro);
            }
            // Actual self-propelled navigation consumes finite half-reach
            // capacity exactly once. Like ordinary sea movement, it does
            // not count as commercial open-water learning.
            foreach(var group in (nauticalTraversals??Array.Empty<SuefMilitaryNauticalTraversal>()).GroupBy(t=>t.Unit))
            {
                var first=group.First();
                if(!first.Unit.IsValid||first.CargoMicro==0UL||!_scopes.TryGetValue(first.Owner,out var scope)||
                    first.From.Kind!=FoundationAquaticLocationKind.RiverEdge&&first.To.Kind!=FoundationAquaticLocationKind.RiverEdge||
                    group.Any(t=>t.Owner!=first.Owner||t.From!=first.From||t.To!=first.To||t.CargoMicro!=first.CargoMicro))
                    throw new InvalidOperationException("Invalid military nautical traversal.");
                var join=scope._waterFreight.ObserveJoin(first.From,first.To)
                    ??throw new InvalidOperationException("Missing nautical join.");
                var expected=join.RiverHalves.Select(h=>(Resource:new FoundationLogisticsResourceKey(
                    FoundationLogisticsResourceKind.RiverHalfReach,h.Edge.Value,h.Endpoint.Value),
                    Downstream:scope._waterFreight.DownstreamAt(h.Edge,h.Endpoint,
                        first.From.Kind==FoundationAquaticLocationKind.RiverEdge&&first.From.Ordinal==h.Edge.Value))).ToHashSet();
                if(expected.Count!=group.Count()||!expected.SetEquals(group.Select(t=>(t.Resource,t.Downstream))))
                    throw new InvalidOperationException("Duplicate or misoriented military half-reach receipt.");
                foreach(var row in group)
                {
                    var key=FoundationUniversalUseConsolidationPreview.Finite(row.Resource);
                    if(!_profiles.ContainsKey(row.Resource)||!_references.ContainsKey(key))
                        throw new InvalidOperationException("Military half-reach is outside verified shared scope.");
                    loads[row.Resource]=checked(loads.GetValueOrDefault(row.Resource)+row.CargoMicro);
                    observed[key]=checked(observed.GetValueOrDefault(key)+row.CargoMicro);
                }
            }
            // Identical finalizer for legacy and exact civilian history.
            // The existing military alternate-opening merge stays separate.
            if(ReferenceEquals(supplyOpening,opening))
                return FinishCivilian(opening.Prior,loads,observed,interiorProfiles,congestionRelaxation,learningRelaxation);
            var profiles=ClosingProfiles(opening.Prior,interiorProfiles);
            var references=opening.Prior?.References??_references;
            IReadOnlyList<FoundationLogisticsResourceQuote> next;
            {
                // Current stock sets the next capacity where it exists.
                // A used, now absent resource keeps its last verified
                // opening stock solely as dormant physical history.
                var merged=profiles;
                var refs=references.ToDictionary(p=>p.Key,p=>p.Value);
                foreach(var key in loads.Keys)
                {
                    if(!supplyOpening.Owner._profiles.TryGetValue(key,out var used))
                        continue;
                    if(merged.TryGetValue(key,out var current)&&
                        (used.NaturalReferenceCargoMicro!=current.NaturalReferenceCargoMicro||
                         used.FractionalReference!=current.FractionalReference||
                        used.ReferenceConstructionMoneyMicro!=current.ReferenceConstructionMoneyMicro||
                        used.PrimitiveSensitivityMicro!=current.PrimitiveSensitivityMicro||
                        (used.ActivatedCapitalMoneyMicro==current.ActivatedCapitalMoneyMicro&&
                         (used.ForwardFreeHalfMicro!=current.ForwardFreeHalfMicro||used.ReverseFreeHalfMicro!=current.ReverseFreeHalfMicro))))
                        throw new InvalidOperationException("Incompatible military physical stock across the turn.");
                    if(!_profiles.ContainsKey(key))merged[key]=used;
                }
                foreach(var key in observed.Keys)
                    if(supplyOpening.Owner._references.TryGetValue(key,out ulong reference))
                    {
                        if(refs.TryGetValue(key,out ulong existing)&&existing!=reference)
                            throw new InvalidOperationException("Incompatible military learning reference across the turn.");
                        refs[key]=reference;
                    }
                // Merge actual loads before the one relaxation, including
                // newly dormant resources not present in the closing prior.
                next=FoundationLogisticsResourceCongestionPreview.NextSparseExact(
                    merged.Values.OrderBy(p=>p.Resource.Kind).ThenBy(p=>p.Resource.Primary).ThenBy(p=>p.Resource.Secondary),
                    loads.Select(p=>new FoundationLogisticsResourceLoad(p.Key,p.Value)),congestionRelaxation,
                    opening.Prior?.CaptureCheckpoint().ReadExactSurcharges()??
                        new Dictionary<FoundationLogisticsResourceKey,(FoundationWideMoney Forward,FoundationWideMoney Reverse)>());
                references=refs;
            }
            var memory=FoundationUniversalUseConsolidationPreview.Next(references,observed,
                opening.Prior?.Memory ?? new Dictionary<FoundationUseConsolidationKey,uint>(),learningRelaxation);
            return new(this,next,memory,references);
        }
    }
}

/// <summary>One frozen seller graph, its admitted terminals and native
/// nonlinear search. The same inputs price and independently audit each
/// economic receipt; no caller may substitute a second graph or capability.</summary>
internal sealed class SuefAutonomyOpening
{
    private readonly FoundationDirectAutonomyRoutePreview _search;
    private readonly Dictionary<FoundationAquaticBankAccess,FoundationSpillMixedLink> _ports;
    private readonly Dictionary<FoundationAquaticBankAccess,ulong> _capabilities;
    private readonly HashSet<StrategicCellId> _ground;
    private readonly ulong _autonomy;
    private readonly FoundationMaritimeAutonomyLaw _law;
    internal SuefFrozenMixedFreight Graph { get; }
    internal SuefAquaticResourceScope Scope { get; }
    internal SuefAquaticResourceScope.SuefAquaticHistory? Prior { get; }
    internal uint Penalty { get; }
    internal ulong SeaReference { get; }
    internal Func<FoundationMixedLocation?,FoundationMixedLocation,FoundationMixedLocation,ulong>? InteriorPrice {get;}
    internal SuefAutonomyOpening(SuefAquaticResourceScope scope,
        SuefAquaticResourceScope.SuefAquaticHistory? prior,uint penalty,SuefFrozenMixedFreight graph,
        IReadOnlyDictionary<FoundationAquaticBankAccess,ulong> capabilities,
        ulong seaReference,ulong autonomy,FoundationMaritimeAutonomyLaw law)
    {
        Scope=scope; Prior=prior; Penalty=penalty;
        Graph=graph;
        SeaReference=seaReference;
        _autonomy=autonomy; _law=law;
        _ports=graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess)
            .ToDictionary(l=>l.PortAccess!.Value);
        _capabilities=capabilities.ToDictionary(p=>p.Key,p=>p.Value);
        if (!_ports.Keys.ToHashSet().SetEquals(_capabilities.Keys) ||
            _capabilities.Values.Any(f=>f<FoundationMaritimeAutonomyPreview.CapabilityScale))
            throw new ArgumentException("Capability must match admitted terminals.");
        _ground=graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
            .Select(n=>new StrategicCellId(n.Ordinal)).ToHashSet();
        var book=scope.Interior;
        InteriorPrice=book?.Price(prior?.Quotes??Array.Empty<FoundationLogisticsResourceQuote>());
        _search=new(graph.Locations,graph.Links,_ports.Keys.ToHashSet(),true,seaReference,OriginCapability,SeaQuote,
            interior:book is null?null:book.Allows,interiorPrice:InteriorPrice);
    }

    // Explicit research preview only. The ordinary market opening remains
    // continuous until stationary operations have an independent audit.
    internal SuefCoastalScaleOpening PreviewCoastalScales(IEnumerable<SuefCoastalScaleQuote> scales)
        => new(this,scales);

    internal FoundationDirectAutonomyRoutePreview CreateScaleSearch(IEnumerable<SuefCoastalScaleQuote> scales)
        => new(Graph.Locations,Graph.Links,_ports.Keys.ToHashSet(),true,SeaReference,OriginCapability,SeaQuote,scales,
            Scope.Interior is { } book?book.Allows:null,InteriorPrice);

    internal FoundationSpillMixedLink Terminal(FoundationAquaticBankAccess access) =>
        _ports.TryGetValue(access,out var port)?port:throw new InvalidOperationException("Unknown detached terminal.");
    internal ulong OriginCapability(FoundationAquaticBankAccess access) => _capabilities[access];
    internal ulong SeaQuote(ulong d,ulong f) =>
        FoundationMaritimeAutonomyPreview.Quote(SeaReference,d,_autonomy,f,_law);

    // One departure, no fictitious destination terminal or land detour.
    // Uses the exact frozen seller graph and the existing commercial
    // aquatic frontier. Blockades are explicit opening positions.
    internal SuefMilitaryAquaticSupplyRoute? FindMilitaryAquaticSupply(PhysicalTacticalTileId anchor,
        SuefMilitaryPosition target,IReadOnlySet<SuefMilitaryPosition>? blocked=null)
    {
        if(!anchor.IsValid||!target.IsValid||anchor.FineGoldbergParameters!=Graph.PhysicalParameters||
            target.Parameters!=Graph.PhysicalParameters)
            throw new ArgumentException("Foreign military supply position.");
        var destination=target.River is { } river?FoundationAquaticLocation.River(river.FineStrategicEdgeId):
            FoundationAquaticLocation.Sea(target.Tile!.Value.FineStrategicCellId);
        if(!_ground.Contains(anchor.FineStrategicCellId)||!Scope.IsMilitaryWater(destination))return null;
        FoundationAquaticLocation Water(FoundationMixedLocation n)=>n.Kind switch
        {
            FoundationMixedLocationKind.SeaTile=>FoundationAquaticLocation.Sea(new StrategicCellId(n.Ordinal)),
            FoundationMixedLocationKind.RiverEdge=>FoundationAquaticLocation.River(new StrategicEdgeId(n.Ordinal)),
            _=>throw new InvalidOperationException("Land is not an aquatic position.")
        };
        var allowed=Graph.Locations.Where(n=>n.Kind!=FoundationMixedLocationKind.GroundTile)
            .Where(n=>Scope.IsMilitaryWater(Water(n))&&
                blocked?.Contains(SuefMilitaryPosition.AtWater(target.Parameters,Water(n)))!=true).ToHashSet();
        if(!allowed.Contains(FoundationMixedLocation.Water(destination)))return null;
        var ports=_ports.Keys.Where(a=>a.Land==anchor.FineStrategicCellId&&Scope.OwnActivatedSupplyPort(a)&&
            allowed.Contains(FoundationMixedLocation.Water(a.Water))).OrderBy(a=>a.Water.Kind).ThenBy(a=>a.Water.Ordinal).ToArray();
        if(ports.Length==0)return null;
        var search=new FoundationAquaticServiceSearch(allowed.OrderBy(n=>n.Kind).ThenBy(n=>n.Ordinal).ToArray(),
            Graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Aquatic&&allowed.Contains(l.A)&&allowed.Contains(l.B)).ToArray(),
            SeaReference,_autonomy,_law,allowSeaConsolidation:true);
        SuefMilitaryAquaticSupplyRoute? winner=null;
        foreach(var port in ports)
        {
            ulong capability=OriginCapability(port);
            search.EnsureOrigin(port.Water,capability);
            if(search.Best(destination) is not { } best)continue;
            var departure=Terminal(port);
            if(departure.SellerTariffHalfMicro!=0UL)throw new InvalidOperationException("Own military launch cannot carry a foreign toll.");
            ulong access=departure.A.Kind==FoundationMixedLocationKind.GroundTile?departure.AtoBHalfMicro:departure.BtoAHalfMicro;
            ulong total=checked(access+best.TotalHalfMicro);
            if(winner is not null&&winner.TotalHalfMicro<=total)continue;
            winner=new(port,target,departure,search.Witness(destination),capability,best.DistanceHalfEdges,access,
                SeaQuote(best.DistanceHalfEdges,capability),checked(best.RiverHalfMicro-best.SeaConsolidationHalfMicro),
                best.SeaConsolidationHalfMicro);
            if(winner.TotalHalfMicro!=total)throw new InvalidOperationException("Military supply route did not reconcile.");
        }
        return winner;
    }

    // Independently reconstruct the one-terminal witness from the exact
    // frozen graph. This validates prices and resource incidence, not a
    // new route search or operational permission. Blockade/optimality
    // remain verified by the admission layer that produced the claim.
    internal IReadOnlyList<FoundationMixedDirectedCargoLoad> AuditMilitaryAquaticSupply(
        PhysicalTacticalTileId anchor,SuefMilitaryAquaticSupplyRoute route,CommodityId item,ulong cargo)
    {
        if(cargo==0UL||!anchor.IsValid||anchor.FineGoldbergParameters!=Graph.PhysicalParameters||
            !route.Destination.IsValid||route.Destination.Parameters!=anchor.FineGoldbergParameters||
            route.Origin.Land!=anchor.FineStrategicCellId||
            !Scope.OwnActivatedSupplyPort(route.Origin)||!_ports.TryGetValue(route.Origin,out var departure)||
            departure!=route.Departure||departure.SellerTariffHalfMicro!=0UL||
            OriginCapability(route.Origin)!=route.CapabilityMicro)
            throw new InvalidOperationException("Foreign or invalid military supply terminal.");
        var land=FoundationMixedLocation.Ground(route.Origin.Land);
        var at=FoundationMixedLocation.Water(route.Origin.Water);
        ulong Directed(FoundationSpillMixedLink link,FoundationMixedLocation from,FoundationMixedLocation to)
            =>link.A==from&&link.B==to?link.AtoBHalfMicro:
                link.B==from&&link.A==to?link.BtoAHalfMicro:
                throw new InvalidOperationException("Disconnected military supply quote.");
        ulong departureCost=Directed(departure,land,at);
        var rows=new List<FoundationMixedDirectedCargoLoad>{new(land,at,
            FoundationMixedFreightLinkKind.PortAccess,item,cargo)};
        bool MilitaryWater(FoundationMixedLocation location)=>location.Kind switch
        {
            FoundationMixedLocationKind.SeaTile=>Scope.IsMilitaryWater(FoundationAquaticLocation.Sea(new StrategicCellId(location.Ordinal))),
            FoundationMixedLocationKind.RiverEdge=>Scope.IsMilitaryWater(FoundationAquaticLocation.River(new StrategicEdgeId(location.Ordinal))),
            _=>false
        };
        if(!MilitaryWater(at))throw new InvalidOperationException("Invalid supply water origin.");
        var visited=new HashSet<FoundationMixedLocation>{at};
        ulong distance=0UL,riverCost=0UL,seaMemory=0UL;
        foreach(var link in route.AquaticWitness)
        {
            if(link.Kind!=FoundationMixedFreightLinkKind.Aquatic||link.SellerTariffHalfMicro!=0UL||
                (link.A!=at&&link.B!=at))
                throw new InvalidOperationException("Invalid military aquatic traversal.");
            var next=link.A==at?link.B:link.A;
            if(Graph.LinkBetween(at,next)!=link||!MilitaryWater(next)||!visited.Add(next))
                throw new InvalidOperationException("Unquoted or repeated military aquatic traversal.");
            ulong d=(at.Kind==FoundationMixedLocationKind.SeaTile?1UL:0UL)+
                (next.Kind==FoundationMixedLocationKind.SeaTile?1UL:0UL);
            ulong additive=checked(Directed(link,at,next)-d*SeaReference);
            ulong memory=d==2UL?additive:link.MouthSeaConsolidationHalfMicro;
            riverCost=checked(riverCost+additive-memory);
            seaMemory=checked(seaMemory+memory);
            distance=checked(distance+d);
            rows.Add(new(at,next,FoundationMixedFreightLinkKind.Aquatic,item,cargo));
            at=next;
        }
        var target=route.Destination.River is { } river?FoundationAquaticLocation.River(river.FineStrategicEdgeId):
            FoundationAquaticLocation.Sea(route.Destination.Tile!.Value.FineStrategicCellId);
        if(at!=FoundationMixedLocation.Water(target)||route.DepartureHalfMicro!=departureCost||
            route.SeaDistanceHalfEdges!=distance||route.SeaPhysicalHalfMicro!=SeaQuote(distance,route.CapabilityMicro)||
            route.RiverPhysicalHalfMicro!=riverCost||route.SeaConsolidationHalfMicro!=seaMemory)
            throw new InvalidOperationException("Military aquatic receipt price or destination mismatch.");
        return rows.AsReadOnly();
    }

    internal FoundationDirectAutonomySearchResult? FindRoute(StrategicCellId origin,StrategicCellId destination) =>
        FindRoutes(origin,new[]{destination})[destination];

    internal IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?> FindRoutes(
        StrategicCellId origin,IEnumerable<StrategicCellId> destinations)
        => FindKnownRoutes(_search,origin,destinations);

    internal IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?> FindKnownRoutes(
        FoundationDirectAutonomyRoutePreview search,StrategicCellId origin,IEnumerable<StrategicCellId> destinations)
    {
        ArgumentNullException.ThrowIfNull(destinations);
        if (!_ground.Contains(origin)) throw new ArgumentException("Unknown detached origin.",nameof(origin));
        var targets=destinations.Distinct().ToArray();
        var found=search.FindRoutes(origin,targets.Where(_ground.Contains));
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?>(
            targets.ToDictionary(t=>t,t=>found.GetValueOrDefault(t)));
    }
}

/// <summary>Detached initial-price stop preview bound to one seller and
/// frozen graph. Audit uses the same immutable roster, never route-supplied
/// prices or titles. Only registered openings participate in shared history and market.</summary>
internal sealed class SuefCoastalScaleOpening
{
    private readonly Dictionary<FoundationAquaticBankAccess,SuefCoastalScaleQuote> _scales;
    private readonly FoundationDirectAutonomyRoutePreview _search;
    internal SuefAutonomyOpening Autonomy { get; }
    internal bool HistoryBound { get; }

    internal SuefCoastalScaleOpening(SuefAutonomyOpening autonomy,IEnumerable<SuefCoastalScaleQuote> scales,
        bool historyBound=false)
    {
        ArgumentNullException.ThrowIfNull(autonomy);
        ArgumentNullException.ThrowIfNull(scales);
        Autonomy=autonomy;
        var rows=scales.ToArray();
        if ((!historyBound && (autonomy.Prior is not null || autonomy.Penalty!=0U)) ||
            rows.Any(p=>p is null || p.Seller!=autonomy.Graph.Seller ||
                p.RecomposedBinding!=autonomy.Graph.RecomposedBinding ||
                (autonomy.Graph.RecomposedBinding is null?p.Geography!=autonomy.Graph.Identity:p.Geography is not null) ||
                p.InfrastructureOwner==autonomy.Graph.Seller))
            throw new ArgumentException("Coastal quote must belong to this seller and physical preparation.",nameof(scales));
        if (historyBound && !rows.SequenceEqual(autonomy.Scope.RepriceScales(autonomy.Prior,autonomy.Penalty)))
            throw new ArgumentException("Coastal prices must match registered resource history.",nameof(scales));
        HistoryBound=historyBound;
        _search=autonomy.CreateScaleSearch(rows);
        _scales=rows.ToDictionary(p=>p.Access);
    }

    internal SuefCoastalScaleQuote? Read(FoundationAquaticBankAccess access)=>_scales.GetValueOrDefault(access);
    internal FoundationDirectAutonomySearchResult? FindRoute(StrategicCellId origin,StrategicCellId destination)
        =>FindRoutes(origin,new[]{destination})[destination];
    internal IReadOnlyDictionary<StrategicCellId,FoundationDirectAutonomySearchResult?> FindRoutes(
        StrategicCellId origin,IEnumerable<StrategicCellId> destinations)=>Autonomy.FindKnownRoutes(_search,origin,destinations);
}
