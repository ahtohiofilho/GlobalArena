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
            var edgeRate=Quote(p.EdgeUnitHeadSumRaw);
            var mouthRate=Quote(p.MouthUnitHeadSumRaw);
            var mouthSection=SuefMouthTransverseGeometry.Read(world,terminal,sections.Calibration);
            Assert.NotNull(mouthSection);
            Assert.Equal(3,mouthSection!.Samples.Count);
            var limiting=mouthSection.Limiting;
            var riverSection=sections.Reaches[terminal.Link].Limiting.Section;
            long riverWidth=riverSection.EffectiveWidthPico!.Value;
            long mouthWidth=limiting.Section.EffectiveWidthPico!.Value;
            var density=world.CalibratedAquatic!.CargoPerGaWidth;
            var riverCapacity=SuefAquaticWidthCapacity.ExactForSection(riverSection,density);
            var mouthCapacity=SuefAquaticWidthCapacity.ExactForSection(limiting.Section,density);
            Assert.True(mouthWidth>0);
            Assert.All(mouthSection.Samples,s=>{
                Assert.True(s.First.RunMicro>0&&s.Second.RunMicro>0);
                Assert.InRange(s.Section.EffectiveWidthPico!.Value,1L,checked(s.Section.WidthMicro*SuefGeometricWater.PicoPerMicro));
            });
            Console.WriteLine($"GA_MOUTH_SECTION seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} within_span={mouthSection.WithinApproachSpan} limiting_sample={limiting.Index} river_effective_pico={riverWidth} mouth_effective_pico={mouthWidth} shoreline_effective_pico={mouthSection.Samples[2].Section.EffectiveWidthPico} width_micro={limiting.Section.WidthMicro} depth_micro={limiting.DepthMicro} area_micro={limiting.Section.AreaMicro} river_capacity={riverCapacity.Numerator}/{riverCapacity.Denominator} mouth_capacity={mouthCapacity.Numerator}/{mouthCapacity.Denominator}");
            foreach(var s in mouthSection.Samples)
                Console.WriteLine($"GA_MOUTH_SECTION_SAMPLE seed={seed} river={terminal.Edge.Value} sample={s.Index} left_run={s.First.RunMicro} left_rise={s.First.RiseRaw} right_run={s.Second.RunMicro} right_rise={s.Second.RiseRaw} left_width={s.FirstWidthMicro} right_width={s.SecondWidthMicro} within_span={s.WithinApproachSpan}");
            var fullFan=SuefMouthFullFanSection.Read(world,terminal,sections.Calibration);
            Assert.Equal(3,fullFan.Count);
            foreach(var station in fullFan)
            {
                var quarter=mouthSection.Samples[station.Index-1];
                var left=station.Terrain.First;var right=station.Terrain.Second;
                var spans=new[]{left[^1].RunMicro,right[^1].RunMicro}.OrderBy(x=>x).ToArray();
                var oldSpans=new[]{quarter.First.RunMicro,quarter.Second.RunMicro}.OrderBy(x=>x).ToArray();
                // The first quarter cannot be wider than the complete
                // fan. Allow the existing one-micro length quantization.
                Assert.True(spans[0]+1>=oldSpans[0]&&spans[1]+1>=oldSpans[1]);
                if(station.Incision is { } incision)
                {
                    Assert.InRange(incision.FirstWidthMicro,0m,(decimal)left[^1].RunMicro);
                    Assert.InRange(incision.SecondWidthMicro,0m,(decimal)right[^1].RunMicro);
                    Assert.True(incision.Section.EffectiveWidthPico>0);
                }
                Console.WriteLine($"GA_MOUTH_FULL_FAN_STATION seed={seed} river={terminal.Edge.Value} sample={station.Index} first_points={left.Count} second_points={right.Count} first_span={left[^1].RunMicro} second_span={right[^1].RunMicro} quarter_fit={quarter.WithinApproachSpan} full_fit={station.Incision is not null} full_width={station.Incision?.Section.WidthMicro} full_depth={station.Incision?.DepthMicro} full_effective={station.Incision?.Section.EffectiveWidthPico}");
            }
            var fullLimiting=fullFan.All(s=>s.Incision is not null)?
                fullFan.Min(s=>s.Incision!.Section.EffectiveWidthPico!.Value):(long?)null;
            Console.WriteLine($"GA_MOUTH_FULL_FAN seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} quarter_fit={mouthSection.WithinApproachSpan} full_fit={fullLimiting.HasValue} river_effective_pico={riverWidth} quarter_effective_pico={mouthWidth} full_effective_pico={fullLimiting}");
            if(fullLimiting is long aperture)
            {
                var receiving=SuefMouthReceivingWater.Read(world,terminal,aperture);
                Assert.Equal(2,receiving.SourceFaces.Count);
                foreach(var outlet in receiving.Outlets)
                {
                    Assert.InRange(outlet.ConditionalCorridorWidthPico,0L,Math.Min(aperture,outlet.NaturalBorderWidthPico));
                    Console.WriteLine($"GA_MOUTH_WET_OUTLET seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} neighbor={outlet.Neighbor.Value} edge={outlet.Edge.Value} border={outlet.NaturalBorderWidthPico} conditional_width={outlet.ConditionalCorridorWidthPico} whole_river_width={Math.Min(riverWidth,outlet.ConditionalCorridorWidthPico)}");
                }
                var contacts=SuefMouthFullFanSection.ReadShorelineContacts(world,terminal,sections.Calibration);
                Assert.NotEmpty(contacts);
                Assert.Equal(contacts.Count,contacts.Select(x=>x.Face).Distinct().Count());
                Assert.All(contacts,x=>Assert.InRange(x.NaturalOverlapWidthPico,0L,x.FootprintWidthPico));
                var footprint=contacts.ToDictionary(x=>x.Face,x=>x.FootprintWidthPico);
                var overlap=contacts.ToDictionary(x=>x.Face,x=>x.NaturalOverlapWidthPico);
                var receivingTile=world.WaterGeometry.Tiles[terminal.Water];
                long bestFootprint=0,bestOverlap=0;
                foreach(var outlet in receiving.Outlets)
                {
                    var border=world.WaterGeometry.Borders[outlet.Edge];
                    var footprintCertificate=SuefMouthReceivingWater.Certify(receivingTile,footprint,border,aperture);
                    var overlapCertificate=SuefMouthReceivingWater.Certify(receivingTile,overlap,border,aperture);
                    long footprintWidth=footprintCertificate.WidthPico;
                    long overlapWidth=overlapCertificate.WidthPico;
                    Assert.Equal(SuefMouthReceivingWater.Corridor(receivingTile,footprint,border,aperture),footprintWidth);
                    Assert.Equal(SuefMouthReceivingWater.Corridor(receivingTile,overlap,border,aperture),overlapWidth);
                    foreach(var (mode,certificate) in new[]{("footprint",footprintCertificate),("overlap",overlapCertificate)})
                    {
                        Assert.Equal(certificate.WidthPico,certificate.Cut.Sum(p=>p.WidthPico));
                        Assert.Equal(certificate.WidthPico,certificate.Channels.Sum(p=>p.WidthQuanta));
                        foreach(var cut in certificate.Cut)
                        {
                            long? depth=null,physicalWidth=null;
                            if(cut.Kind==SuefMouthReceivingWater.CutKind.InteriorSeam)
                            {
                                var seam=receivingTile.Seams.Single(s=>Math.Min(s.First,s.Second)==cut.FirstFace&&Math.Max(s.First,s.Second)==cut.SecondFace);
                                Assert.Equal(seam.Cut.EffectiveWidthPico!.Value,cut.WidthPico);
                                depth=seam.Cut.MaximumDepthSumRaw;physicalWidth=seam.Cut.WidthMicro;
                            }
                            else if(cut.Kind==SuefMouthReceivingWater.CutKind.BorderQuarter)
                            {
                                var face=receivingTile.Faces[cut.FirstFace];
                                var section=border.Quarters[cut.SecondFace];
                                Assert.Equal(Math.Min(face.Outer.EffectiveWidthPico!.Value,section.EffectiveWidthPico!.Value),cut.WidthPico);
                                depth=Math.Min(face.Outer.MaximumDepthSumRaw,section.MaximumDepthSumRaw);
                                physicalWidth=Math.Min(face.Outer.WidthMicro,section.WidthMicro);
                            }
                            Console.WriteLine($"GA_MOUTH_MIN_CUT seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} neighbor={outlet.Neighbor.Value} mode={mode} kind={cut.Kind} first_face={cut.FirstFace} second_face_or_quarter={cut.SecondFace} width_pico={cut.WidthPico} wet_width_micro={physicalWidth} max_depth_sum_raw={depth}");
                        }
                        // Same exact cargo units and quartic law as the
                        // existing calibration. Stress at one upstream
                        // reference load (rounded up to a cargo quantum).
                        // This is an aggregate cut-scale illustration,
                        // NOT a resource profile or an allocated price.
                        if(certificate.WidthPico>0)
                        {
                            var capacity=SuefAquaticWidthCapacity.ExactForQuanta(certificate.WidthPico,SuefGeometricWater.EffectiveScale,density);
                            ulong load=SuefAquaticWidthCapacity.ForPreciseSection(riverSection,density);
                            const uint alpha=500_000U;
                            var target=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(consumers.Aquatic.SeaRate,load,capacity,alpha);
                            var upstreamTarget=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(consumers.Aquatic.SeaRate,load,riverCapacity,alpha);
                            Console.WriteLine($"GA_MOUTH_CUT_STRESS seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} neighbor={outlet.Neighbor.Value} mode={mode} reference_load={load} cut_capacity={capacity.Numerator}/{capacity.Denominator} alpha={alpha} control_free={consumers.Aquatic.SeaRate} river_target={upstreamTarget.Exact} cut_target={target.Exact} wide={target.Tier!=0}");
                        }
                    }
                    Assert.InRange(footprintWidth,0L,Math.Min(aperture,outlet.NaturalBorderWidthPico));
                    Assert.InRange(overlapWidth,0L,footprintWidth);
                    bestFootprint=Math.Max(bestFootprint,footprintWidth);
                    bestOverlap=Math.Max(bestOverlap,overlapWidth);
                    Console.WriteLine($"GA_MOUTH_SOURCE_OUTLET seed={seed} river={terminal.Edge.Value} neighbor={outlet.Neighbor.Value} edge={outlet.Edge.Value} old_radial_bound={outlet.ConditionalCorridorWidthPico} footprint_bound={footprintWidth} overlap_bound={overlapWidth}");
                }
                Console.WriteLine($"GA_MOUTH_SOURCE_FOOTPRINT seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} aperture={aperture} faces={contacts.Count} extra_faces={contacts.Count(x=>!receiving.SourceFaces.Contains(x.Face))} footprint_sum={contacts.Sum(x=>x.FootprintWidthPico)} overlap_sum={contacts.Sum(x=>x.NaturalOverlapWidthPico)} best_footprint={bestFootprint} best_overlap={bestOverlap}");
                if(seed==20261223UL&&terminal.Edge.Value==21237UL)
                {
                    // Preserve the actual shallow-center counterexample
                    // and check that it receives the full geometry audit.
                    Assert.Equal(56L,terminal.Approach.CenterDepthSumRaw);
                    Assert.True(contacts.Count>2);
                }
                // Physical shoreline is the river cutoff. Only natural
                // water participates in this commercial candidate. The
                // earlier incised-bed experiments are an explicit lab.
                foreach(var outlet in receiving.Outlets)
                {
                    ulong cargo=SuefAquaticWidthCapacity.ForPreciseSection(riverSection,density);
                    var forward=oceanBook.AllocateShoreline(terminal.Water,outlet.Neighbor,overlap,aperture,cargo,true);
                    var reverse=oceanBook.AllocateShoreline(terminal.Water,outlet.Neighbor,overlap,aperture,cargo,false);
                    if(forward is null)
                    {
                        Assert.Null(reverse);
                        Assert.Equal(0L,SuefMouthReceivingWater.Corridor(receivingTile,overlap,
                            world.WaterGeometry.Borders[outlet.Edge],aperture));
                        continue;
                    }
                    Assert.NotNull(reverse);
                    Assert.Equal(cargo,forward.Channels.Aggregate(0UL,(sum,ch)=>checked(sum+ch.CargoMicro)));
                    Assert.Equal(forward.WidthPico,reverse!.WidthPico);
                    Assert.Equal(forward.OceanLoads.ToArray(),reverse.OceanLoads.ToArray());
                    Assert.Equal(forward.Channels.Count,reverse.Channels.Count);
                    foreach(var pair in forward.Channels.Zip(reverse.Channels))
                    {
                        Assert.Equal(pair.First.CargoMicro,pair.Second.CargoMicro);
                        Assert.Equal(pair.First.Faces.ToArray(),pair.Second.Faces.Reverse().ToArray());
                    }
                    foreach(var load in forward.OceanLoads)
                    {
                        var profile=oceanBook.Profile(load,consumers.LogisticsPolicy.RiverReferenceCargo,
                            consumers.LogisticsPolicy.Sensitivity.RiverMicro,consumers.Aquatic.SeaRate);
                        Assert.Equal(FoundationLogisticsResourceKind.InteriorWaterSeam,profile.Resource.Kind);
                        Assert.Equal(consumers.Aquatic.SeaRate,profile.ForwardFreeHalfMicro);
                        Assert.Equal(profile.ForwardFreeHalfMicro,profile.ReverseFreeHalfMicro);
                        Assert.Equal(SuefAquaticWidthCapacity.ExactForQuanta(load.WidthQuanta,load.WidthScale,density),
                            profile.FractionalReference!.Value);
                        var target=FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(
                            profile.ForwardFreeHalfMicro,load.CargoMicro,profile.FractionalReference.Value,profile.PrimitiveSensitivityMicro);
                        Console.WriteLine($"GA_SHORELINE_OCEAN_LOAD seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} neighbor={outlet.Neighbor.Value} resource={profile.Resource.Secondary} cargo={load.CargoMicro} natural_width={load.WidthQuanta} capacity={profile.FractionalReference.Value.Numerator}/{profile.FractionalReference.Value.Denominator} symmetric_target={target.Exact}");
                    }
                    Console.WriteLine($"GA_SHORELINE_OCEAN_RECEIPT seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} neighbor={outlet.Neighbor.Value} cargo={cargo} width={forward.WidthPico} channels={forward.Channels.Count} natural_seams={forward.OceanLoads.Count}");
                }
                if(auditSubmergedExperiments)
                {
                var submerged=SuefMouthFullFanSection.ReadSubmerged(world,terminal,sections.Calibration);
                Assert.Equal(terminal.Approach.CenterDepthSumRaw,submerged.CenterDepthSumRaw);
                Assert.Equal((long)decimal.Ceiling(2m*fullFan[2].Incision!.DepthMicro),submerged.TargetDepthSumRaw);
                long? endpointBest=null;
                if(submerged.Status==SuefMouthFullFanSection.SubmergedStatus.ResolvedStation)
                {
                    var end=submerged.EndSection!;
                    Assert.NotNull(submerged.SubmergedRunMicro);
                    Assert.True(submerged.SubmergedRunMicro.Value>=0);
                    Assert.NotEmpty(submerged.EndContacts);
                    Assert.All(submerged.EndContacts,x=>Assert.InRange(x.NaturalOverlapWidthPico,0L,x.FootprintWidthPico));
                    if(submerged.CenterDepthSumRaw>=submerged.TargetDepthSumRaw)
                    {
                        long expected=checked((long)((Int128)terminal.Approach.RadialRunMicro*submerged.TargetDepthSumRaw/
                            ((Int128)terminal.Approach.ExposedDropSumRaw+submerged.CenterDepthSumRaw)));
                        Assert.Equal(expected,submerged.SubmergedRunMicro.Value);
                        Assert.Null(submerged.BoundaryDepthSumRaw);
                    }
                    else
                    {
                        Assert.True(submerged.BoundaryDepthSumRaw>=submerged.TargetDepthSumRaw);
                        Assert.True(submerged.SubmergedRunMicro.Value>=terminal.Approach.RadialRunMicro-terminal.Approach.ExposedRunMicro!.Value-1);
                    }
                    long gate=Math.Min(aperture,end.Section.EffectiveWidthPico!.Value);
                    if(submerged.CenterSection is { } center)
                        gate=Math.Min(gate,center.Section.EffectiveWidthPico!.Value);
                    var endOverlap=submerged.EndContacts.ToDictionary(x=>x.Face,x=>x.NaturalOverlapWidthPico);
                    endpointBest=0;
                    foreach(var outlet in receiving.Outlets)
                    {
                        var border=world.WaterGeometry.Borders[outlet.Edge];
                        long endWidth=SuefMouthReceivingWater.Corridor(receivingTile,endOverlap,border,gate);
                        Assert.InRange(endWidth,0L,Math.Min(gate,outlet.NaturalBorderWidthPico));
                        endpointBest=Math.Max(endpointBest.Value,endWidth);
                        Console.WriteLine($"GA_MOUTH_SUBMERGED_OUTLET seed={seed} river={terminal.Edge.Value} neighbor={outlet.Neighbor.Value} gate={gate} endpoint_overlap_corridor={endWidth}");
                    }
                }
                else
                {
                    Assert.Null(submerged.EndSection);
                    Assert.Empty(submerged.EndContacts);
                    Assert.Null(submerged.SubmergedRunMicro);
                }
                Console.WriteLine($"GA_MOUTH_SUBMERGED_RAY seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} status={submerged.Status} target_depth_sum={submerged.TargetDepthSumRaw} center_depth_sum={submerged.CenterDepthSumRaw} opposite_boundary_depth_sum={submerged.BoundaryDepthSumRaw} submerged_run_micro={submerged.SubmergedRunMicro} center_section={submerged.CenterSection?.Section.EffectiveWidthPico} endpoint_section={submerged.EndSection?.Section.EffectiveWidthPico} endpoint_overlap_sum={submerged.EndContacts.Sum(x=>x.NaturalOverlapWidthPico)} endpoint_best={endpointBest} old_best_overlap={bestOverlap}");
                SuefMouthFullFanSection.DescentReading? descent=null;
                if(submerged.Status==SuefMouthFullFanSection.SubmergedStatus.NoDeeperPointInRay)
                {
                    descent=SuefMouthFullFanSection.ReadDescent(world,terminal,sections.Calibration,submerged);
                    long? descentBest=null;
                    if(descent.Status==SuefMouthFullFanSection.DescentStatus.ResolvedStation)
                    {
                        var ray=descent.Ray!.Value;
                        var turn=descent.TurnSection!;
                        var end=descent.EndSection!;
                        Assert.True(ray.DepthSumRaw>submerged.TargetDepthSumRaw);
                        Assert.True(descent.SubmergedRunMicro>=terminal.Approach.RadialRunMicro-terminal.Approach.ExposedRunMicro!.Value-1);
                        Assert.NotEmpty(descent.EndContacts);
                        Assert.All(descent.EndContacts,x=>Assert.InRange(x.NaturalOverlapWidthPico,0L,x.FootprintWidthPico));
                        long gate=Math.Min(aperture,Math.Min(turn.Section.EffectiveWidthPico!.Value,end.Section.EffectiveWidthPico!.Value));
                        if(submerged.CenterSection is { } incoming)
                            gate=Math.Min(gate,incoming.Section.EffectiveWidthPico!.Value);
                        var source=descent.EndContacts.ToDictionary(x=>x.Face,x=>x.NaturalOverlapWidthPico);
                        descentBest=0;
                        foreach(var outlet in receiving.Outlets)
                        {
                            var border=world.WaterGeometry.Borders[outlet.Edge];
                            long width=SuefMouthReceivingWater.Corridor(receivingTile,source,border,gate);
                            Assert.InRange(width,0L,Math.Min(gate,outlet.NaturalBorderWidthPico));
                            descentBest=Math.Max(descentBest.Value,width);
                            Console.WriteLine($"GA_MOUTH_DESCENT_OUTLET seed={seed} river={terminal.Edge.Value} neighbor={outlet.Neighbor.Value} gate={gate} endpoint_overlap_corridor={width}");
                        }
                    }
                    else
                    {
                        Assert.Null(descent.EndSection);
                        Assert.Null(descent.SubmergedRunMicro);
                        Assert.Empty(descent.EndContacts);
                    }
                    Console.WriteLine($"GA_MOUTH_DESCENT seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} status={descent.Status} target_depth_sum={submerged.TargetDepthSumRaw} center_depth_sum={submerged.CenterDepthSumRaw} edge={descent.Ray?.Edge.Value} sample={descent.Ray?.Sample} radial_run={descent.Ray?.RunMicro} boundary_depth_sum={descent.Ray?.DepthSumRaw} submerged_run={descent.SubmergedRunMicro} turn_effective={descent.TurnSection?.Section.EffectiveWidthPico} endpoint_effective={descent.EndSection?.Section.EffectiveWidthPico} overlap_sum={descent.EndContacts.Sum(x=>x.NaturalOverlapWidthPico)} best={descentBest} prior_overlap={bestOverlap}");
                }
                var strip=SuefMouthFullFanSection.ReadChannelStrip(world,terminal,sections.Calibration,submerged,descent);
                if(submerged.Status==SuefMouthFullFanSection.SubmergedStatus.ResolvedStation||
                    descent?.Status==SuefMouthFullFanSection.DescentStatus.ResolvedStation)
                    Assert.NotEqual(SuefMouthFullFanSection.StripStatus.OutsidePilot,strip.Status);
                if(seed==20261223UL&&terminal.Edge.Value==21237UL)
                    Assert.Equal(SuefMouthFullFanSection.StripStatus.OutsidePilot,strip.Status);
                long? stripBest=null;
                if(strip.Tile is { } overlay)
                {
                    Assert.Equal(SuefMouthFullFanSection.StripStatus.Resolved,strip.Status);
                    Assert.Same(receivingTile.Faces,overlay.Faces);
                    Assert.Equal(receivingTile.Seams.Count,overlay.Seams.Count);
                    Assert.Equal(strip.AdditionalEffectivePico,overlay.Seams.Zip(receivingTile.Seams,
                        (after,before)=>after.Cut.EffectiveWidthPico!.Value-before.Cut.EffectiveWidthPico!.Value).Sum());
                    Assert.All(overlay.Seams.Zip(receivingTile.Seams),pair=>{
                        Assert.Equal(pair.First.First,pair.Second.First);
                        Assert.Equal(pair.First.Second,pair.Second.Second);
                        Assert.True(pair.First.Cut.EffectiveWidthPico>=pair.Second.Cut.EffectiveWidthPico);
                    });
                    long gate=Math.Min(aperture,strip.CandidateWidthPico!.Value);
                    stripBest=0;
                    foreach(var outlet in receiving.Outlets)
                    {
                        var border=world.WaterGeometry.Borders[outlet.Edge];
                        long improved=SuefMouthReceivingWater.Corridor(overlay,footprint,border,gate);
                        long natural=SuefMouthReceivingWater.Corridor(receivingTile,footprint,border,gate);
                        Assert.InRange(improved,natural,Math.Min(gate,outlet.NaturalBorderWidthPico));
                        stripBest=Math.Max(stripBest.Value,improved);
                        Console.WriteLine($"GA_MOUTH_STRIP_OUTLET seed={seed} river={terminal.Edge.Value} neighbor={outlet.Neighbor.Value} natural={natural} strip={improved}");
                    }
                }
                else
                {
                    Assert.NotEqual(SuefMouthFullFanSection.StripStatus.Resolved,strip.Status);
                    Assert.Null(strip.AdditionalEffectivePico);
                    Assert.Equal(0,strip.ChangedSeams);
                }
                Console.WriteLine($"GA_MOUTH_STRIP seed={seed} model={model} river={terminal.Edge.Value} status={strip.Status} turning={descent?.Status==SuefMouthFullFanSection.DescentStatus.ResolvedStation} beyond_center={submerged.TargetDepthSumRaw>submerged.CenterDepthSumRaw} changed_seams={strip.ChangedSeams} gain_pico={strip.AdditionalEffectivePico} candidate_width={strip.CandidateWidthPico} best={stripBest}");
                }
                long best=receiving.Outlets.Select(o=>o.ConditionalCorridorWidthPico).DefaultIfEmpty(0L).Max();
                Console.WriteLine($"GA_MOUTH_WET_CONTINUITY seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} open={receiving.Open} positive_radial={receiving.PositiveRadialContact} candidate={aperture} outlets={receiving.Outlets.Count} positive_outlets={receiving.Outlets.Count(o=>o.ConditionalCorridorWidthPico>0)} best_width={best} river_width={riverWidth}");
            }
            var work=SuefMouthDirectionalWork.Quote(p,terminal.Approach,original,edgeRate,mouthRate,consumers.Aquatic.SeaRate);
            Assert.Equal(work.RadialRunMicro,checked(work.ExposedRunMicro+work.WetRunMicro));
            var cutoff=SuefMouthDirectionalWork.SplitAtShoreline(terminal.Approach,edgeRate,mouthRate,consumers.Aquatic.SeaRate);
            Assert.Equal(work.Downstream.ReclassifiedHalfMoneyMicro,cutoff.DownHalfMicro);
            Assert.Equal(work.Upstream.ReclassifiedHalfMoneyMicro,cutoff.UpHalfMicro);
            Assert.Equal(terminal.Approach.CenterDepthSumRaw,cutoff.OceanDistanceNumerator);
            Assert.Equal(checked(terminal.Approach.CenterDepthSumRaw+terminal.Approach.ExposedDropSumRaw),cutoff.OceanDistanceDenominator);
            Assert.InRange(cutoff.OceanHalfMicro,1UL,consumers.Aquatic.SeaRate);
            Console.WriteLine($"GA_SHORELINE_SPLIT seed={seed} river={terminal.Edge.Value} water={terminal.Water.Value} river_down={cutoff.RiverDownHalfMicro} river_up={cutoff.RiverUpHalfMicro} sea={cutoff.OceanHalfMicro} sea_distance={cutoff.OceanDistanceNumerator}/{cutoff.OceanDistanceDenominator} total_down={cutoff.DownHalfMicro} total_up={cutoff.UpHalfMicro}");
            var riverLocation=FoundationAquaticLocation.River(terminal.Edge);
            var waterLocation=FoundationAquaticLocation.Sea(terminal.Water);
            // Some hydrological receivers are not operational water.
            // Only compare the old actual link if the existing graph admits it.
            var join=consumers.Aquatic.Join(riverLocation,waterLocation);
            if(join is { } admitted)
            {
                Assert.Equal(admitted.DownstreamUnitCostMicro,work.Downstream.PreviousHalfMoneyMicro);
                Assert.Equal(admitted.UpstreamUnitCostMicro,work.Upstream.PreviousHalfMoneyMicro);
            }
            Console.WriteLine($"GA_MOUTH_WORK seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} admitted={join.HasValue} edge_run={work.EdgeRunMicro} radial_run={work.RadialRunMicro} exposed_run={work.ExposedRunMicro} wet_run={work.WetRunMicro} previous_down={work.Downstream.PreviousHalfMoneyMicro} previous_up={work.Upstream.PreviousHalfMoneyMicro} reclassified_down={work.Downstream.ReclassifiedHalfMoneyMicro} reclassified_up={work.Upstream.ReclassifiedHalfMoneyMicro} metric_previous_down={work.Downstream.MetricPreviousHalfMoneyMicro} metric_previous_up={work.Upstream.MetricPreviousHalfMoneyMicro} metric_down={work.Downstream.MetricReclassifiedHalfMoneyMicro} metric_up={work.Upstream.MetricReclassifiedHalfMoneyMicro}");
            Console.WriteLine($"GA_MOUTH_PARTITION seed={seed} model={model} river={terminal.Edge.Value} water={terminal.Water.Value} operational=true edge_run={p.EdgeRunMicro} mouth_run={p.ExposedRunMicro} old_head={p.OldEdgeHeadSumRaw} prior_terminal_head={p.ExistingTerminalHeadSumRaw} edge_head={p.EdgeHeadSumRaw} mouth_head={p.MouthHeadSumRaw} old_gradient={old.UnitLengthHeadSumRaw} edge_gradient={p.EdgeUnitHeadSumRaw} mouth_gradient={p.MouthUnitHeadSumRaw} old_down={original.DownstreamUnitCostMicro} old_up={original.UpstreamUnitCostMicro} edge_down={edgeRate.DownstreamUnitCostMicro} edge_up={edgeRate.UpstreamUnitCostMicro} mouth_down={mouthRate.DownstreamUnitCostMicro} mouth_up={mouthRate.UpstreamUnitCostMicro}");
        }
        // Census only physically admitted exclusive shoreline resources;
        // a world without coincident receivers is a valid holdout.
        var registeredMouths=consumers.CreateAquaticAdmission().WaterFreight.ShorelineResources();
        // Census every actually admitted river/water join, including
        // lake connections which are not strict downstream sea mouths.
        var naturalProvider=consumers.CreateAquaticAdmission().WaterFreight;
        int directContacts=0,exposedContacts=0,uncoveredContacts=0,zeroOverlapContacts=0;
        foreach(var entry in _mouths.OrderBy(p=>p.Key.River.Value).ThenBy(p=>p.Key.Water.Value))
        {
            var key=(entry.Key.River.Value,entry.Key.Water.Value);
            if(registeredMouths.TryGetValue(key,out var registered))
            {
                Assert.True(entry.Value.Approach.RequiresContinuation);
                Assert.True(registered.LimitingWidthPico>0);
                Assert.All(registered.NaturalContacts.Values,width=>Assert.True(width>=0));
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
                    zeroOverlapContacts++;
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
                    Console.WriteLine($"GA_SHORELINE_ZERO_OVERLAP seed={seed} river={key.Item1} water={key.Item2} fluvial_width={registered.LimitingWidthPico} faces={registered.NaturalContacts.Count} tested_destinations={destinations.Length}");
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
        Assert.Equal(_mouths.Count,directContacts+exposedContacts+zeroOverlapContacts+uncoveredContacts);
        if(seed==104729UL||seed==65537UL||seed==20261223UL)
        {
            Assert.Equal(0,uncoveredContacts);
            Assert.Equal(0,zeroOverlapContacts);
        }
        if(seed==161803UL)Assert.True(zeroOverlapContacts>0);
        Console.WriteLine($"GA_SHORELINE_COVERAGE seed={seed} admitted={_mouths.Count} direct={directContacts} exposed={exposedContacts} zero_overlap={zeroOverlapContacts} uncovered={uncoveredContacts}");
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
