using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

// Detached geometry evidence for the physical transition gate. A terminal
// transfers cargo across a land/water interface; it is NOT a water border.
// A river mouth currently has a tier-node identity, not a measured aperture.
// Neither a water-side shoreline cut nor a radial corner ray is an actual
// navigable mouth section. Keep these quantities separate.
internal sealed class SuefAquaticApproachAudit
{
    private sealed record Mouth(StrategicVertexId Vertex,long CornerDepthSumRaw,
        SuefGeometricWater.Section Radial,SuefGeometricWater.Section RiverLimiting,
        SuefRiverMouthApproach.Reading Approach);
    private readonly Dictionary<(StrategicCellId Land,StrategicCellId Water),SuefGeometricWater.Section> _coasts=new();
    private readonly Dictionary<(StrategicEdgeId River,StrategicCellId Water),Mouth> _mouths=new();
    private readonly Dictionary<StrategicEdgeId,SuefGeometricWater.Section> _rivers=new();
    private readonly ulong _seed;
    private readonly SuefPlanetMorphologyLab.Model _model;

    internal SuefAquaticApproachAudit(SuefPreparedFaultConsumers consumers,ulong seed,SuefPlanetMorphologyLab.Model model,
        bool auditSubmergedExperiments=false)
    {
        _seed=seed;_model=model;
        var world=consumers.World;
        var sections=world.RiverSections??throw new ArgumentException("Require calibrated section evidence.");
        var oceanBook=new SuefInteriorWaterTransit(world.WaterGeometry,world.CalibratedAquatic!.CargoPerGaWidth);
        StrategicEdge Edge(StrategicEdgeId id)=>world.Topology.Edges[checked((int)id.Value-1)];
        foreach(var e in world.Topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(world.SurfaceAt(a)!=FoundationFineSurfaceKind.Land)(a,b)=(b,a);
            if(world.SurfaceAt(a)!=FoundationFineSurfaceKind.Land||world.SurfaceAt(b)!=FoundationFineSurfaceKind.OpenWater)
                continue;
            var tile=world.WaterGeometry.Tiles[b];
            Assert.True(tile.Open);
            Assert.True(consumers.Aquatic.IsPotentialAccess(new(a,FoundationAquaticLocation.Sea(b))));
            var faces=tile.Faces.Where(f=>f.Edge==e.Id).OrderBy(f=>f.Quarter).ToArray();
            Assert.Equal(new[]{0,1,2,3},faces.Select(f=>f.Quarter).ToArray());
            _coasts.Add((a,b),faces.Aggregate(default(SuefGeometricWater.Section),(s,f)=>s+f.Outer));
        }

        foreach(var reach in consumers.Aquatic.Reaches.Values.OrderBy(r=>r.Edge.Value))
        {
            var measured=sections.Reaches[reach.Geometry!.Value.Link].Limiting.Section;
            _rivers.Add(reach.Edge,measured);
            foreach(var vertex in new[]{reach.FromVertex,reach.ToVertex})
            foreach(var cell in world.Topology.Vertices[checked((int)vertex.Value-1)].IncidentCellIds)
            {
                if(!world.WaterGeometry.Tiles.TryGetValue(cell,out var tile)||!tile.Open)continue;
                var river=FoundationAquaticLocation.River(reach.Edge);
                var water=FoundationAquaticLocation.Sea(cell);
                var join=consumers.Aquatic.ObserveJoin(river,water);
                if(join is null||join.Junction!=vertex)continue;
                var reversed=consumers.Aquatic.ObserveJoin(water,river);
                Assert.NotNull(reversed);
                Assert.Equal(join.Junction,reversed!.Junction);
                Assert.Equal(join.RiverHalves.ToArray(),reversed.RiverHalves.ToArray());
                var half=Assert.Single(join.RiverHalves);
                Assert.Equal(reach.Edge,half.Edge);Assert.Equal(vertex,half.Endpoint);
                // At this vertex the water fan has exactly two touching
                // outer quarters and their common radial seam. Measure
                // the signed depths independently on the two banks.
                var corners=tile.Faces.Where(f=>
                    (f.Quarter==0&&Edge(f.Edge).IncidentVertexIds[0]==vertex)||
                    (f.Quarter==3&&Edge(f.Edge).IncidentVertexIds[1]==vertex)).ToArray();
                Assert.Equal(2,corners.Length);
                int i=corners[0].Index,j=corners[1].Index;
                var seam=Assert.Single(tile.Seams,s=>(s.First==i&&s.Second==j)||(s.First==j&&s.Second==i));
                long depth=corners.Min(f=>checked(tile.LevelSumRaw-2L*world.Relief.Bank(f.Edge,cell).At(f.Quarter==0?0:4)));
                var approach=SuefRiverMouthApproach.Read(world,cell,vertex);
                Assert.Equal(depth,approach.CornerDepthSumRaw);
                if(approach.ShoreFraction is { } f)
                {
                    Assert.InRange(f,0m,1m);
                    Assert.InRange(approach.ExposedRunMicro!.Value,0L,approach.RadialRunMicro);
                    if(approach.RequiresContinuation)
                    {
                        // The unrounded shoreline fraction must recover
                        // the water datum on the actual linear fan ray.
                        decimal residual=depth+f*((decimal)approach.CenterDepthSumRaw-depth);
                        Assert.InRange(Math.Abs(residual),0m,0.000000001m);
                    }
                }
                int node=vertex==reach.ToVertex?reach.To:reach.From;
                if(approach.RequiresContinuation||!approach.HasPositiveWater)
                    Console.WriteLine($"GA_MOUTH_EXPOSED seed={seed} model={model} river={reach.Edge.Value} water={cell.Value} vertex={vertex.Value} corner_depth_sum={depth} center_depth_sum={approach.CenterDepthSumRaw} radial_run_micro={approach.RadialRunMicro} exposed_run_micro={approach.ExposedRunMicro} drop_sum_raw={approach.ExposedDropSumRaw} edge_length_micro={reach.Geometry!.Value.LengthMicro} edge_head_sum_raw={reach.Geometry.Value.HeadSumRaw} node_floor_sum_raw={world.Geography.Graph.Nodes[node].FloorSumRaw} node_escape_sum_raw={world.Geography.Drainage.EscapeLevels[node]} water_level_sum_raw={tile.LevelSumRaw}");
                _mouths.Add((reach.Edge,cell),new(vertex,depth,seam.Cut,measured,approach));
            }
        }
        Assert.NotEmpty(_coasts);
        var terminals=SuefRiverMouthApproach.ReadTerminals(world);
        Assert.Equal(terminals.Contacts.Count,terminals.Contacts.Select(t=>t.Link).Distinct().Count());
        var actualRivers=world.Rivers.Rivers.ToDictionary(r=>r.Flow.Link);
        foreach(var terminal in terminals.Contacts)
        {
            var river=actualRivers[terminal.Link];
            Assert.Equal(river.Edge!.Value,terminal.Edge);
            Assert.Equal(world.Geography.Graph.Nodes[river.Flow.To].Vertex,terminal.Vertex);
            Assert.Equal(river.Flow.To,world.Geography.Graph.CornerNodes![(terminal.Vertex,terminal.Water)]);
            Assert.Equal(SuefRiverMouthApproach.Read(world,terminal.Water,terminal.Vertex),terminal.Approach);
        }
        var exposedTerminals=terminals.Contacts.Where(t=>t.Approach.RequiresContinuation).ToArray();
        int partitioned=0,unresolved=0;
        foreach(var terminal in exposedTerminals)
        {
            var candidate=SuefRiverMouthHydraulicPartition.Read(world,terminal);
            if(candidate.Geometry is not { } p)
            {
                unresolved++;
                Console.WriteLine($"GA_MOUTH_PARTITION_UNRESOLVED seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} reason={candidate.Kind}");
                continue;
            }
            partitioned++;
            var old=world.RiverGeometry[terminal.Link];
            Assert.Equal(old.HeadSumRaw,p.OldEdgeHeadSumRaw);
            Assert.Equal(old.LengthMicro,p.EdgeRunMicro);
            Assert.Equal(terminal.Approach.ExposedRunMicro!.Value,p.ExposedRunMicro);
            Assert.Equal(terminal.Approach.ExposedDropSumRaw,p.MouthHeadSumRaw);
            Assert.Equal(p.TotalHeadSumRaw,checked(p.EdgeHeadSumRaw+p.MouthHeadSumRaw));
            Assert.True(p.EdgeHeadSumRaw<=old.HeadSumRaw);
            // Compare the unchanged directional law at the new gradients.
            // These are normalized unit rates, NOT allocated half-reach
            // work or a new admissible mouth transit. Length weighting,
            // aperture and thermal continuity need their own integration.
            var active=consumers.Aquatic.Reaches.GetValueOrDefault(terminal.Edge);
            if(active is null)
            {
                Console.WriteLine($"GA_MOUTH_PARTITION seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} operational=false edge_run={p.EdgeRunMicro} mouth_run={p.ExposedRunMicro} old_head={p.OldEdgeHeadSumRaw} prior_terminal_head={p.ExistingTerminalHeadSumRaw} edge_head={p.EdgeHeadSumRaw} mouth_head={p.MouthHeadSumRaw}");
                continue;
            }
            FoundationRiverDirectionalRate Quote(long normalizedHead)
            {
                var free=FoundationRiverDirectionalFreightPreview.Quote(consumers.Aquatic.SeaRate,normalizedHead);
                ulong extra=FoundationRiverDirectionalFreightPreview.ProceduralExcess(active.Flow,normalizedHead,
                    active.ThermalAvailabilityMicro,consumers.Aquatic.SeaRate);
                return new(checked(free.DownstreamUnitCostMicro+extra),checked(free.UpstreamUnitCostMicro+extra));
            }
            var original=Quote(old.UnitLengthHeadSumRaw);
            Assert.Equal(active.Rate,original);
            var inheritedRate=Quote(p.TotalUnitHeadSumRaw);
            var split= SuefMouthDirectionalWork.SplitAtShoreline(terminal.Approach,inheritedRate,inheritedRate,consumers.Aquatic.SeaRate);
            Assert.Equal(terminal.Approach.CenterDepthSumRaw,split.OceanDistanceNumerator);
            Assert.Equal(checked(terminal.Approach.CenterDepthSumRaw+terminal.Approach.ExposedDropSumRaw),split.OceanDistanceDenominator);
            Assert.InRange(split.OceanHalfMicro,1UL,consumers.Aquatic.SeaRate);
            var riverLocation=FoundationAquaticLocation.River(terminal.Edge);
            var waterLocation=FoundationAquaticLocation.Sea(terminal.Water);
            var join=consumers.Aquatic.Join(riverLocation,waterLocation);
            if(join is { } admitted)
            {
                Assert.Equal(checked(original.DownstreamUnitCostMicro+consumers.Aquatic.SeaRate),admitted.DownstreamUnitCostMicro);
                Assert.Equal(checked(original.UpstreamUnitCostMicro+consumers.Aquatic.SeaRate),admitted.UpstreamUnitCostMicro);
            }
            Console.WriteLine($"GA_MOUTH_INHERITED seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} admitted={join.HasValue} run={p.TotalRunMicro} head={p.TotalHeadSumRaw} average_gradient={p.TotalUnitHeadSumRaw} old_down={original.DownstreamUnitCostMicro} old_up={original.UpstreamUnitCostMicro} new_down={split.DownHalfMicro} new_up={split.UpHalfMicro} sea_fraction={split.OceanDistanceNumerator}/{split.OceanDistanceDenominator}");
        }
        // Census only physically admitted exclusive shoreline resources;
        // a world without coincident receivers is a valid holdout.
        var registeredMouths=consumers.CreateAquaticAdmission().WaterFreight.ShorelineResources();
        // Census every actually admitted river/water join, including
        // lake connections which are not strict downstream sea mouths.
        var naturalProvider=consumers.CreateAquaticAdmission().WaterFreight;
        int directContacts=0,exposedContacts=0,uncoveredContacts=0,zeroCutContacts=0;
        foreach(var entry in _mouths.OrderBy(p=>p.Key.River.Value).ThenBy(p=>p.Key.Water.Value))
        {
            var key=(entry.Key.River.Value,entry.Key.Water.Value);
            if(registeredMouths.TryGetValue(key,out var registered))
            {
                Assert.True(entry.Value.Approach.RequiresContinuation);
                Assert.True(registered.LimitingWidthPico>0);
                var nativeWidth=Math.Min(entry.Value.Radial.EffectiveWidthPico!.Value,entry.Value.RiverLimiting.EffectiveWidthPico!.Value);
                Assert.Equal(2,registered.NaturalContacts.Count);
                Assert.All(registered.NaturalContacts.Values,width=>Assert.Equal(nativeWidth,width));
                Assert.Equal(nativeWidth>0?nativeWidth:entry.Value.RiverLimiting.EffectiveWidthPico!.Value,registered.LimitingWidthPico);
                if(registered.NaturalContacts.Values.Any(width=>width>0))
                    exposedContacts++;
                else
                {
                    // The finite fluvial section and its hydraulic
                    // partition exist, but no positive natural ocean
                    // overlap is certified at the modeled shoreline.
                    // Verify that every candidate continuation fails
                    // closed, rather than treating a registered profile
                    // as proof of a usable mixed passage.
                    zeroCutContacts++;
                    var receiver=entry.Key.Water;
                    var riverNode=FoundationMixedLocation.Water(FoundationAquaticLocation.River(entry.Key.River));
                    var waterNode=FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(receiver));
                    var ports=new Dictionary<FoundationAquaticBankAccess,SuefPreparedAquaticFreight.NaturalPortContact>();
                    foreach(var neighbor in world.Topology.Cells[checked((int)receiver.Value-1)].AdjacentCellIds)
                    {
                        Assert.Null(oceanBook.QuoteShoreline(receiver,neighbor,registered.NaturalContacts,registered.LimitingWidthPico));
                        if(world.SurfaceAt(neighbor)!=FoundationFineSurfaceKind.Land)continue;
                        var access=new FoundationAquaticBankAccess(neighbor,FoundationAquaticLocation.Sea(receiver));
                        if(naturalProvider.ReadNaturalPortContact(access) is { } port)
                            ports.Add(access,port);
                    }
                    var direct=new Dictionary<(ulong River,ulong Water),SuefPreparedAquaticFreight.NaturalRiverContact>();
                    foreach(var other in _mouths.Keys.Where(k=>k.Water==receiver&&k.River!=entry.Key.River))
                        if(!registeredMouths.ContainsKey((other.River.Value,other.Water.Value))&&
                            naturalProvider.ReadDirectWetRiverContact(other.River,other.Water) is { } contact)
                            direct.Add((other.River.Value,other.Water.Value),contact);
                    var transit=new SuefShorelineTransit(oceanBook,registeredMouths,
                        Array.Empty<FoundationLogisticsResourceQuote>(),ports,direct);
                    var destinations=world.Topology.Cells[checked((int)receiver.Value-1)].AdjacentCellIds
                        .Where(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.OpenWater)
                        .Select(c=>FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(c)))
                        .Concat(ports.Keys.Select(p=>FoundationMixedLocation.Ground(p.Land)))
                        .Concat(_mouths.Keys.Where(k=>k.Water==receiver&&k.River!=entry.Key.River)
                            .Select(k=>FoundationMixedLocation.Water(FoundationAquaticLocation.River(k.River)))).ToArray();
                    foreach(var destination in destinations)
                    {
                        Assert.False(transit.Allows(riverNode,waterNode,destination));
                        Assert.False(transit.Allows(destination,waterNode,riverNode));
                    }
                    Console.WriteLine($"GA_SHORELINE_ZERO_NATIVE_CUT seed={seed} river={key.Item1} water={key.Item2} fluvial_width={registered.LimitingWidthPico} faces={registered.NaturalContacts.Count} tested_destinations={destinations.Length}");
                }
            }
            else if(naturalProvider.ReadDirectWetRiverContact(entry.Key.River,entry.Key.Water) is { } direct)
            {
                Assert.True(entry.Value.CornerDepthSumRaw>0);
                Assert.InRange(direct.LimitingWidthPico,1L,Math.Min(entry.Value.Radial.EffectiveWidthPico!.Value,
                    entry.Value.RiverLimiting.EffectiveWidthPico!.Value));
                directContacts++;
            }
            else
            {
                uncoveredContacts++;
                Console.WriteLine($"GA_SHORELINE_UNCOVERED seed={seed} river={key.Item1} water={key.Item2} corner_depth={entry.Value.CornerDepthSumRaw} ocean={world.Geography.Ocean.Contains(entry.Key.Water)}");
            }
        }
        Assert.Equal(_mouths.Count,directContacts+exposedContacts+zeroCutContacts+uncoveredContacts);
        if(seed==104729UL||seed==65537UL||seed==20261223UL)
        {
            Assert.Equal(0,uncoveredContacts);
            Assert.Equal(0,zeroCutContacts);
        }
        if(seed==161803UL)
        {
            // These previously incomplete mouths must now use the same
            // native wet-cut proxy as direct water contacts.
            foreach(ulong river in new[]{5111UL,32856UL})
            {
                var row=Assert.Single(registeredMouths,p=>p.Key.River==river);
                Assert.All(row.Value.NaturalContacts.Values,w=>Assert.True(w>0));
            }
        }
        Console.WriteLine($"GA_SHORELINE_COVERAGE seed={seed} admitted={_mouths.Count} direct={directContacts} exposed={exposedContacts} zero_cut={zeroCutContacts} uncovered={uncoveredContacts}");
        int sameWaterPairs=0,connectedPairs=0;
        foreach(var group in registeredMouths.GroupBy(p=>p.Key.Water).OrderBy(g=>g.Key))
        {
            var orderedMouths=group.OrderBy(p=>p.Key.River).ToArray();
            for(int firstIndex=0;firstIndex<orderedMouths.Length;firstIndex++)
            for(int secondIndex=firstIndex+1;secondIndex<orderedMouths.Length;secondIndex++)
            {
                sameWaterPairs++;
                var left=orderedMouths[firstIndex];var right=orderedMouths[secondIndex];
                var receiver=new StrategicCellId(group.Key);
                var certificate=oceanBook.QuoteBetweenShorelines(receiver,left.Value.NaturalContacts,left.Value.LimitingWidthPico,
                    right.Value.NaturalContacts,right.Value.LimitingWidthPico);
                if(certificate is null)continue;
                connectedPairs++;
                Assert.InRange(certificate.WidthPico,1L,Math.Min(left.Value.LimitingWidthPico,right.Value.LimitingWidthPico));
                var opposite=oceanBook.QuoteBetweenShorelines(receiver,right.Value.NaturalContacts,right.Value.LimitingWidthPico,
                    left.Value.NaturalContacts,left.Value.LimitingWidthPico);
                Assert.NotNull(opposite);
                Assert.Equal(certificate.WidthPico,opposite!.WidthPico);
                const ulong witnessCargo=1_000_000;
                var downstream=oceanBook.AllocateShoreline(receiver,certificate,witnessCargo,true);
                var upstream=oceanBook.AllocateShoreline(receiver,certificate,witnessCargo,false);
                Assert.Equal(witnessCargo,downstream.Channels.Aggregate(0UL,(total,ch)=>checked(total+ch.CargoMicro)));
                Assert.Equal(downstream.OceanLoads.ToArray(),upstream.OceanLoads.ToArray());
                Console.WriteLine($"GA_TWO_MOUTH_PASSAGE seed={seed} water={receiver.Value} first={left.Key.River} second={right.Key.River} width={certificate.WidthPico} seams={downstream.OceanLoads.Count}");
            }
        }
        Console.WriteLine($"GA_TWO_MOUTH_CENSUS seed={seed} resolved_resources={registeredMouths.Count} pairs={sameWaterPairs} connected={connectedPairs}");
        Assert.Equal(exposedTerminals.Length,partitioned+unresolved);
        if(seed==104729UL)Assert.True(partitioned>0);
        Console.WriteLine($"GA_MOUTH_PARTITION_TOTAL seed={seed} model={model} resolved={partitioned} unresolved={unresolved}");
        if(seed==104729UL)
            Assert.Contains(exposedTerminals,t=>t.Edge.Value==11073UL&&t.Water.Value==3705UL);
        Console.WriteLine($"GA_MOUTH_TERMINALS seed={seed} model={model} contacts={terminals.Contacts.Count} exposed={exposedTerminals.Length} missing={terminals.MissingReceiver} ambiguous={terminals.AmbiguousReceiver} no_positive_water={terminals.NoPositiveWater}");
        static string Distribution(IEnumerable<long> values)
        {
            var a=values.OrderBy(v=>v).ToArray();
            return a.Length==0?"none":$"{a[0]},{a[(a.Length-1)/2]},{a[^1]}";
        }
        Console.WriteLine($"GA_AQUATIC_APPROACH seed={seed} model={model} coasts={_coasts.Count} coast_zero_wet={_coasts.Values.Count(s=>s.WidthMicro==0)} coast_zero_effective={_coasts.Values.Count(s=>s.EffectiveWidthPico==0)} coast_effective_q={Distribution(_coasts.Values.Select(s=>s.EffectiveWidthPico!.Value))} river_reaches={_rivers.Count} mouths={_mouths.Count} mouth_dry_or_at_datum={_mouths.Values.Count(m=>m.CornerDepthSumRaw<=0)} mouth_zero_radial={_mouths.Values.Count(m=>m.Radial.EffectiveWidthPico==0)} mouth_corner_depth_q={Distribution(_mouths.Values.Select(m=>m.CornerDepthSumRaw))} mouth_radial_q={Distribution(_mouths.Values.Select(m=>m.Radial.EffectiveWidthPico!.Value))} mouth_river_q={Distribution(_mouths.Values.Select(m=>m.RiverLimiting.EffectiveWidthPico!.Value))}");
        Console.WriteLine($"GA_MOUTH_CONTINUATION seed={seed} model={model} contacts={_mouths.Count} exposed={_mouths.Values.Count(m=>m.Approach.RequiresContinuation)} no_positive_water={_mouths.Values.Count(m=>!m.Approach.HasPositiveWater)} exposed_run_q={Distribution(_mouths.Values.Where(m=>m.Approach.RequiresContinuation&&m.Approach.ExposedRunMicro.HasValue).Select(m=>m.Approach.ExposedRunMicro!.Value))} exposed_drop_q={Distribution(_mouths.Values.Where(m=>m.Approach.RequiresContinuation).Select(m=>m.Approach.ExposedDropSumRaw))}");
    }

    // Read the already accepted chronological exact sales, not a new
    // search or a caller-injected physical route. Report the geometry
    // and actual lagged resource receipts independently.
    internal int Trace(SuefRecomposedFirstPublication publication)
    {
        var result=publication.Close.Economic.Result;
        var quotes=result.NextAquaticHistory.Quotes.ToDictionary(q=>q.Profile.Resource);
        int mouths=0;
        foreach(var sale in result.Market.Sales.Where(s=>s.Source!=s.Destination))
        {
            Assert.NotNull(sale.ExactAutonomyRoute);
            foreach(var step in sale.ExactAutonomyRoute!.Steps)
            {
                if(step.Link?.PortAccess is { } access)
                {
                    bool coast=access.Water.Kind==FoundationAquaticLocationKind.SeaTile;
                    var key=new FoundationLogisticsResourceKey(coast?FoundationLogisticsResourceKind.MaritimeAccess:
                        FoundationLogisticsResourceKind.RiverBankAccess,access.Land.Value,access.Water.Ordinal);
                    var q=quotes[key];
                    Assert.True(q.ObservedCargoMicro>0);
                    var section=coast?_coasts[(access.Land,new StrategicCellId(access.Water.Ordinal))]:
                        _rivers[new StrategicEdgeId(access.Water.Ordinal)];
                    // Width is a water-side witness only. The service's
                    // handling capacity and infrastructure are independent.
                    Console.WriteLine($"GA_AQUATIC_USED_TERMINAL seed={_seed} model={_model} turn={publication.State.Revision} sale={sale.Ordinal} kind={key.Kind} land={key.Primary} water={key.Secondary} goods={sale.GoodsMicro} observed_cargo={q.ObservedCargoMicro} service_reference={q.Profile.NaturalReferenceCargoMicro} service_fractional={q.Profile.FractionalReference.HasValue} water_width_micro={section.WidthMicro} water_effective_pico={section.EffectiveWidthPico} forward_surcharge={q.ForwardExact.Exact}");
                }
                bool riverToSea=step.From.Kind==FoundationMixedLocationKind.RiverEdge&&step.To.Kind==FoundationMixedLocationKind.SeaTile;
                bool seaToRiver=step.From.Kind==FoundationMixedLocationKind.SeaTile&&step.To.Kind==FoundationMixedLocationKind.RiverEdge;
                if(!riverToSea&&!seaToRiver)continue;
                var river=new StrategicEdgeId((riverToSea?step.From:step.To).Ordinal);
                var water=new StrategicCellId((riverToSea?step.To:step.From).Ordinal);
                var m=_mouths[(river,water)];
                var halfKey=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,river.Value,m.Vertex.Value);
                var row=quotes[halfKey];
                Assert.True(row.ObservedCargoMicro>0);
                Assert.True(row.Profile.FractionalReference.HasValue);
                Console.WriteLine($"GA_AQUATIC_USED_MOUTH seed={_seed} model={_model} turn={publication.State.Revision} sale={sale.Ordinal} river={river.Value} water={water.Value} vertex={m.Vertex.Value} river_to_sea={riverToSea} goods={sale.GoodsMicro} observed_cargo={row.ObservedCargoMicro} corner_depth_sum_raw={m.CornerDepthSumRaw} radial_effective_pico={m.Radial.EffectiveWidthPico} river_effective_pico={m.RiverLimiting.EffectiveWidthPico} exposed_run_micro={m.Approach.ExposedRunMicro} exposed_drop_sum_raw={m.Approach.ExposedDropSumRaw} river_capacity={row.Profile.FractionalReference!.Value.Numerator}/{row.Profile.FractionalReference.Value.Denominator}");
                mouths++;
            }
        }
        return mouths;
    }
}
