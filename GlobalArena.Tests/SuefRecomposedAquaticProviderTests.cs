using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedAquaticProviderTests
{
    [Fact]
    public void SharedFreightAndAdmissionUseActualHydraulicContacts()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var policy=config.Rules.Logistics;var lab=consumers.Aquatic;
        var admission=consumers.CreateAquaticAdmission();var freight=admission.WaterFreight;
        Assert.Equal(consumers.Binding,freight.RecomposedBinding);
        Assert.Equal(consumers.Binding,admission.LandTopology.RecomposedBinding);
        Assert.Throws<InvalidOperationException>(()=>{_ = freight.Identity;});
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        StrategicEdge Edge(StrategicEdgeId id)=>world.Topology.Edges[checked((int)id.Value-1)];
        StrategicVertex Vertex(StrategicVertexId id)=>world.Topology.Vertices[checked((int)id.Value-1)];
        var candidates=new HashSet<(FoundationAquaticLocation A,FoundationAquaticLocation B)>();
        void Pair(FoundationAquaticLocation a,FoundationAquaticLocation b)
        {
            int order=((int)a.Kind,a.Ordinal).CompareTo(((int)b.Kind,b.Ordinal));
            if(order!=0)candidates.Add(order<0?(a,b):(b,a));
        }
        foreach(var e in world.Topology.Edges)
        {
            var id=e.Id;var q=lab.Reaches.GetValueOrDefault(id);
            var reach=freight.QuoteNauticalReach(id,policy.RiverReferenceFlow,policy.RiverReferenceCargo);
            Assert.Equal(q is null,reach is null);
            if(q is not null)
            {
                Assert.Equal(q.Flow,reach!.FlowRaw);Assert.Equal(q.Capacity,reach.ReferenceCargoMicro);
                Assert.Equal(q.Rate,reach.FreeRate);Assert.Equal(q.FromVertex,reach.From);Assert.Equal(q.ToVertex,reach.To);
                Assert.True(q.Geometry.HasValue);
                var geometry=q.Geometry!.Value;
                Assert.Equal(id,geometry.Edge);Assert.Equal(q.Flow,geometry.FlowRaw);
                Assert.Equal(q.Head,geometry.HeadSumRaw);
                Assert.Equal(world.RiverGeometry[geometry.Link],geometry);
                Assert.InRange(q.ThermalAvailabilityMicro,1,FoundationFineRiverThermalNavigation.Scale);
                var directional=FoundationRiverDirectionalFreightPreview.Quote(policy.SeaRate,geometry.UnitLengthHeadSumRaw);
                ulong extra=FoundationRiverDirectionalFreightPreview.ProceduralExcess(q.Flow,geometry.UnitLengthHeadSumRaw,
                    q.ThermalAvailabilityMicro,policy.SeaRate);
                Assert.Equal(new FoundationRiverDirectionalRate(checked(directional.DownstreamUnitCostMicro+extra),
                    checked(directional.UpstreamUnitCostMicro+extra)),q.Rate);

                var a=FoundationAquaticLocation.River(id);
                foreach(var v in e.IncidentVertexIds)
                {
                    foreach(var other in Vertex(v).IncidentEdgeIds.Where(lab.Reaches.ContainsKey))
                        Pair(a,FoundationAquaticLocation.River(other));
                    foreach(var c in Vertex(v).IncidentCellIds)
                        Pair(a,FoundationAquaticLocation.Sea(c));
                }
            }
            if(e.IncidentCellIds.All(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.OpenWater))
                Pair(FoundationAquaticLocation.Sea(e.IncidentCellIds[0]),FoundationAquaticLocation.Sea(e.IncidentCellIds[1]));
        }
        int water=0,river=0,blocked=0;
        foreach(var (a,b) in candidates)
        {
            var expected=lab.Join(a,b);var link=freight.QuoteWaterLink(a,b);
            Assert.Equal(expected.HasValue,link is not null);
            if(link is null){blocked++;continue;}
            Assert.Equal(expected!.Value.DownstreamUnitCostMicro,link.AtoBHalfMicro);
            Assert.Equal(expected.Value.UpstreamUnitCostMicro,link.BtoAHalfMicro);
            var join=freight.ObserveJoin(a,b)!;
            var reverse=freight.QuoteWaterLink(b,a)!;
            Assert.Equal(link.AtoBHalfMicro,reverse.BtoAHalfMicro);
            if(a.Kind==FoundationAquaticLocationKind.SeaTile&&b.Kind==a.Kind)
            {
                Assert.True(join.OpenWaterBorder.HasValue);Assert.Contains(join.OpenWaterBorder.Value.FineStrategicEdgeId,lab.WaterBorders);
                Assert.Empty(join.RiverHalves);water++;
            }
            else
            {
                river++;Assert.NotEmpty(join.RiverHalves);
                foreach(var half in join.RiverHalves)
                {
                    var r=lab.Reaches[half.Edge];
                    Assert.True(half.Endpoint==r.FromVertex||half.Endpoint==r.ToVertex);
                }
                // Existing nautical clock uses the same directional rates
                // and half resources, including river load congestion.
                var leg=freight.QuoteNauticalLeg(a,b,1UL,policy.RiverReferenceFlow,policy.RiverReferenceCargo,
                    policy.Sensitivity.GroundMicro,1_000_000UL);
                Assert.NotNull(leg);Assert.Equal(link.AtoBHalfMicro,leg.FreeHalfMicro);
                Assert.True(leg.EffectiveHalfMicro>=leg.FreeHalfMicro);
                Assert.Equal(join.RiverHalves.Count,leg.RiverHalves.Count);
            }
        }
        Assert.True(water>0&&river>0&&blocked>0);
        // Compare actual operational river reaches to the common width
        // scale currently used by ocean borders and internal cuts.
        var comparisons=lab.Reaches.Values.Select(r=>SuefAquaticWidthCapacity.Compare(r.Geometry!.Value,
            SuefRiverHydraulicGeometry.TransverseSpanMicro(world.Topology,world.Geometry,r.Edge),
            policy.RiverReferenceFlow)).ToArray();
        Assert.NotEmpty(comparisons);
        var referenceEnvelope=comparisons.Min(r=>r.ReferenceWidthAtSpanMicro);
        var incompatible=comparisons.Count(r=>r.LegacyEquivalentWidthMicro>r.TransverseSpanMicro);
        Assert.True(referenceEnvelope>0);
        Assert.True(incompatible>0);
        var maxEquivalent=comparisons.Max(r=>r.LegacyEquivalentWidthMicro);
        var maxSea=world.WaterGeometry.Borders.Values.Where(b=>b.DirectPassage).Max(b=>b.Wet.WidthMicro);
        var minSea=world.WaterGeometry.Borders.Values.Where(b=>b.DirectPassage).Min(b=>b.Wet.WidthMicro);
        // The envelope is evidence only. Using it for this explicit
        // hypothetical calibration neither clamps channels nor chooses
        // a default river depth or changes any active cargo quote.
        foreach(var r in lab.Reaches.Values)
        {
            var compared=comparisons.Single(c=>c.Edge==r.Edge);
            var candidate=SuefAquaticWidthCapacity.CandidateSection(r.Geometry!.Value,new(referenceEnvelope,1_000L));
            Assert.InRange(candidate.WidthMicro,1L,compared.TransverseSpanMicro);
            Assert.Equal(FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(candidate.WidthMicro,
                SuefGeometricCrossing.Scale,policy.RiverReferenceCargo),
                SuefAquaticWidthCapacity.ForWidth(candidate.WidthMicro,policy.RiverReferenceCargo));
        }
        Console.WriteLine($"GA_AQUATIC_CALIBRATION rivers={comparisons.Length} incompatible={incompatible} reference_width_envelope={referenceEnvelope} min_transverse={comparisons.Min(r=>r.TransverseSpanMicro)} max_transverse={comparisons.Max(r=>r.TransverseSpanMicro)} min_legacy_equivalent={comparisons.Min(r=>r.LegacyEquivalentWidthMicro)} max_legacy_equivalent={maxEquivalent} min_open_width={minSea} max_open_width={maxSea} flow_ref={policy.RiverReferenceFlow} cargo_ref={policy.RiverReferenceCargo}");

        // Actual narrower-than-nominal water contact, admitted from the
        // same immutable world and a two-tile known territory.
        var narrow=world.WaterGeometry.Borders.Values
            .Where(b=>b.DirectPassage&&b.Wet.WidthMicro<b.FullWidthMicro)
            .OrderByDescending(b=>b.Wet.WidthMicro).First();
        var wa=FoundationAquaticLocation.Sea(narrow.First);var wb=FoundationAquaticLocation.Sea(narrow.Second);
        var physical=new PhysicalTacticalEdgeId(world.Topology.Parameters,narrow.Edge);
        var profile=freight.OpenWaterProfile(physical,policy.RiverReferenceCargo,policy.Sensitivity.RiverMicro)!;
        Assert.Equal(FoundationLogisticsResourceKind.OpenWaterBorder,profile.Resource.Kind);
        Assert.Equal(FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(narrow.Wet.WidthMicro,
            SuefGeometricCrossing.Scale,policy.RiverReferenceCargo),profile.NaturalReferenceCargoMicro);
        ulong full=FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(narrow.FullWidthMicro,
            SuefGeometricCrossing.Scale,policy.RiverReferenceCargo);
        Assert.True(profile.NaturalReferenceCargoMicro<full);
        var two= SuefRevealedTerritorySnapshot.FromPreparedFault(world,new[]{Tile(narrow.First),Tile(narrow.Second)});
        var sellerForWater=config.Roster.Civilizations.First();
        var localWater=consumers.CreateGroundCoast().CaptureKnown(two,sellerForWater);
        var admitted=admission.CaptureTerritory(two,Array.Empty<FoundationAquaticPortQuote>());
        Assert.Single(admitted.Links);
        var scope=new SuefAquaticResourceScope(freight,admitted.Ports,admitted.Links,policy.Sensitivity,
            policy.RiverReferenceFlow,policy.RiverReferenceCargo,policy.SeaLearningCargo,seller:sellerForWater);
        var graph=scope.Freeze(localWater.Land,null,0U);
        var ma=FoundationMixedLocation.Water(wa);var mb=FoundationMixedLocation.Water(wb);
        var ab=graph.FindRoutes(ma,new[]{mb})[mb]!;
        var ba=graph.FindRoutes(mb,new[]{ma})[ma]!;
        Assert.Single(ab.Links);Assert.Single(ba.Links);
        ulong load=profile.NaturalReferenceCargoMicro;
        var history=scope.Next(graph,new[]{(ma,ab,load),(mb,ba,load)},null,0U,1U,1U);
        var congested=Assert.Single(history.Quotes);
        Assert.Equal(profile,congested.Profile);
        Assert.Equal(checked(2UL*load),congested.ObservedCargoMicro);
        Assert.True(congested.ForwardNextSurchargeHalfMicro>0);
        Assert.Equal(congested.ForwardNextSurchargeHalfMicro,congested.ReverseNextSurchargeHalfMicro);
        var expectedRate=FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(profile.ForwardFreeHalfMicro,
            2UL*load,profile.NaturalReferenceCargoMicro,profile.PrimitiveSensitivityMicro);
        Assert.Equal(expectedRate,congested.ForwardNextRateHalfMicro);
        Assert.True(expectedRate>FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(profile.ForwardFreeHalfMicro,
            2UL*load,full,profile.PrimitiveSensitivityMicro));
        Assert.Single(history.Memory);
        Assert.Contains(FoundationUniversalUseConsolidationPreview.Sea(ma,mb),history.Memory.Keys);
        var nextGraph=scope.Freeze(localWater.Land,history,0U);
        Assert.Equal(expectedRate,Assert.Single(nextGraph.Links).AtoBHalfMicro);
        Console.WriteLine($"GA_WATER_BORDER_CAPACITY edge={narrow.Edge.Value} width={narrow.Wet.WidthMicro} nominal={narrow.FullWidthMicro} cargo={load} observed={congested.ObservedCargoMicro} surcharge={congested.ForwardNextSurchargeHalfMicro}");

        foreach(var id in lab.DiscontinuousBorders)
        {
            var cells=Edge(id).IncidentCellIds;
            Assert.Null(freight.QuoteWaterLink(FoundationAquaticLocation.Sea(cells[0]),FoundationAquaticLocation.Sea(cells[1])));
        }
        var lake=new StrategicCellId(16011UL);
        Assert.Equal(FoundationFineSurfaceKind.OpenWater,world.SurfaceAt(lake));
        Assert.False(freight.IsMilitaryWater(FoundationAquaticLocation.Sea(lake)));
        var shore=world.Topology.Cells[checked((int)lake.Value-1)].AdjacentCellIds.First(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.Land);
        var seller=config.Roster.Civilizations.First();
        var ground=consumers.CreateGroundCoast();
        var local=SuefRevealedTerritorySnapshot.FromPreparedFault(world,new[]{Tile(lake),Tile(shore)});
        var coast=Assert.Single(ground.CaptureKnown(local,seller).Coasts);
        var services=admission.CaptureTerritory(local,new[]{coast.Quote});
        Assert.Equal(new[]{FoundationAquaticLocation.Sea(lake)},services.Water.ToArray());
        Assert.Equal(coast.Quote,Assert.Single(services.Ports));
        Assert.Empty(admission.CaptureTerritory(local,Array.Empty<FoundationAquaticPortQuote>()).Ports);
        Assert.Null(freight.QuoteWaterLink(default,FoundationAquaticLocation.Sea(lake)));
        Assert.Null(freight.QuoteWaterLink(FoundationAquaticLocation.Sea(new StrategicCellId(ulong.MaxValue)),FoundationAquaticLocation.Sea(lake)));
        var bank=lab.Banks.First();var edge=Edge(bank.Edge);
        var bankAccess=new FoundationAquaticBankAccess(bank.Cell,FoundationAquaticLocation.River(bank.Edge));
        var port=new FoundationAquaticPortQuote(bankAccess,bank.Rate,policy.Construction.CoastBaseCostMoneyMicro,policy.CoastCargo);
        var revealed=edge.IncidentCellIds.Concat(edge.IncidentVertexIds.SelectMany(v=>Vertex(v).IncidentCellIds)).Distinct().Select(Tile);
        var bankScope=SuefRevealedTerritorySnapshot.FromPreparedFault(world,revealed);
        Assert.NotNull(admission.RiverBankResource(bankAccess));
        Assert.Contains(port,admission.CaptureTerritory(bankScope,new[]{port}).Ports);
        var hidden=SuefRevealedTerritorySnapshot.FromPreparedFault(world,new[]{Tile(bank.Cell)});
        Assert.Empty(admission.CaptureTerritory(hidden,new[]{port}).Ports);
        var donorScout=new SuefMovementExplorationCandidate(donor.Surface,Tile(shore),donor.Surface.GameplayRiverCutoffRaw!.Value);
        Assert.Throws<ArgumentException>(()=>admission.Capture(donorScout,Array.Empty<FoundationAquaticPortQuote>()));
        Console.WriteLine($"GA_FAULT_AQUATIC water_links={water} river_links={river} blocked_candidates={blocked} discontinuous={lab.DiscontinuousBorders.Count} reaches={lab.Reaches.Count} banks={lab.Banks.Count}");
    }
}
