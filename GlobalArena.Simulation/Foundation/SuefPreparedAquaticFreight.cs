using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A finite river reference is a scale for transport work, not a maximum
// admissible vessel size, depth measurement, or second navigation cutoff.
// Both directional half-reaches share the same flow-derived capacity.
internal sealed record SuefNauticalReach(StrategicEdgeId Edge,StrategicVertexId From,StrategicVertexId To,long FlowRaw,
    ulong ReferenceCargoMicro,FoundationRiverDirectionalRate FreeRate)
{
    internal FoundationLogisticsResourceProfile Profile(FoundationRiverHalfReachKey half,uint sensitivity)
    {
        if(half.Edge!=Edge||(half.Endpoint!=From&&half.Endpoint!=To))
            throw new ArgumentException("Require a half of the quoted reach.");
        return new(new(FoundationLogisticsResourceKind.RiverHalfReach,Edge.Value,half.Endpoint.Value),
            FreeRate.DownstreamUnitCostMicro,FreeRate.UpstreamUnitCostMicro,ReferenceCargoMicro,sensitivity);
    }

    // Individual transport work in the same relative cargo unit and
    // existing quartic law. Not a second shared observation or allocation.
    internal FoundationRiverDirectionalRate RateForLoad(ulong load,uint sensitivity)
    {
        if(load==0UL)throw new ArgumentOutOfRangeException(nameof(load));
        return new(
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(FreeRate.DownstreamUnitCostMicro,
                load,ReferenceCargoMicro,sensitivity),
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(FreeRate.UpstreamUnitCostMicro,
                load,ReferenceCargoMicro,sensitivity));
    }
}

// A physical midpoint-to-midpoint leg: river positions are edge IDs,
 // not either bank's tile. A half receipt identifies the same directional
 // resource as a commercial water link. Quotation alone is not an arrival.
internal sealed record SuefNauticalHalfWork(FoundationLogisticsResourceProfile Profile,bool Downstream,ulong EffectiveHalfMicro);
internal sealed record SuefNauticalLeg(FoundationAquaticLocation From,FoundationAquaticLocation To,
    ulong FreeHalfMicro,ulong EffectiveHalfMicro,ulong DurationMicro,IReadOnlyList<SuefNauticalHalfWork> RiverHalves);

/// <summary>Detached SUEF aquatic monetary witness provider. Reuses the
/// native directed half-reach law and link contract without fabricating a
/// signed FineFirst graph. The gameplay river mask admits geometrically possible reaches;
/// thermal availability and existing procedural excess determine the quote.
/// Legacy preparations without a canonical mask retain their positive-flow domain. No ship authorization or fog
/// policy, settled port stock, tariff, autonomy, or temporal close.</summary>
public sealed class SuefPreparedAquaticFreight
{
    private readonly SuefAquaticContinuityProbe _continuity;
    private readonly SuefRetentionIntegratedCandidate _surface;
    private readonly Dictionary<StrategicEdgeId, FoundationBoundaryHydrologyEdge> _flows;
    private readonly Dictionary<StrategicEdgeId, FoundationSpillEdgeReading> _original;
    private readonly ulong _seaRate;
    public SuefPhysicalGeographyIdentity Identity { get; }
    internal ulong SeaReference => _seaRate;

