using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedAquaticProviderTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SharedFreightAndAdmissionUseActualHydraulicContacts(bool calibrated)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=calibrated?new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL):null;
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration);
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
                var commercial=freight.QuoteCommercialReach(id,policy.RiverReferenceFlow,policy.RiverReferenceCargo)!;
                Assert.Equal(q.Rate,commercial.FreeRate);
                Assert.Equal(calibration is null?q.Capacity:SuefAquaticWidthCapacity.ForPreciseSection(
                    world.RiverSections!.Reaches[q.Geometry!.Value.Link].Limiting.Section,calibration.CargoPerGaWidth),commercial.ReferenceCargoMicro);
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
        ulong density=calibration?.CargoPerGaWidth??policy.RiverReferenceCargo;
        long width=calibration is null?narrow.Wet.WidthMicro:narrow.Wet.EffectiveWidthPico!.Value;
        Assert.Equal(SuefAquaticWidthCapacity.ForQuanta(width,calibration is null?1_000_000L:SuefGeometricWater.EffectiveScale,density),profile.NaturalReferenceCargoMicro);
        ulong full=SuefAquaticWidthCapacity.ForWidth(narrow.FullWidthMicro,density);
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
        var expectedRate=profile.FractionalReference is { } exact?
            FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(profile.ForwardFreeHalfMicro,
                2UL*load,exact,profile.PrimitiveSensitivityMicro).ToUInt64():
            FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(profile.ForwardFreeHalfMicro,
                2UL*load,profile.NaturalReferenceCargoMicro,profile.PrimitiveSensitivityMicro);
        Assert.Equal(calibrated,profile.FractionalReference.HasValue);
        if(calibrated)Assert.Equal(SuefAquaticWidthCapacity.ExactForSection(narrow.Wet,density),profile.FractionalReference!.Value);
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
        if(calibration is not null)
        {
            // Force one actual admitted river junction through the same
            // commercial resource ledger, not a stand-alone capacity test.
            var pair=candidates.First(p=>p.A.Kind==FoundationAquaticLocationKind.RiverEdge&&
                p.B.Kind==p.A.Kind&&freight.QuoteWaterLink(p.A,p.B) is not null);
            var riverKnown=new[]{pair.A,pair.B}.SelectMany(loc=>Edge(new(loc.Ordinal)).IncidentVertexIds)
                .SelectMany(v=>Vertex(v).IncidentCellIds).Distinct().Select(Tile);
            var known=SuefRevealedTerritorySnapshot.FromPreparedFault(world,riverKnown);
            var localRiver=ground.CaptureKnown(known,seller);
            var service=admission.CaptureTerritory(known,Array.Empty<FoundationAquaticPortQuote>()).Links
                .Single(l=>(l.A==pair.A&&l.B==pair.B)||(l.A==pair.B&&l.B==pair.A));
            var riverScope=new SuefAquaticResourceScope(freight,Array.Empty<FoundationAquaticPortQuote>(),
                new[]{service},policy.Sensitivity,policy.RiverReferenceFlow,policy.RiverReferenceCargo,
                policy.SeaLearningCargo,seller:seller);
            var riverGraph=riverScope.Freeze(localRiver.Land,null,0U);
            var from=FoundationMixedLocation.Water(pair.A);var to=FoundationMixedLocation.Water(pair.B);
            var route=riverGraph.FindRoutes(from,new[]{to})[to]!;
            Assert.Single(route.Links);
            var closed=riverScope.Next(riverGraph,new[]{(from,route,1_000_000UL)},null,0U,1U,1U);
            var observed=closed.Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.RiverHalfReach).ToArray();
            Assert.Equal(2,observed.Length);
            foreach(var q in observed)
            {
                var id=new StrategicEdgeId(q.Profile.Resource.Primary);
                var physicalReach=lab.Reaches[id];
                var section=world.RiverSections!.Reaches[physicalReach.Geometry!.Value.Link].Limiting.Section;
                Assert.Equal(SuefAquaticWidthCapacity.ForPreciseSection(section,density),q.Profile.NaturalReferenceCargoMicro);
                Assert.Equal(SuefAquaticWidthCapacity.ExactForSection(section,density),q.Profile.FractionalReference!.Value);
                Assert.Equal(FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(q.Profile.ForwardFreeHalfMicro,
                    q.ObservedCargoMicro,q.Profile.FractionalReference.Value,q.Profile.PrimitiveSensitivityMicro).ToUInt64(),q.ForwardNextRateHalfMicro);
                Assert.Equal(1_000_000UL,q.ObservedCargoMicro);
            }
            Console.WriteLine($"GA_EFFECTIVE_RIVER_CLOSE halves={observed.Length} cargo=1000000 capacities={string.Join(",",observed.Select(q=>q.Profile.NaturalReferenceCargoMicro))} surcharges={string.Join(",",observed.Select(q=>q.ForwardNextSurchargeHalfMicro))}");
        }
        Console.WriteLine($"GA_FAULT_AQUATIC water_links={water} river_links={river} blocked_candidates={blocked} discontinuous={lab.DiscontinuousBorders.Count} reaches={lab.Reaches.Count} banks={lab.Banks.Count}");
    }
}
