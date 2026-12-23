using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// A finite river reference is a scale for transport work, not a maximum
// admissible vessel size, depth measurement, or second navigation cutoff.
// Both directional half-reaches share the same flow-derived capacity.
internal sealed record SuefNauticalReach(StrategicEdgeId Edge,StrategicVertexId From,StrategicVertexId To,long FlowRaw,
    ulong ReferenceCargoMicro,FoundationRiverDirectionalRate FreeRate)
{
    internal FoundationFractionalCargo? FractionalReference {get;init;}
    internal FoundationLogisticsResourceProfile Profile(FoundationRiverHalfReachKey half,uint sensitivity)
    {
        if(half.Edge!=Edge||(half.Endpoint!=From&&half.Endpoint!=To))
            throw new ArgumentException("Require a half of the quoted reach.");
        return new(new(FoundationLogisticsResourceKind.RiverHalfReach,Edge.Value,half.Endpoint.Value),
            FreeRate.DownstreamUnitCostMicro,FreeRate.UpstreamUnitCostMicro,ReferenceCargoMicro,sensitivity)
            {FractionalReference=FractionalReference};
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
    private readonly SuefAquaticContinuityProbe? _continuity;
    private readonly SuefRetentionIntegratedCandidate? _surface;
    private readonly Dictionary<StrategicEdgeId, FoundationBoundaryHydrologyEdge>? _flows;
    private readonly Dictionary<StrategicEdgeId, FoundationSpillEdgeReading>? _original;
    private readonly SuefPreparedFaultWorld? _faultWorld;
    private readonly Lazy<SuefInteriorWaterTransit>? _interior;
    private readonly Lazy<IReadOnlyDictionary<(ulong River,ulong Water),ShorelineResource>>? _shorelineResources;
    private static readonly IReadOnlyDictionary<(ulong River,ulong Water),ShorelineResource> EmptyShorelineResources=
        new System.Collections.ObjectModel.ReadOnlyDictionary<(ulong River,ulong Water),ShorelineResource>(
            new Dictionary<(ulong River,ulong Water),ShorelineResource>());
    internal SuefInteriorWaterTransit? Interior=>_interior?.Value;
    private readonly SuefTierAquaticQuoteLab? _faultQuotes;
    private readonly SuefPhysicalGeographyIdentity? _nativeIdentity;
    private readonly ulong _seaRate;
    public SuefPhysicalGeographyIdentity Identity=>_nativeIdentity??
        throw new InvalidOperationException("Use the recomposed aquatic identity.");
    public SuefRecomposedGeographyBinding? RecomposedBinding {get;}
    internal ulong SeaReference => _seaRate;

    public SuefPreparedAquaticFreight(SuefRetentionIntegratedCandidate surface, ulong seaRate)
    {
        ArgumentNullException.ThrowIfNull(surface);
        if (seaRate == 0UL) throw new ArgumentOutOfRangeException(nameof(seaRate));
        _surface = surface;
        _seaRate = seaRate;
        _nativeIdentity = SuefPhysicalGeographySignature.Compute(surface);
        // One raw runoff unit is the positive integer domain, NOT a
        // calibrated navigability or cartographic threshold.
        _continuity = new SuefAquaticContinuityProbe(surface, surface.ResolveRiverCutoff(1L));
        _flows = surface.GameplayRivers
            .ToDictionary(r => r.Residual.Edge, r => r.Residual);
        _original = surface.Source.Edges.ToDictionary(r => r.Flow.Edge);
    }

    internal static SuefPreparedAquaticFreight FromPreparedFault(SuefPreparedFaultConsumers consumers)
    {
        ArgumentNullException.ThrowIfNull(consumers);
        return new(consumers);
    }

    private SuefPreparedAquaticFreight(SuefPreparedFaultConsumers consumers)
    {
        _faultWorld=consumers.World;_faultQuotes=consumers.Aquatic;
        _interior=new(()=>new SuefInteriorWaterTransit(consumers.World.WaterGeometry,
            consumers.World.CalibratedAquatic?.CargoPerGaWidth));
        _seaRate=_faultQuotes.SeaRate;RecomposedBinding=consumers.Binding;
        // Immutable physical geometry, not the seller's revealed graph,
        // current traffic or temporal monetary state. Prepare only when
        // a calibrated shoreline scope actually asks for the resources.
        if(_faultWorld.CalibratedAquatic is not null)_shorelineResources=new(BuildShorelineResources);
    }

    // Commercial water can include lakes. Keep the current military
    // ocean/river-only domain without changing commercial admission.
    internal bool IsMilitaryWater(FoundationAquaticLocation at)
    {
        var topology=_faultWorld?.Topology??_surface!.Source.World.PhysicalTopology;
        if(at.Ordinal==0UL)return false;
        if(at.Kind==FoundationAquaticLocationKind.SeaTile&&at.Ordinal<=(ulong)topology.Cells.Count)
        {
            var cell=new StrategicCellId(at.Ordinal);
            return _faultWorld is { } fault?
                fault.SurfaceAt(cell)==FoundationFineSurfaceKind.OpenWater&&fault.Geography.Ocean.Contains(cell):
                _surface!.SurfaceAt(cell)==FoundationFineSurfaceKind.OpenWater&&!_surface.IsProposedLake(cell);
        }
        return at.Kind==FoundationAquaticLocationKind.RiverEdge&&at.Ordinal<=(ulong)topology.Edges.Count&&
            QuoteReach(new StrategicEdgeId(at.Ordinal)).HasValue;
    }

    internal long ResidualFlow(StrategicEdgeId id) => _faultQuotes is { } fault?fault.Reaches[id].Flow:_flows![id].FlowRaw;
    internal bool DownstreamAt(StrategicEdgeId id, StrategicVertexId endpoint, bool leaving)
    {
        var (from,to)=Endpoints(id);
        if(endpoint!=from&&endpoint!=to)
            throw new ArgumentException("Foreign river endpoint.");
        return leaving?endpoint==to:endpoint==from;
    }
    private (StrategicVertexId From,StrategicVertexId To) Endpoints(StrategicEdgeId id)
        =>_faultQuotes is { } fault?(fault.Reaches[id].FromVertex,fault.Reaches[id].ToVertex):
            (_flows![id].From,_flows[id].To);

    internal SuefAquaticJoinObservation? ObserveJoin(FoundationAquaticLocation a, FoundationAquaticLocation b) =>
        _faultQuotes is { } fault?fault.ObserveJoin(a,b):_continuity!.LinkBetween(a,b);

    // Provisional common cargo scale: the existing river reference
    // cargo per one GA length unit of open-water width. This is NOT
    // a conversion from discharge to actual vessel beam or depth.
    // Preserve finite positive discrete cargo using the existing
    // reference-capacity arithmetic and its exact upward rounding.
    internal FoundationLogisticsResourceProfile? OpenWaterProfile(PhysicalTacticalEdgeId edge,ulong referenceCargo,uint sensitivity)
    {
        if(_faultWorld is not { } world)return null;
        if(edge.FineGoldbergParameters!=world.Topology.Parameters||
            !world.WaterGeometry.Borders.TryGetValue(edge.FineStrategicEdgeId,out var border)||!border.DirectPassage)
            throw new ArgumentException("Require a positive admitted geometric water border.");
        ulong capacity=world.CalibratedAquatic is { } calibration?
            SuefAquaticWidthCapacity.ForPreciseSection(border.Wet,calibration.CargoPerGaWidth):
            SuefAquaticWidthCapacity.ForWidth(border.Wet.WidthMicro,referenceCargo);
        if(capacity==0UL)throw new InvalidOperationException("Unresolved calibrated border must not be admitted.");
        ulong rate=checked(2UL*_seaRate);
        return new(new(FoundationLogisticsResourceKind.OpenWaterBorder,
            Math.Min(border.First.Value,border.Second.Value),Math.Max(border.First.Value,border.Second.Value)),
            rate,rate,capacity,sensitivity)
            {FractionalReference=world.CalibratedAquatic is { } cal?SuefAquaticWidthCapacity.ExactForSection(border.Wet,cal.CargoPerGaWidth):null};
    }

    private bool IsPotentialAccess(FoundationAquaticBankAccess access)
        =>_faultQuotes is { } fault?fault.IsPotentialAccess(access):_continuity!.IsPotentialAccess(access);

    public FoundationRiverDirectionalRate? QuoteReach(StrategicEdgeId id)
    {
        if(_faultQuotes is { } fault)return fault.Reaches.GetValueOrDefault(id)?.Rate;
        var surface=_surface??throw new InvalidOperationException("Missing native aquatic surface.");
        var flows=_flows??throw new InvalidOperationException("Missing native river inventory.");
        var original=_original??throw new InvalidOperationException("Missing native hydrology witness.");
        if (!flows.TryGetValue(id, out var flow)) return null;
        var source = surface.Source;
        var world = source.World;
        var edge = world.PhysicalTopology.Edges[checked((int)id.Value - 1)];
        if (!edge.IncidentCellIds.All(c => surface.SurfaceAt(c) == FoundationFineSurfaceKind.Land))
            return null;
        long head = checked(source.SpillLevelsSumRaw[flow.From] - source.SpillLevelsSumRaw[flow.To]);
        double temperature = edge.IncidentCellIds.Sum(c => world.Tiles[checked((int)c.Value - 1)].TemperatureRaw) / 2.0;
        int availability = FoundationFineRiverThermalNavigation.AvailabilityMicro(temperature, flow.FlowRaw);
        if (availability == 0) return null;
        var hydraulic = new FoundationSpillNavigationReading(original[id] with { Flow = flow },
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
        var (from,to)=Endpoints(id);
        long flow=ResidualFlow(id);
        return new(id,from,to,flow,
            FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(flow,referenceFlow,referenceCargo),rate.Value);
    }

    // Prepare once per explicit experimental opening, not per route
    // label. Only strict actual downstream ocean contacts with an
    // exposed continuation and conserved hydraulic partition qualify.
    internal IReadOnlyDictionary<(ulong River,ulong Water),SuefMouthDirectionalWork.ShorelineSplit> ShorelineSplits()
        =>ReadShorelineWork().ToDictionary(p=>p.Key,p=>p.Value.Split);

    private sealed record ShorelineWork(SuefMouthDirectionalWork.ShorelineSplit Split,
        FoundationRiverDirectionalRate EdgeRate);

    private IReadOnlyDictionary<(ulong River,ulong Water),ShorelineWork> ReadShorelineWork()
    {
        var result=new Dictionary<(ulong,ulong),ShorelineWork>();
        if(_faultWorld is not {CalibratedAquatic:not null} world||_faultQuotes is not { } fault)
            return result;
        foreach(var terminal in SuefRiverMouthApproach.ReadTerminals(world).Contacts)
        {
            if(!world.Geography.Ocean.Contains(terminal.Water)||!terminal.Approach.RequiresContinuation||
                SuefRiverMouthHydraulicPartition.Read(world,terminal).Geometry is not { } p||
                !fault.Reaches.TryGetValue(terminal.Edge,out var reach)||
                fault.ObserveJoin(FoundationAquaticLocation.River(terminal.Edge),
                    FoundationAquaticLocation.Sea(terminal.Water)) is null)continue;
            FoundationRiverDirectionalRate Rate(long head)
            {
                var rate=FoundationRiverDirectionalFreightPreview.Quote(_seaRate,head);
                ulong extra=FoundationRiverDirectionalFreightPreview.ProceduralExcess(reach.Flow,head,
                    reach.ThermalAvailabilityMicro,_seaRate);
                return new(checked(rate.DownstreamUnitCostMicro+extra),checked(rate.UpstreamUnitCostMicro+extra));
            }
            // One average gradient over the existing last reach and
            // exposed continuation. No independently incised river bed.
            var edgeRate=Rate(p.TotalUnitHeadSumRaw);
            result.Add((terminal.Edge.Value,terminal.Water.Value),new(
                SuefMouthDirectionalWork.SplitAtShoreline(terminal.Approach,edgeRate,edgeRate,_seaRate),
                edgeRate));
        }
        return result;
    }

    internal sealed record ShorelineResource(SuefMouthDirectionalWork.ShorelineSplit Split,
        FoundationRiverHalfReachKey Half,long LimitingWidthPico,IReadOnlyDictionary<int,long> NaturalContacts)
    {
        internal (FoundationRiverHalfReachKey Half,FoundationRiverDirectionalRate Rate)? UpstreamCorrection {get;init;}
    }

    // Reuse the existing terminal half identity only when every possible
    // join using that half is this one physical mouth. This is a global
    // physical check, independent of a seller's revealed graph.
    internal IReadOnlyDictionary<(ulong River,ulong Water),ShorelineResource> ShorelineResources()
        =>_shorelineResources?.Value??EmptyShorelineResources;

    private IReadOnlyDictionary<(ulong River,ulong Water),ShorelineResource> BuildShorelineResources()
    {
        var result=new Dictionary<(ulong,ulong),ShorelineResource>();
        if(_faultWorld is not {CalibratedAquatic:not null} world||_faultQuotes is not { } fault)
            return EmptyShorelineResources;
        var splits=ReadShorelineWork();
        foreach(var terminal in SuefRiverMouthApproach.ReadTerminals(world).Contacts)
        {
            var key=(terminal.Edge.Value,terminal.Water.Value);
            if(!splits.TryGetValue(key,out var split))continue;
            var reach=fault.Reaches[terminal.Edge];
            var half=new FoundationRiverHalfReachKey(terminal.Edge,reach.ToVertex);
            var river=FoundationAquaticLocation.River(terminal.Edge);
            var water=FoundationAquaticLocation.Sea(terminal.Water);
            if(fault.ObserveJoin(river,water) is not { } join||!join.RiverHalves.Contains(half))continue;
            var vertex=world.Topology.Vertices[checked((int)reach.ToVertex.Value-1)];
            var other=vertex.IncidentEdgeIds.Select(FoundationAquaticLocation.River)
                .Concat(vertex.IncidentCellIds.Select(FoundationAquaticLocation.Sea))
                .Any(at=>at!=river&&at!=water&&fault.ObserveJoin(river,at) is { } j&&j.RiverHalves.Contains(half));
            if(other)continue;
            if(!world.WaterGeometry.Tiles.TryGetValue(terminal.Water,out var tile)||!tile.Open)continue;
            // The last reach retains its existing transverse capacity.
            // Only the ocean-side source gate uses the natural wet
            // radial cut, exactly as for an already submerged corner.
            var contact=ReadRadialContact(world,tile,terminal.Vertex,terminal.Link);
            result.Add(key,new(split.Split,half,contact.LimitingWidthPico,contact.NaturalContacts)
                {UpstreamCorrection=(new(terminal.Edge,reach.FromVertex),split.EdgeRate)});
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<(ulong River,ulong Water),ShorelineResource>(result);
    }

    internal sealed record NaturalRiverContact(long LimitingWidthPico,IReadOnlyDictionary<int,long> NaturalContacts);

    // A directly wet, tier-verified junction needs no exposed river
    // extension or fractional sea reclassification. The radial seam
    // witnesses local wet connectivity, not a transverse river section.
    // Bound the shared source by the existing river aperture and the
    // available radial wet cut as a conservative face-network proxy.
    internal NaturalRiverContact? ReadDirectWetRiverContact(StrategicEdgeId river,StrategicCellId water)
    {
        if(_faultWorld is not {CalibratedAquatic:not null} world||_faultQuotes is not { } fault||
            !world.WaterGeometry.Tiles.TryGetValue(water,out var tile)||!tile.Open||
            !fault.Reaches.TryGetValue(river,out var reach)||
            fault.ObserveJoin(FoundationAquaticLocation.River(river),FoundationAquaticLocation.Sea(water))
                is not {Junction:{ } vertex}||reach.Geometry is not { } geometry)
            return null;
        var approach=SuefRiverMouthApproach.Read(world,water,vertex);
        if(approach.CornerDepthSumRaw<=0)return null;
        var contact=ReadRadialContact(world,tile,vertex,geometry.Link);
        return contact.NaturalContacts.Values.Any(w=>w>0)?contact:null;
    }

    // Same local ocean gate for direct and extended mouths. The cut
    // measures naturally wet connectivity along the existing fan ray,
    // not a newly reconstructed transverse fluvial section. Never
    // add water or bypass a zero-width native seam.
    private static NaturalRiverContact ReadRadialContact(SuefPreparedFaultWorld world,
        SuefGeometricWater.Tile tile,StrategicVertexId vertex,int link)
    {
        var touching=tile.Faces.Where(f=>
            (f.Quarter==0&&world.Topology.Edges[checked((int)f.Edge.Value-1)].IncidentVertexIds[0]==vertex)||
            (f.Quarter==3&&world.Topology.Edges[checked((int)f.Edge.Value-1)].IncidentVertexIds[1]==vertex))
            .Select(f=>f.Index).OrderBy(i=>i).ToArray();
        if(touching.Length!=2)throw new InvalidOperationException("Missing directly wet radial faces.");
        var radial=tile.Seams.Single(s=>(s.First==touching[0]&&s.Second==touching[1])||
            (s.First==touching[1]&&s.Second==touching[0]));
        long riverWidth=world.RiverSections!.Reaches[link].Limiting.Section.EffectiveWidthPico!.Value;
        long width=Math.Min(radial.Cut.EffectiveWidthPico!.Value,riverWidth);
        // A zero natural cut retains the rate correction but has no
        // admissible ocean contacts. The positive source aperture is
        // only a bound; zero face gates force zero possible passage.
        return new(width>0?width:riverWidth,new System.Collections.ObjectModel.ReadOnlyDictionary<int,long>(
            touching.ToDictionary(i=>i,_=>width)));
    }

    internal sealed record NaturalPortContact(long WidthPico,IReadOnlyDictionary<int,long> Faces);

    // A port service is not proof of positive natural water contact.
    // Use only the actual coastal edge quarters on the receiving side.
    internal NaturalPortContact? ReadNaturalPortContact(FoundationAquaticBankAccess access)
    {
        if(access.Water.Kind!=FoundationAquaticLocationKind.SeaTile||
            _faultWorld is not {CalibratedAquatic:not null} world)return null;
        var water=new StrategicCellId(access.Water.Ordinal);
        if(!world.WaterGeometry.Tiles.TryGetValue(water,out var tile)||!tile.Open)return null;
        var edges=world.Topology.Cells[checked((int)water.Value-1)].IncidentEdgeIds
            .Where(id=>world.Topology.Edges[checked((int)id.Value-1)].IncidentCellIds.Contains(access.Land)).ToArray();
        if(edges.Length!=1)return null;
        var faces=tile.Faces.Where(f=>f.Edge==edges[0]).ToDictionary(f=>f.Index,f=>f.Outer.EffectiveWidthPico!.Value);
        long width=faces.Values.Aggregate(0L,(sum,w)=>checked(sum+w));
        return width>0?new(width,new System.Collections.ObjectModel.ReadOnlyDictionary<int,long>(faces)):null;
    }

    // Commercial-only pilot: preserve the legacy nautical clock and
    // individual military quote. The calibrated physical preparation
    // binds both dimensions and the universal cargo-density reference.
    internal SuefNauticalReach? QuoteCommercialReach(StrategicEdgeId id,long referenceFlow,ulong referenceCargo)
    {
        var old=QuoteNauticalReach(id,referenceFlow,referenceCargo);
        if(old is null||_faultWorld is not {CalibratedAquatic: { } calibration} world)return old;
        var geometry=_faultQuotes!.Reaches[id].Geometry
            ??throw new InvalidOperationException("Missing physical river reach.");
        if(!world.RiverSections!.Reaches.TryGetValue(geometry.Link,out var section))
            throw new InvalidOperationException("Missing calibrated commercial river section.");
        ulong capacity=SuefAquaticWidthCapacity.ForPreciseSection(section.Limiting.Section,calibration.CargoPerGaWidth);
        if(capacity==0UL)throw new InvalidOperationException("Unresolved calibrated river must not be admitted.");
        return old with {ReferenceCargoMicro=capacity,
            FractionalReference=SuefAquaticWidthCapacity.ExactForSection(section.Limiting.Section,calibration.CargoPerGaWidth)};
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
        var join = ObserveJoin(a,b);
        if (join is null) return null;
        ulong? Half(FoundationAquaticLocation loc, bool leaving)
        {
            if (loc.Kind == FoundationAquaticLocationKind.SeaTile) return _seaRate;
            var id = new StrategicEdgeId(loc.Ordinal);
            var rate = QuoteReach(id);
            if (!rate.HasValue) return null;
            bool downstream=DownstreamAt(id,join.Junction!.Value,leaving);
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
        if (!IsPotentialAccess(port.Access)) return null;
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
        if(entry.Access.Land==exit.Access.Land||water.Count==0||
            water[0]!=entry.Access.Water||water[^1]!=exit.Access.Water||
            !IsPotentialAccess(entry.Access)||!IsPotentialAccess(exit.Access))return null;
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