    public SuefPreparedAquaticFreight(SuefRetentionIntegratedCandidate surface, ulong seaRate)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (seaRate == 0UL) throw new ArgumentOutOfRangeException(nameof(seaRate));
        _surface = surface;
        _seaRate = seaRate;
        Identity = SuefPhysicalGeographySignature.Compute(surface);
        // One raw runoff unit is the positive integer domain, NOT a
        // calibrated navigability or cartographic threshold.
        _continuity = new SuefAquaticContinuityProbe(surface, surface.ResolveRiverCutoff(1L));
        _flows = surface.GameplayRivers
            .ToDictionary(r => r.Residual.Edge, r => r.Residual);
        _original = surface.Source.Edges.ToDictionary(r => r.Flow.Edge);
    }

    // Commercial water can include lakes. Keep the current military
    // ocean/river-only domain without changing commercial admission.
    internal bool IsMilitaryWater(FoundationAquaticLocation at)
    {
        var topology=_surface.Source.World.PhysicalTopology;
        if(at.Ordinal==0UL)return false;
        if(at.Kind==FoundationAquaticLocationKind.SeaTile&&at.Ordinal<=(ulong)topology.Cells.Count)
        {
            var cell=new StrategicCellId(at.Ordinal);
            return _surface.SurfaceAt(cell)==FoundationFineSurfaceKind.OpenWater&&!_surface.IsProposedLake(cell);
        }
        return at.Kind==FoundationAquaticLocationKind.RiverEdge&&at.Ordinal<=(ulong)topology.Edges.Count&&
            QuoteReach(new StrategicEdgeId(at.Ordinal)).HasValue;
    }

    internal long ResidualFlow(StrategicEdgeId id) => _flows[id].FlowRaw;
    internal bool DownstreamAt(StrategicEdgeId id, StrategicVertexId endpoint, bool leaving)
    {
        var flow = _flows[id];
        if (endpoint != flow.From && endpoint != flow.To)
            throw new ArgumentException("Foreign river endpoint.");
        return leaving ? endpoint == flow.To : endpoint == flow.From;
    }
    internal SuefAquaticJoinObservation? ObserveJoin(FoundationAquaticLocation a, FoundationAquaticLocation b) =>
        _continuity.LinkBetween(a,b);

    public FoundationRiverDirectionalRate? QuoteReach(StrategicEdgeId id)
    {
        if (!_flows.TryGetValue(id, out var flow)) return null;
        var source = _surface.Source;
        var world = source.World;
        var edge = world.PhysicalTopology.Edges[checked((int)id.Value - 1)];
        if (!edge.IncidentCellIds.All(c => _surface.SurfaceAt(c) == FoundationFineSurfaceKind.Land))
            return null;
        long head = checked(source.SpillLevelsSumRaw[flow.From] - source.SpillLevelsSumRaw[flow.To]);
        double temperature = edge.IncidentCellIds.Sum(c => world.Tiles[checked((int)c.Value - 1)].TemperatureRaw) / 2.0;
        int availability = FoundationFineRiverThermalNavigation.AvailabilityMicro(temperature, flow.FlowRaw);
        if (availability == 0) return null;
        var hydraulic = new FoundationSpillNavigationReading(_original[id] with { Flow = flow },
            head, FoundationSpillNavigation.Suitability(flow.FlowRaw, head), FoundationFineRiverKind.River);
        var thermal = new FoundationRiverThermalReading(hydraulic, temperature,
            FoundationFineRiverThermalNavigation.FlowProtectionRaw(flow.FlowRaw), availability,
            hydraulic.SuitabilityRaw * availability / FoundationFineRiverThermalNavigation.Scale,
            FoundationFineRiverKind.River);
        var rate = FoundationRiverDirectionalFreightPreview.Quote(_seaRate, head);
        ulong extra = FoundationRiverDirectionalFreightPreview.ProceduralExcess(thermal, _seaRate);
        return new(checked(rate.DownstreamUnitCostMicro + extra), checked(rate.UpstreamUnitCostMicro + extra));
    }

    // One nautical reference for the commercial half-reach profile and
    // future individual vessel work. Noncanonical or thermally unavailable
    // reaches are not traversable even when their physical runoff is positive.
    internal SuefNauticalReach? QuoteNauticalReach(StrategicEdgeId id,long referenceFlow,ulong referenceCargo)
    {
        var rate=QuoteReach(id);
        if(!rate.HasValue)return null;
        var flow=_flows[id];
        return new(id,flow.From,flow.To,flow.FlowRaw,
            FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(flow.FlowRaw,referenceFlow,referenceCargo),rate.Value);
    }

    // Convert monetary physical resistance into time only as a ratio to
    // the existing still-water rate. The caller supplies its already
    // calibrated sea clock (naval mobility or frozen launch quality).
    // No tariff, learning discount, additional coefficient or hard load cap.
    internal SuefNauticalLeg? QuoteNauticalLeg(FoundationAquaticLocation from,FoundationAquaticLocation to,
        ulong cargo,long referenceFlow,ulong referenceCargo,uint sensitivity,ulong stillWaterDurationMicro,
        IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? priorSurcharges=null)
    {
        if(cargo==0UL||stillWaterDurationMicro==0UL)
            throw new ArgumentOutOfRangeException(nameof(cargo),"Require positive payload and still-water clock.");
        var join=ObserveJoin(from,to);
        if(join is null)return null;
        var halves=new List<SuefNauticalHalfWork>();
        ulong free=0UL,effective=0UL;
        foreach(var half in join.RiverHalves)
        {
            var reach=QuoteNauticalReach(half.Edge,referenceFlow,referenceCargo);
            if(reach is null)return null;
            var profile=reach.Profile(half,sensitivity);
            bool leaving=from.Kind==FoundationAquaticLocationKind.RiverEdge&&from.Ordinal==half.Edge.Value;
            bool downstream=DownstreamAt(half.Edge,half.Endpoint,leaving);
            ulong baseRate=downstream?profile.ForwardFreeHalfMicro:profile.ReverseFreeHalfMicro;
            var prior=priorSurcharges?.GetValueOrDefault(profile.Resource)??(0UL,0UL);
            ulong individual=FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(baseRate,cargo,
                profile.NaturalReferenceCargoMicro,sensitivity);
            ulong rate=Math.Max(individual,checked(baseRate+(downstream?prior.Item1:prior.Item2)));
            free=checked(free+baseRate);effective=checked(effective+rate);
            halves.Add(new(profile,downstream,rate));
        }
        // Each sea endpoint contributes one still-water half. Sea-only
        // movement has exactly its existing duration and no finite profile.
        ulong seaHalves=(from.Kind==FoundationAquaticLocationKind.SeaTile?1UL:0UL)+
            (to.Kind==FoundationAquaticLocationKind.SeaTile?1UL:0UL);
        ulong seaWork=checked(seaHalves*_seaRate);
        free=checked(free+seaWork);effective=checked(effective+seaWork);
        ulong reference=checked(2UL*_seaRate);
        UInt128 work=(UInt128)stillWaterDurationMicro*effective;
        ulong duration=checked((ulong)(work/reference+(work%reference==0?0U:1U)));
        return new(from,to,free,effective,duration,halves.AsReadOnly());
    }

    /// <summary>Same mixed-market link type and half-money coordinates.
    /// River half direction depends on actual junction and traversal, not
    /// on the order of a river list. No invented midpoint adjacency.</summary>
    public FoundationSpillMixedLink? QuoteWaterLink(FoundationAquaticLocation a, FoundationAquaticLocation b)
    {
        var join = _continuity.LinkBetween(a, b);
        if (join is null) return null;
        ulong? Half(FoundationAquaticLocation loc, bool leaving)
        {
            if (loc.Kind == FoundationAquaticLocationKind.SeaTile) return _seaRate;
            var id = new StrategicEdgeId(loc.Ordinal);
            var rate = QuoteReach(id);
            if (!rate.HasValue) return null;
            var flow = _flows[id];
            var endpoint = join.Junction!.Value;
            if (endpoint != flow.From && endpoint != flow.To)
                throw new InvalidOperationException("Foreign river endpoint.");
            bool downstream = leaving ? endpoint == flow.To : endpoint == flow.From;
            return downstream ? rate.Value.DownstreamUnitCostMicro : rate.Value.UpstreamUnitCostMicro;
        }
        var departA = Half(a, true); var arriveB = Half(b, false);
        var departB = Half(b, true); var arriveA = Half(a, false);
        if (!departA.HasValue || !arriveB.HasValue || !departB.HasValue || !arriveA.HasValue) return null;
        return new(FoundationMixedLocation.Water(a), FoundationMixedLocation.Water(b),
            FoundationMixedFreightLinkKind.Aquatic, checked(departA.Value + arriveB.Value),
            checked(departB.Value + arriveA.Value), ulong.MaxValue);
    }

    public FoundationSpillMixedLink? QuotePortAccess(FoundationAquaticPortQuote port)
    {
        ArgumentNullException.ThrowIfNull(port);
        if (!_continuity.IsPotentialAccess(port.Access)) return null;
        if (port.Access.Water.Kind == FoundationAquaticLocationKind.RiverEdge &&
            !QuoteReach(new StrategicEdgeId(port.Access.Water.Ordinal)).HasValue) return null;
        if (port.NaturalUnitCostMicro == 0UL || port.ReferenceConstructionMoneyMicro == 0UL ||
            port.ReferenceCargoMicro == 0UL || port.ReferenceCargoMicro == ulong.MaxValue)
            throw new ArgumentException("Positive finite terminal service required.");
        ulong cost = checked(2UL * port.EffectiveUnitCostMicro);
        return new(FoundationMixedLocation.Ground(port.Access.Land), FoundationMixedLocation.Water(port.Access.Water),
            FoundationMixedFreightLinkKind.PortAccess, cost, cost, port.ReferenceCargoMicro, PortAccess: port.Access);
    }

    /// <summary>Quote a supplied geographical voyage with exactly two
    /// independently quoted terminal services. The port quotes are explicit
    /// hypothetical inputs, not an assertion of real invested capital.
    /// Return null for unavailable water, invalid access or broken continuity.</summary>
    public FoundationSpillMixedRoute? QuoteVoyage(FoundationAquaticPortQuote entry,
        IReadOnlyList<FoundationAquaticLocation> water, FoundationAquaticPortQuote exit)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentNullException.ThrowIfNull(exit);
        ArgumentNullException.ThrowIfNull(water);
        if (entry.Access.Land == exit.Access.Land ||
            !_continuity.IsPotentialVoyage(entry.Access, water, exit.Access)) return null;
        foreach (var endpoint in new[] { entry.Access.Water, exit.Access.Water })
            if (endpoint.Kind == FoundationAquaticLocationKind.RiverEdge &&
                !QuoteReach(new StrategicEdgeId(endpoint.Ordinal)).HasValue) return null;
        var first = QuotePortAccess(entry);
        var last = QuotePortAccess(exit);
        if (first is null || last is null) return null;
        var links = new List<FoundationSpillMixedLink> { first };
        for (int i = 1; i < water.Count; i++)
        {
            var quote = QuoteWaterLink(water[i - 1], water[i]);
            if (quote is null) return null;
            links.Add(quote);
        }
        links.Add(last with { A = last.B, B = last.A });
        ulong total = links.Aggregate(0UL, (sum,l) => checked(sum + l.AtoBHalfMicro));
        return new(total, Array.AsReadOnly(links.ToArray()));
    }
}
