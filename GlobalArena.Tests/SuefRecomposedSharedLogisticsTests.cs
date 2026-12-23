using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedSharedLogisticsTests
{
    [Fact]
    public void MixedResourcesAndDetachedHistoryRetainActualGeography()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,config.Rules.FounderMinimumCropOutputMicro);
        var state=SuefNewGame.ComposeFaultGenesis(consumers,founders,config.Roster,config.Rules.Nutrition);
        var provider=consumers.CreateLogisticsOpening();var policy=config.Rules.Cycle;
        var eligible=config.Roster.Civilizations.ToDictionary(o=>o,o=>(IReadOnlySet<FoundationAquaticBankAccess>)new HashSet<FoundationAquaticBankAccess>());
        var capture=provider.CaptureOpening(state,eligible);
        capture.Shared.RequireCyclePolicy(policy);
        var first=capture.Shared.Freeze(capture.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        foreach(var owner in eligible.Keys)
        {
            var graph=first.Sellers[owner].Autonomy.Graph;
            Assert.Equal(consumers.Binding,graph.RecomposedBinding);
            Assert.DoesNotContain(graph.Links,l=>l.Kind==FoundationMixedFreightLinkKind.PortAccess);
            Assert.Equal(capture.Land[owner].MixedGroundLinks.Count,graph.Links.Count(l=>l.Kind==FoundationMixedFreightLinkKind.Ground));
        }
        var ownerWithRoute=capture.Land.First(p=>p.Value.MixedGroundLinks.Count>0);
        var ground=ownerWithRoute.Value.MixedGroundLinks[0];
        var origin=new StrategicCellId(ground.A.Ordinal);var target=new StrategicCellId(ground.B.Ordinal);
        var route=first.Sellers[ownerWithRoute.Key].FindRoute(origin,target);
        Assert.NotNull(route);
        const string unit="GA_TEST_CARGO";
        const ulong cargo=2_000_000UL;
        var evidence=new FoundationAutonomyDeliveryEvidence(1UL,new CommodityId(1U),cargo,unit,ground.A,ground.B,route.Route);
        var deliveries=eligible.Keys.ToDictionary(o=>o,o=>(IReadOnlyList<FoundationAutonomyDeliveryEvidence>)(o==ownerWithRoute.Key?
            new[]{evidence}:Array.Empty<FoundationAutonomyDeliveryEvidence>()));
        var history=capture.Shared.Next(first,unit,deliveries,policy.CongestionRelaxation,policy.LearningRelaxation);
        Assert.Contains(history.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.GroundCrossing&&q.ObservedCargoMicro==cargo);
        var checkpoint=history.CaptureCheckpoint();Assert.Equal(consumers.Binding,checkpoint.RecomposedBinding);
        Assert.Throws<InvalidOperationException>(()=>{_ = checkpoint.Identity;});
        var repeat=provider.CaptureOpening(state,eligible);
        var restored=repeat.Shared.Restore(checkpoint);
        Assert.Equal(checkpoint.ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            restored.CaptureCheckpoint().ReadSurcharges().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        Assert.Equal(checkpoint.ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray(),
            restored.CaptureCheckpoint().ReadResiduals().OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary).ToArray());
        var repriced=repeat.Shared.Freeze(repeat.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,restored,policy.PenaltyMicro);
        Assert.Equal(consumers.Binding,repriced.Sellers[ownerWithRoute.Key].Autonomy.Graph.RecomposedBinding);
        // Explicit detached local two-beach lake voyage: the same native
        // graph and audit, with separate terminal profiles at each shore.
        var lake=new StrategicCellId(16011UL);
        var shores=world.Topology.Cells[checked((int)lake.Value-1)].AdjacentCellIds
            .Where(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land).Take(2).ToArray();
        Assert.Equal(2,shores.Length);
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        var territory=SuefRevealedTerritorySnapshot.FromPreparedFault(world,shores.Append(lake).Select(Tile));
        var local=consumers.CreateGroundCoast().CaptureKnown(territory,ownerWithRoute.Key);
        var admission=consumers.CreateAquaticAdmission();
        var services=admission.CaptureTerritory(territory,local.Coasts.Select(c=>c.Quote));
        Assert.Equal(2,services.Ports.Count);
        var aquatic=new SuefAquaticResourceScope(admission.WaterFreight,services.Ports,services.Links,policy.Sensitivity,
            policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,seller:ownerWithRoute.Key);
        var graphLocal=aquatic.Freeze(local.Land,null,0U);
        var a=FoundationMixedLocation.Ground(shores[0]);var b=FoundationMixedLocation.Ground(shores[1]);
        var voyage=graphLocal.FindRoutes(a,new[]{b})[b];Assert.NotNull(voyage);Assert.Equal(2,voyage.Links.Count);
        Assert.All(voyage.Links,l=>Assert.Equal(FoundationMixedFreightLinkKind.PortAccess,l.Kind));
        var lakeHistory=aquatic.Next(graphLocal,new[]{(a,voyage,cargo)},null,0U,policy.CongestionRelaxation,policy.LearningRelaxation);
        Assert.Equal(2,lakeHistory.Quotes.Count);
        Assert.All(lakeHistory.Quotes,q=>Assert.Equal(cargo,q.ObservedCargoMicro));
        var native=new SuefPreparedAquaticFreight(donor.Surface,config.Rules.Logistics.SeaRate);
        Assert.Throws<ArgumentException>(()=>new SuefFrozenMixedFreight(local.Land,native,
            Array.Empty<FoundationAquaticPortQuote>(),Array.Empty<SuefAdmittedWaterLink>()));
        // Foreign raw geography and incomplete owner eligibility fail closed.
        Assert.Throws<ArgumentException>(()=>provider.CaptureOpening(state,new Dictionary<CivilizationId,IReadOnlySet<FoundationAquaticBankAccess>>()));
        Console.WriteLine($"GA_FAULT_SHARED sellers={eligible.Count} resources={capture.Shared.ReadProfiles().Count} loaded={history.Quotes.Count(q=>q.ObservedCargoMicro>0)} lake_ports={lakeHistory.Quotes.Count}");
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void ActualSeaTransitClosesAcrossSellersAndRestoresInteriorPrices(bool calibrated,bool extreme)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var calibration=calibrated?new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),extreme?1UL:100_000_000UL):null;
        var world=SuefPreparedFaultWorld.Prepare(donor,true,calibration);
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var policy=config.Rules.Cycle;
        var admission=consumers.CreateAquaticAdmission();
        var book=admission.WaterFreight.Interior!;
        var ground=consumers.CreateGroundCoast();
        var owners=config.Roster.Civilizations.Take(2).ToArray();
        var water=world.WaterGeometry;
        IEnumerable<StrategicCellId> Adjacent(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds;
        IEnumerable<StrategicCellId> Shores(StrategicCellId id)=>Adjacent(id)
            .Where(c=>world.SurfaceAt(c)==FoundationFineSurfaceKind.Land);
        var contacts=water.Borders.Values.Where(b=>b.DirectPassage)
            .SelectMany(b=>new[]{(At:b.First,Other:b.Second),(At:b.Second,Other:b.First)})
            .ToLookup(p=>p.At,p=>p.Other);
        // Select a real three-tile corridor with no direct sea shortcut
        // and two nonadjacent shores. No hardcoded founder location.
        var candidate=(from middle in water.Tiles.Values.Where(t=>t.Open).OrderBy(t=>t.Cell.Value)
            from a in contacts[middle.Cell]
            from b in contacts[middle.Cell]
            where a.Value<b.Value&&!contacts[a].Contains(b)
            from left in Shores(a)
            from right in Shores(b)
            where left!=right&&!Adjacent(left).Contains(right)&&book.CanPass(a,middle.Cell,b)&&book.Quote(a,middle.Cell,b)!.Geometry.WidthQuanta>=book.WidthScale/10
            select (A:a,Middle:middle.Cell,B:b,Left:left,Right:right)).First();
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(world.Topology.Parameters,id);
        var known=SuefRevealedTerritorySnapshot.FromPreparedFault(world,
            new[]{candidate.A,candidate.Middle,candidate.B,candidate.Left,candidate.Right}.Select(Tile));
        var start=new FoundationAquaticBankAccess(candidate.Left,FoundationAquaticLocation.Sea(candidate.A));
        var finish=new FoundationAquaticBankAccess(candidate.Right,FoundationAquaticLocation.Sea(candidate.B));
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        foreach(var owner in owners)
        {
            var local=ground.CaptureKnown(known,owner);
            var services=admission.CaptureTerritory(known,local.Coasts.Select(c=>c.Quote)
                .Where(q=>q.Access==start||q.Access==finish));
            Assert.Equal(2,services.Ports.Count);
            land.Add(owner,local.Land);
            scopes.Add(owner,new SuefAquaticResourceScope(admission.WaterFreight,services.Ports,services.Links,
                policy.Sensitivity,policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,
                policy.SeaLearningCargoMicro,seller:owner));
        }
        var shared=new SuefAquaticResourceScope.Shared(scopes,land,policy.Sensitivity.GroundMicro);
        var opening=shared.Freeze(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        // Controlled voyage witness: the larger density needs a larger load
        // to exercise nonzero maritime surcharge. Not simulated demand.
        ulong cargo=calibrated?100_000_000UL:1_000_000UL;
        const string unit="GA_INTERIOR_TEST";
        var deliveries=new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>();
        for(int i=0;i<owners.Length;i++)
        {
            var from=i==0?candidate.Left:candidate.Right;var to=i==0?candidate.Right:candidate.Left;
            var result=opening.Sellers[owners[i]].FindRoute(from,to)!;
            Assert.NotNull(result);
            Assert.Equal(2,Assert.Single(result.Route.Steps).MaritimeLeg!.AquaticWitness.Count);
            deliveries.Add(owners[i],new[]{new FoundationAutonomyDeliveryEvidence((ulong)i+1,
                new CommodityId(1U),cargo,unit,FoundationMixedLocation.Ground(from),FoundationMixedLocation.Ground(to),result.Route)});
        }
        var history=shared.Next(opening,unit,deliveries,1U,1U);
        var passage=book.Quote(candidate.A,candidate.Middle,candidate.B)!;
        var expected=book.Project(new[]{book.Allocate(passage,cargo),book.Allocate(
            book.Quote(candidate.B,candidate.Middle,candidate.A)!,cargo)});
        var actual=history.Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam).ToArray();
        Assert.Equal(expected.Count,actual.Length);
        foreach(var load in expected)
        {
            var q=Assert.Single(actual,q=>q.Profile.Resource==SuefInteriorWaterTransit.Resource(load.Resource));
            Assert.Equal(load.CargoMicro,q.ObservedCargoMicro);
            var section=world.WaterGeometry.Tiles[load.Resource.Cell].Seams.Single(s=>
                SuefInteriorWaterTransit.SeamKey.Of(load.Resource.Cell,s.First,s.Second)==load.Resource).Cut;
            Assert.Equal(book.WidthScale,load.WidthScale);
            Assert.Equal(calibrated?section.EffectiveWidthPico!.Value:section.WidthMicro,load.WidthQuanta);
            Assert.True(load.WidthQuanta>0);
            Assert.Equal(SuefAquaticWidthCapacity.ForQuanta(load.WidthQuanta,load.WidthScale,
                calibration?.CargoPerGaWidth??policy.RiverReferenceCargoMicro),q.Profile.NaturalReferenceCargoMicro);
            Assert.Equal(calibrated,q.Profile.FractionalReference.HasValue);
            if(calibrated)
            {
                Assert.Equal(SuefAquaticWidthCapacity.ExactForQuanta(load.WidthQuanta,load.WidthScale,calibration!.CargoPerGaWidth),q.Profile.FractionalReference!.Value);
                Assert.Equal(FoundationCapitalSensitiveCongestionPreview.CalculateFiniteTargetRate(q.Profile.ForwardFreeHalfMicro,
                    q.ObservedCargoMicro,q.Profile.FractionalReference.Value,q.Profile.PrimitiveSensitivityMicro),q.ForwardExactRate);
            }
            Assert.Equal(q.ForwardExact,q.ReverseExact);
        }
        Assert.Contains(actual,q=>q.HasSurcharge);
        if(calibrated)
        {
            var t=water.Tiles[candidate.Middle];
            var a=water.Borders.Values.Single(b=>(b.First==candidate.A&&b.Second==candidate.Middle)||(b.Second==candidate.A&&b.First==candidate.Middle));
            var b=water.Borders.Values.Single(b=>(b.First==candidate.B&&b.Second==candidate.Middle)||(b.Second==candidate.B&&b.First==candidate.Middle));
            Assert.Equal(t.PreciseEffectiveCorridor(a.Edge,a.Quarters,b.Edge,b.Quarters).WidthQuanta,passage.Geometry.WidthQuanta);
            Assert.Equal(SuefGeometricWater.EffectiveScale,passage.Geometry.WidthScale);
            Assert.True(passage.Geometry.WidthMicro<t.CorridorWidthMicro(a.Edge,a.Quarters,b.Edge,b.Quarters));
        }
        var restored=shared.Restore(history.CaptureCheckpoint());
        Assert.Equal(history.CaptureCheckpoint().Profiles.ToArray(),restored.CaptureCheckpoint().Profiles.ToArray());
        // Controlled market inputs on the actual admitted shores. Unlike
        // the prior forced voyage, the allocator chooses every delivery.
        var item=policy.Cargo.Commodities.First();
        const ulong goods=1_000_000UL;
        var demand=new[]{
            new FoundationPhysicalCommodityDemandLine(Tile(candidate.Left),owners[0],item,1,goods),
            new FoundationPhysicalCommodityDemandLine(Tile(candidate.Right),owners[1],item,1,100UL*goods)};
        var lots=new[]{
            new FoundationPhysicalSupplyLot(Tile(candidate.Left),owners[0],PhysicalWorkerOccupation.Agriculture,item,1,goods),
            new FoundationPhysicalSupplyLot(Tile(candidate.Right),owners[1],PhysicalWorkerOccupation.Agriculture,item,1,goods)};
        var market=new FoundationPhysicalCommodityMarketInputs(demand,demand.Select(d=>
            new FoundationPhysicalCommodityMarketDemand(d.Tile,d.Commodity,d.WorkerCount,d.DemandMicro)).ToArray(),
            lots,policy.Cargo.Commodities,2,101UL*goods,2UL*goods);
        var taxes=owners.ToDictionary(o=>o,_=>0U);
        var marketOpening=shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,restored,0U);
        // A real land destination outside the seller's revealed graph
        // belongs to global demand but must never enter its route frontier.
        var sellerOpening=marketOpening.Sellers[owners[0]];
        var knownGround=sellerOpening.Graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
            .Select(n=>new StrategicCellId(n.Ordinal)).ToHashSet();
        var unknown=world.Topology.Cells.Select(t=>t.Id)
            .First(id=>world.SurfaceAt(id)==FoundationFineSurfaceKind.Land&&!knownGround.Contains(id));
        var frontier=sellerOpening.CreateSearch();
        var filtered=sellerOpening.FindKnownRoutes(frontier,candidate.Left,
            new[]{candidate.Right,unknown,candidate.Right});
        Assert.Equal(2,filtered.Count);
        Assert.NotNull(filtered[candidate.Right]);
        Assert.Null(filtered[unknown]);
        Assert.Throws<ArgumentException>(()=>sellerOpening.FindKnownRoutes(frontier,unknown,new[]{candidate.Left}));
        Assert.Throws<ArgumentException>(()=>frontier.FindExactRoutes(candidate.Left,new[]{unknown}));
        var close=SuefEconomicClose.EvaluateExact(marketOpening,market,policy.Cargo,taxes,owners,2UL*goods,1U,1U);
        Assert.Equal(2UL*goods,close.Market.SoldGoodsMicro);
        Assert.Equal(close.Market.GrossScaled,close.Market.FreightScaled+close.Market.TreasuryCreditScaled);
        Assert.All(close.Accounting.Lines,l=>Assert.True(l.SellerNetScaled.Sign>=0));
        Assert.All(close.Market.Sales,s=>Assert.NotNull(s.ExactAutonomyRoute));
        string scenario=extreme?"extreme":calibrated?"calibrated":"default";
        SuefEconomicCloseResult RunExact(SuefAquaticResourceScope.Shared.History? prior)
            =>SuefEconomicClose.EvaluateExact(shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,
                policy.AutonomyLaw,prior,0U),market,policy.Cargo,taxes,owners,2UL*goods,1U,1U);
        SuefEconomicCloseResult RunLegacy(SuefAquaticResourceScope.Shared.History? prior)
            =>SuefEconomicClose.Evaluate(shared.Freeze(land,policy.ReferenceAutonomyHalfEdges,
                policy.AutonomyLaw,prior,0U),market,policy.Cargo,taxes,owners,2UL*goods,1U,1U);
        void SameClose(SuefEconomicCloseResult expectedClose,SuefEconomicCloseResult observed)
        {
            Assert.Equal(expectedClose.Market.SoldGoodsMicro,observed.Market.SoldGoodsMicro);
            Assert.Equal(expectedClose.Market.RemoteGoodsMicro,observed.Market.RemoteGoodsMicro);
            Assert.Equal(expectedClose.Accounting.Lines.ToArray(),observed.Accounting.Lines.ToArray());
            Assert.Equal(expectedClose.NextAquaticHistory.Quotes.ToArray(),observed.NextAquaticHistory.Quotes.ToArray());
        }
        SuefAdaptivePerformanceAudit.Run("corridor_"+scenario+"_exact_loaded",()=>RunExact(restored),
            x=>SameClose(close,x),x=>x.NextAquaticHistory.Quotes);
        // Free-history comparison uses the identical real geometry and
        // input demand, but actually sells goods through the water route.
        var freeExact=RunExact(null);
        Assert.True(freeExact.Market.RemoteGoodsMicro>0);
        SuefAdaptivePerformanceAudit.Run("corridor_"+scenario+"_exact_free",()=>RunExact(null),
            x=>SameClose(freeExact,x),x=>x.NextAquaticHistory.Quotes);
        if(!extreme)
        {
            var freeLegacy=RunLegacy(null);
            SameClose(freeExact,freeLegacy);
            SuefAdaptivePerformanceAudit.Run("corridor_"+scenario+"_legacy_free",()=>RunLegacy(null),
                x=>SameClose(freeLegacy,x),x=>x.NextAquaticHistory.Quotes);
            SuefAdaptivePerformanceAudit.Run("corridor_"+scenario+"_legacy_loaded",()=>RunLegacy(restored),
                x=>SameClose(close,x),x=>x.NextAquaticHistory.Quotes);
        }
        Console.WriteLine($"GA_ADAPTIVE_WORKLOAD scenario={scenario} loaded_remote={close.Market.RemoteGoodsMicro} free_remote={freeExact.Market.RemoteGoodsMicro} goods={close.Market.SoldGoodsMicro} vertices={sellerOpening.Graph.Locations.Count} links={sellerOpening.Graph.Links.Count}");
        if(extreme)
        {
            Assert.Equal(0UL,close.Market.RemoteGoodsMicro);
            Assert.All(close.Market.Sales,s=>Assert.Equal(s.Source,s.Destination));
            Assert.All(close.Market.RouteAudits,a=>Assert.Empty(a.InteriorTransits));
            Assert.All(close.NextAquaticHistory.Quotes,q=>Assert.Equal(0UL,q.ObservedCargoMicro));
            Assert.All(close.NextAquaticHistory.Quotes,q=>Assert.False(q.HasSurcharge));
            var recovered=shared.Restore(close.NextAquaticHistory.CaptureCheckpoint());
            var reopened=shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,recovered,0U);
            var recovery=SuefEconomicClose.EvaluateExact(reopened,market,policy.Cargo,taxes,owners,2UL*goods,1U,1U);
            Assert.Equal(2UL*goods,recovery.Market.SoldGoodsMicro);
            Assert.True(recovery.Market.RemoteGoodsMicro>0);
            Console.WriteLine($"GA_WIDE_MARKET_CLOSE tile={candidate.Middle.Value} sold={close.Market.SoldGoodsMicro} remote={close.Market.RemoteGoodsMicro} recovered_remote={recovery.Market.RemoteGoodsMicro} credits={close.Market.TreasuryCreditScaled} idle=true");
        }
        else
        {
            var conventional=shared.Freeze(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,restored,0U);
            var oldClose=SuefEconomicClose.Evaluate(conventional,market,policy.Cargo,taxes,owners,2UL*goods,1U,1U);
            Assert.Equal(oldClose.Accounting.Lines.ToArray(),close.Accounting.Lines.ToArray());
            Assert.Equal(oldClose.Accounting.Accounts.ToArray(),close.Accounting.Accounts.ToArray());
            Assert.Equal(oldClose.Market.MarketTotals.ToArray(),close.Market.MarketTotals.ToArray());
            Assert.Equal(oldClose.NextAquaticHistory.Quotes.ToArray(),close.NextAquaticHistory.Quotes.ToArray());
            Console.WriteLine($"GA_EXACT_MARKET_PARITY calibrated={calibrated} sold={close.Market.SoldGoodsMicro} remote={close.Market.RemoteGoodsMicro} parity=true");
        }
        if(extreme)
        {
            // Same actual audited voyages as the ordinary calibrated
            // case. Deliberately small density is an extreme arithmetic
            // fixture, not a proposed global calibration.
            Assert.Contains(actual,q=>q.RequiresWideRate);
            var snapshot=history.CaptureCheckpoint();
            var exact=snapshot.ReadExactSurcharges();
            var after=restored.CaptureCheckpoint().ReadExactSurcharges();
            Assert.Equal(exact.Count,after.Count);
            Assert.All(exact,p=>Assert.Equal(p.Value,after[p.Key]));
            Assert.Throws<OverflowException>(()=>snapshot.ReadSurcharges());
            var row=actual.OrderByDescending(q=>q.ForwardExact).First();
            Assert.True(row.ForwardExact.Tier>0);
            // Directly verify the production history update kernel's
            // idle relaxation on all restored physical rows. Opening
            // route quotation is still a checked legacy boundary.
            var idleExact=FoundationLogisticsResourceCongestionPreview.NextSparseExact(
                restored.Quotes.Select(q=>q.Profile),Array.Empty<FoundationLogisticsResourceLoad>(),1U,after);
            Assert.All(idleExact,q=>Assert.False(q.HasSurcharge));
            Assert.Throws<OverflowException>(()=>shared.Freeze(land,policy.ReferenceAutonomyHalfEdges,
                policy.AutonomyLaw,restored,0U));
            var exactOpening=scopes[owners[0]].FreezeExactOpening(land[owners[0]],policy.ReferenceAutonomyHalfEdges,
                policy.AutonomyLaw,restored.View(owners[0]),0U);
            var search=exactOpening.CreateSearch();
            var route=search.FindExactRoutes(candidate.Left,new[]{candidate.Right})[candidate.Right]!;
            Assert.NotNull(route);
            Assert.True(route.Cost.Tier>0);
            Assert.Equal(4,route.Steps.Count);
            Assert.Equal(route.Cost,route.Steps[^1].TotalAfter);
            Assert.Contains(route.Steps,s=>s.Interior.Tier>0);
            var charges=route.Steps.Aggregate(default(FoundationWideMoney),(sum,s)=>sum+s.Additive+s.Interior);
            var distance=route.Steps.Aggregate(0UL,(sum,s)=>checked(sum+s.SeaDistance));
            // Recompute the nonlinear sea component independently.
            // Named arguments prevent swapping autonomy distance and capability.
            var seaReference=scopes[owners[0]].FreezeAutonomy(
                land[owners[0]],policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw).SeaReference;
            Assert.True(route.Steps[0].Capability>=FoundationMaritimeAutonomyPreview.CapabilityScale);
            var sea=FoundationMaritimeAutonomyPreview.Quote(
                seaReferenceUnitCostMicro:seaReference,
                distanceHalfEdges:distance,
                referenceAutonomyHalfEdges:policy.ReferenceAutonomyHalfEdges,
                capabilityMicro:route.Steps[0].Capability,
                law:policy.AutonomyLaw);
            Assert.Equal(charges+new FoundationWideMoney(sea),route.Cost);
            var delivery=new FoundationExactAutonomyDeliveryEvidence(1,new CommodityId(1U),cargo,unit,
                FoundationMixedLocation.Ground(candidate.Left),FoundationMixedLocation.Ground(candidate.Right),route);
            var exactAudit=FoundationMixedRouteAuditor.AuditSuefExact(exactOpening,unit,new[]{delivery});
            var receipt=Assert.Single(exactAudit.Deliveries);
            Assert.Equal(4,receipt.Steps.Count);
            Assert.Equal(cargo,exactAudit.DeliveredCargoMicro);
            Assert.Equal(checked(cargo*4UL),exactAudit.TraversalCargoMicro);
            Assert.All(exactAudit.Loads,l=>Assert.Equal(cargo,l.CargoMicro));
            Assert.Single(exactAudit.InteriorTransits);
            Assert.Contains(receipt.Steps,s=>s.PhysicalExact.Tier>0);
            Assert.Equal(route.Cost,receipt.Steps.Aggregate(default(FoundationWideMoney),
                (sum,s)=>sum+s.PhysicalExact+new FoundationWideMoney(s.TariffHalfMicro)));
            var factor=GlobalArenaMoneyScale.ExactScaledPerUnit/new System.Numerics.BigInteger(2_000_000_000_000UL);
            Assert.Equal(route.Cost.Exact*cargo*factor,exactAudit.PhysicalFreightScaled+exactAudit.ExternalTollsScaled);
            // Alter individual witnesses and totals independently: no
            // mere agreement between forged search fields can authorize cargo.
            var forged=route.Steps.ToArray();
            int changed=Array.FindIndex(forged,s=>s.Interior.Tier>0);
            forged[changed]=forged[changed] with {Interior=forged[changed].Interior+new FoundationWideMoney(1)};
            Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(
                exactOpening,unit,new[]{delivery with {Route=route with {Steps=forged}}}));
            Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(
                exactOpening,unit,new[]{delivery with {Route=route with {Cost=route.Cost+new FoundationWideMoney(1)}}}));
            forged=route.Steps.ToArray();
            forged[0]=forged[0] with {Capability=0UL};
            Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(
                exactOpening,unit,new[]{delivery with {Route=route with {Steps=forged}}}));
            Assert.Throws<ArgumentException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(
                exactOpening,unit,new[]{delivery,delivery}));
            var original= scopes[owners[0]].FreezeExactOpening(land[owners[0]],policy.ReferenceAutonomyHalfEdges,
                policy.AutonomyLaw);
            Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(original,unit,new[]{delivery}));
            Console.WriteLine($"GA_WIDE_ROUTE_AUDIT tile={candidate.Middle.Value} cost={route.Cost.Exact} freight_scaled={exactAudit.PhysicalFreightScaled} cargo={cargo} traversals={receipt.Steps.Count} interior={exactAudit.InteriorTransits.Count} tamper_rejected=true");
            Assert.Throws<InvalidOperationException>(()=>search.FindRoute(candidate.Left,candidate.Right));
            Console.WriteLine($"GA_WIDE_ROUTE tile={candidate.Middle.Value} cost={route.Cost.Exact} tier={route.Cost.Tier} steps={route.Steps.Count} restored=true");

            Console.WriteLine($"GA_WIDE_SHARED_HISTORY tile={candidate.Middle.Value} sellers={owners.Length} wide_rows={history.Quotes.Count(q=>q.RequiresWideRate)} seam_rate={row.ForwardExactRate.Exact} tier={row.ForwardExactRate.Tier} restored=true idle=true");
            return;
        }
        var next=shared.Freeze(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,restored,0U);
        var resultNext=next.Sellers[owners[0]].FindRoute(candidate.Left,candidate.Right)!;
        var ordinaryExactOpening=scopes[owners[0]].FreezeExactOpening(land[owners[0]],policy.ReferenceAutonomyHalfEdges,
            policy.AutonomyLaw,restored.View(owners[0]),0U);
        var exactRoute=ordinaryExactOpening.CreateSearch().FindExactRoutes(candidate.Left,new[]{candidate.Right})[candidate.Right]!;
        Assert.Equal(resultNext.Route.CostHalfMicro,exactRoute.Cost.ToUInt64());
        Assert.Equal(resultNext.Route.Steps.Single().MaritimeLeg!.AquaticWitness.Count,
            exactRoute.Steps.Count(s=>s.Link?.Kind==FoundationMixedFreightLinkKind.Aquatic));

        var evidence=deliveries[owners[0]][0] with {Route=resultNext.Route};
        var audit=FoundationMixedRouteAuditor.AuditSuefCoastalScales(next.Sellers[owners[0]],unit,new[]{evidence});
        Assert.Single(audit.InteriorTransits);
        var exactEvidence=new FoundationExactAutonomyDeliveryEvidence(evidence.DeliveryOrdinal,evidence.Commodity,
            evidence.CargoMicro,evidence.CargoUnitCode,evidence.Origin,evidence.Destination,exactRoute);
        var parity=FoundationMixedRouteAuditor.AuditSuefExact(ordinaryExactOpening,unit,new[]{exactEvidence});
        Assert.Equal(audit.PhysicalFreightScaled,parity.PhysicalFreightScaled);
        Assert.Equal(audit.ExternalTollsScaled,parity.ExternalTollsScaled);
        Assert.Equal(audit.Loads.ToArray(),parity.Loads.ToArray());
        Assert.Equal(audit.Deliveries[0].Steps.ToArray(),parity.Deliveries[0].Steps.ToArray());
        Assert.Equal(audit.OwnerTolls.ToArray(),parity.OwnerTolls.ToArray());
        Assert.Equal(book.Project(audit.InteriorTransits).ToArray(),book.Project(parity.InteriorTransits).ToArray());
        Assert.True(resultNext.Route.CostHalfMicro>deliveries[owners[0]][0].Route.CostHalfMicro);
        var price=next.Sellers[owners[0]].Autonomy.InteriorPrice!(
            FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(candidate.A)),
            FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(candidate.Middle)),
            FoundationMixedLocation.Water(FoundationAquaticLocation.Sea(candidate.B)));
        Assert.True(price>0);
        var idle=shared.Next(next,unit,owners.ToDictionary(o=>o,o=>(IReadOnlyList<FoundationAutonomyDeliveryEvidence>)
            Array.Empty<FoundationAutonomyDeliveryEvidence>()),1U,1U);
        Assert.DoesNotContain(idle.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam&&
            q.ForwardNextSurchargeHalfMicro!=0UL);
        Console.WriteLine($"GA_INTERIOR_CLOSE tile={candidate.Middle.Value} seams={actual.Length} sellers={owners.Length} price={price} restored=true calibrated={calibrated}");
    }


    [Fact]
    public void PhysicalShorelineFractionRepricesAndAuditsDetachedMixedVoyage()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var policy=config.Rules.Cycle;
        var provider=consumers.CreateAquaticAdmission().WaterFreight;
        var splits=provider.ShorelineSplits();
        Assert.NotEmpty(splits);
        IEnumerable<StrategicCellId> Adjacent(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds;
        // Explicit detached scope with only two nonadjacent land
        // terminals and verified physical water joins. Not a fog or
        // operating authorization, not simulated demand.
        var choice=(from row in splits.OrderBy(p=>p.Key.River)
            let river=new StrategicEdgeId(row.Key.River)
            let water=new StrategicCellId(row.Key.Water)
            from bank in consumers.Aquatic.Banks.Where(b=>b.Edge==river)
            from exit in Adjacent(water).Prepend(water)
            where world.SurfaceAt(exit)==FoundationFineSurfaceKind.OpenWater&&
                (exit==water||provider.QuoteWaterLink(FoundationAquaticLocation.Sea(water),FoundationAquaticLocation.Sea(exit)) is not null)
            from shore in Adjacent(exit)
            where world.SurfaceAt(shore)==FoundationFineSurfaceKind.Land&&shore!=bank.Cell&&!Adjacent(bank.Cell).Contains(shore)
            select (River:river,Water:water,Bank:bank,Exit:exit,Shore:shore,Split:row.Value)).First();
        var seller=config.Roster.Civilizations.First();
        var known=SuefRevealedTerritorySnapshot.FromPreparedFault(world,
            new[]{choice.Bank.Cell,choice.Shore,choice.Water,choice.Exit}.Distinct()
                .Select(id=>new PhysicalTacticalTileId(world.Topology.Parameters,id)));
        var local=consumers.CreateGroundCoast().CaptureKnown(known,seller);
        Assert.Empty(local.Land.MixedGroundLinks);
        var riverAt=FoundationAquaticLocation.River(choice.River);
        var waterAt=FoundationAquaticLocation.Sea(choice.Water);
        var exitAt=FoundationAquaticLocation.Sea(choice.Exit);
        var bankPort=new FoundationAquaticPortQuote(new(choice.Bank.Cell,riverAt),choice.Bank.Rate,
            config.Rules.Logistics.Construction.CoastBaseCostMoneyMicro,config.Rules.Logistics.CoastCargo);
        var coastPort=local.Coasts.Single(p=>p.Quote.Access==new FoundationAquaticBankAccess(choice.Shore,exitAt)).Quote;
        var links=new List<SuefAdmittedWaterLink>{new(riverAt,waterAt)};
        if(choice.Exit!=choice.Water)links.Add(new(waterAt,exitAt));
        var scope=new SuefAquaticResourceScope(provider,new[]{bankPort,coastPort},links,policy.Sensitivity,
            policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,seller:seller);
        var opening=scope.FreezeExactOpening(local.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,
            shorelineExperiment:true);
        var ordinary=scope.FreezeExactOpening(local.Land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        Assert.True(opening.UsesFractionalSea);
        const ulong scale=FoundationMaritimeAutonomyPreview.DistanceScale;
        var split=choice.Split;
        ulong expected=checked((ulong)(((UInt128)(ulong)split.OceanDistanceNumerator*scale+
            (ulong)split.OceanDistanceDenominator-1)/(ulong)split.OceanDistanceDenominator));
        Assert.InRange(expected,1UL,scale);
        const string unit="GA_SHORELINE_TEST";const ulong cargo=1_000_000UL;
        foreach(bool down in new[]{true,false})
        {
            var from=down?choice.Bank.Cell:choice.Shore;var to=down?choice.Shore:choice.Bank.Cell;
            var route=opening.CreateSearch().FindExactRoutes(from,new[]{to})[to]!;
            Assert.NotNull(route);
            var mixed=Assert.Single(route.Steps,s=>s.Link is { } l&&
                FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B));
            Assert.Equal(expected,mixed.SeaDistance);
            Assert.Equal(new FoundationWideMoney(down?split.RiverDownHalfMicro:split.RiverUpHalfMicro),mixed.Additive);
            Assert.All(route.Steps,s=>Assert.Equal(scale,s.SeaDistanceScale));
            ulong distance=expected+(choice.Exit==choice.Water?0UL:2UL*scale);
            ulong sea=FoundationMaritimeAutonomyPreview.QuoteFractional(opening.SeaReference,distance,
                policy.ReferenceAutonomyHalfEdges,route.Steps[0].Capability,policy.AutonomyLaw);
            Assert.Equal(route.Steps.Aggregate(new FoundationWideMoney(sea),(sum,s)=>sum+s.Additive+s.Interior),route.Cost);
            var delivery=new FoundationExactAutonomyDeliveryEvidence(1,new CommodityId(1U),cargo,unit,
                FoundationMixedLocation.Ground(from),FoundationMixedLocation.Ground(to),route);
            var audited=FoundationMixedRouteAuditor.AuditSuefExact(opening,unit,new[]{delivery});
            Assert.Equal(cargo,audited.DeliveredCargoMicro);
            Assert.Equal(route.Cost,Assert.Single(audited.Deliveries).Steps.Aggregate(default(FoundationWideMoney),
                (sum,s)=>sum+s.PhysicalExact+new FoundationWideMoney(s.TariffHalfMicro)));
            var forged=route.Steps.ToArray();
            int index=Array.IndexOf(forged,mixed);
            forged[index]=forged[index] with {SeaDistance=mixed.SeaDistance+1};
            Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(opening,unit,
                new[]{delivery with {Route=route with {Steps=forged}}}));
            Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(ordinary,unit,new[]{delivery}));
            Console.WriteLine($"GA_SHORELINE_AUTONOMY river={choice.River.Value} water={choice.Water.Value} downstream={down} distance_q={distance} scale={scale} cost={route.Cost.Exact} cargo={cargo} audit=true");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExclusivePhysicalMouthSharesDirectionalCongestionAndLearningAcrossSellers(bool throughOcean)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var policy=config.Rules.Cycle;
        var provider=consumers.CreateAquaticAdmission().WaterFreight;
        var candidates=provider.ShorelineResources();
        Assert.NotEmpty(candidates);
        IEnumerable<StrategicCellId> Adjacent(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)].AdjacentCellIds;
        var book=provider.Interior!;
        var choice=(from candidate in candidates.OrderBy(p=>p.Key.River)
            let river=new StrategicEdgeId(candidate.Key.River)
            let water=new StrategicCellId(candidate.Key.Water)
            from bank in consumers.Aquatic.Banks.Where(b=>b.Edge==river)
            from exit in (throughOcean?Adjacent(water):new[]{water})
            where world.SurfaceAt(exit)==FoundationFineSurfaceKind.OpenWater&&
                (!throughOcean||book.QuoteShoreline(water,exit,candidate.Value.NaturalContacts,
                    candidate.Value.LimitingWidthPico) is { } passage&&passage.Channels.Any(ch=>ch.Faces.Count>1))
            from shore in Adjacent(exit)
            where world.SurfaceAt(shore)==FoundationFineSurfaceKind.Land&&shore!=bank.Cell&&!Adjacent(bank.Cell).Contains(shore)
            let port=provider.ReadNaturalPortContact(new(shore,FoundationAquaticLocation.Sea(exit)))
            let certificate=throughOcean?book.QuoteShoreline(water,exit,candidate.Value.NaturalContacts,
                candidate.Value.LimitingWidthPico):port is null?null:
                book.QuoteBetweenShorelines(water,candidate.Value.NaturalContacts,candidate.Value.LimitingWidthPico,
                    port.Faces,port.WidthPico)
            where certificate is not null&&certificate.Channels.Any(ch=>ch.Faces.Count>1)
            select (River:river,Water:water,Exit:exit,Bank:bank,Shore:shore,Resource:candidate.Value,
                Port:port,Certificate:certificate)).First();
        var owners=config.Roster.Civilizations.Take(2).ToArray();
        var known=SuefRevealedTerritorySnapshot.FromPreparedFault(world,
            new[]{choice.Bank.Cell,choice.Shore,choice.Water,choice.Exit}.Distinct()
                .Select(id=>new PhysicalTacticalTileId(world.Topology.Parameters,id)));
        var riverAt=FoundationAquaticLocation.River(choice.River);
        var waterAt=FoundationAquaticLocation.Sea(choice.Water);
        var exitAt=FoundationAquaticLocation.Sea(choice.Exit);
        if(throughOcean)
        {
            var riverLocation=FoundationMixedLocation.Water(riverAt);
            var waterLocation=FoundationMixedLocation.Water(waterAt);
            var exitLocation=FoundationMixedLocation.Water(exitAt);
            var witness=new SuefShorelineTransit(book,
                new Dictionary<(ulong,ulong),SuefPreparedAquaticFreight.ShorelineResource>
                    {{(choice.River.Value,choice.Water.Value),choice.Resource}},
                Array.Empty<FoundationLogisticsResourceQuote>());
            Assert.True(witness.Allows(riverLocation,waterLocation,exitLocation));
            Assert.True(witness.Allows(exitLocation,waterLocation,riverLocation));
            Assert.False(witness.Allows(riverLocation,waterLocation,riverLocation));
            Assert.Equal(default(FoundationWideMoney),witness.Price(riverLocation,waterLocation,exitLocation));
            var absent=new SuefShorelineTransit(book,
                new Dictionary<(ulong,ulong),SuefPreparedAquaticFreight.ShorelineResource>(),
                Array.Empty<FoundationLogisticsResourceQuote>());
            Assert.False(absent.Allows(riverLocation,waterLocation,exitLocation));
            Assert.False(absent.Allows(exitLocation,waterLocation,riverLocation));
            var dry=new SuefShorelineTransit(book,
                new Dictionary<(ulong,ulong),SuefPreparedAquaticFreight.ShorelineResource>
                    {{(choice.River.Value,choice.Water.Value),choice.Resource with
                        {NaturalContacts=choice.Resource.NaturalContacts.ToDictionary(p=>p.Key,p=>0L)}}},
                Array.Empty<FoundationLogisticsResourceQuote>());
            Assert.False(dry.Allows(riverLocation,waterLocation,exitLocation));
            Assert.False(dry.Allows(exitLocation,waterLocation,riverLocation));
        }
        if(!throughOcean)
        {
            var riverLocation=FoundationMixedLocation.Water(riverAt);
            var waterLocation=FoundationMixedLocation.Water(waterAt);
            var landLocation=FoundationMixedLocation.Ground(choice.Shore);
            var access=new FoundationAquaticBankAccess(choice.Shore,waterAt);
            var mouths=new Dictionary<(ulong,ulong),SuefPreparedAquaticFreight.ShorelineResource>
                {{(choice.River.Value,choice.Water.Value),choice.Resource}};
            var naturalPorts=new Dictionary<FoundationAquaticBankAccess,SuefPreparedAquaticFreight.NaturalPortContact>
                {{access,choice.Port!}};
            var witness=new SuefShorelineTransit(book,mouths,Array.Empty<FoundationLogisticsResourceQuote>(),naturalPorts);
            Assert.True(witness.Allows(riverLocation,waterLocation,landLocation));
            Assert.True(witness.Allows(landLocation,waterLocation,riverLocation));
            var absent=new SuefShorelineTransit(book,mouths,Array.Empty<FoundationLogisticsResourceQuote>());
            Assert.False(absent.Allows(riverLocation,waterLocation,landLocation));
            Assert.False(absent.Allows(landLocation,waterLocation,riverLocation));
        }
        var bankPort=new FoundationAquaticPortQuote(new(choice.Bank.Cell,riverAt),choice.Bank.Rate,
            config.Rules.Logistics.Construction.CoastBaseCostMoneyMicro,config.Rules.Logistics.CoastCargo);
        var land=new Dictionary<CivilizationId,SuefFrozenLandFreight>();
        var scopes=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        var legacy=new Dictionary<CivilizationId,SuefAquaticResourceScope>();
        foreach(var owner in owners)
        {
            var local=consumers.CreateGroundCoast().CaptureKnown(known,owner);
            Assert.Empty(local.Land.MixedGroundLinks);
            var coast=local.Coasts.Single(p=>p.Quote.Access==new FoundationAquaticBankAccess(choice.Shore,exitAt)).Quote;
            var links=new List<SuefAdmittedWaterLink>{new(riverAt,waterAt)};
            if(throughOcean)links.Add(new(waterAt,exitAt));
            land.Add(owner,local.Land);
            scopes.Add(owner,new(provider,new[]{bankPort,coast},links,policy.Sensitivity,
                policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,
                seller:owner,shorelineResources:true));
            legacy.Add(owner,new(provider,new[]{bankPort,coast},links,policy.Sensitivity,
                policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,seller:owner));
        }
        var shared=new SuefAquaticResourceScope.Shared(scopes,land,policy.Sensitivity.GroundMicro);
        var ordinary=new SuefAquaticResourceScope.Shared(legacy,land,policy.Sensitivity.GroundMicro);
        Assert.Throws<InvalidOperationException>(()=>shared.Freeze(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw));
        Assert.Throws<ArgumentException>(()=>shared.RequireCyclePolicy(policy));
        var half=choice.Resource.Half;
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,half.Edge.Value,half.Endpoint.Value);
        var profile=Assert.Single(shared.ReadProfiles(),p=>p.Resource==resource);
        var split=choice.Resource.Split;
        Assert.Equal(split.RiverDownHalfMicro,profile.ForwardFreeHalfMicro);
        Assert.Equal(split.RiverUpHalfMicro,profile.ReverseFreeHalfMicro);
        var inherited=provider.QuoteCommercialReach(choice.River,policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro)!
            .Profile(half,policy.Sensitivity.RiverMicro);
        Assert.Equal(inherited.NaturalReferenceCargoMicro,profile.NaturalReferenceCargoMicro);
        Assert.Equal(inherited.FractionalReference,profile.FractionalReference);
        var capacity=profile.FractionalReference
            ??throw new InvalidOperationException("Calibrated river profile must retain its fractional capacity.");
        var opening=shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw);
        const string unit="GA_SHORELINE_RESOURCE_TEST";
        ulong cargo=profile.NaturalReferenceCargoMicro;
        var traffic=new Dictionary<CivilizationId,IReadOnlyList<FoundationExactAutonomyDeliveryEvidence>>();
        for(int i=0;i<owners.Length;i++)
        {
            var from=i==0?choice.Bank.Cell:choice.Shore;var to=i==0?choice.Shore:choice.Bank.Cell;
            var service=opening.Sellers[owners[i]];
            var route=service.CreateSearch().FindExactRoutes(from,new[]{to})[to]!;
            Assert.NotNull(route);
            Assert.Equal(throughOcean?4:3,route.Steps.Count);
            var mixed=Assert.Single(route.Steps,s=>s.Link is { } l&&FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B));
            Assert.InRange(mixed.SeaDistance,1UL,FoundationMaritimeAutonomyPreview.DistanceScale-1);
            Assert.Equal(new FoundationWideMoney(i==0?split.RiverDownHalfMicro:split.RiverUpHalfMicro),mixed.Additive);
            traffic.Add(owners[i],new[]{new FoundationExactAutonomyDeliveryEvidence((ulong)i+1,
                new CommodityId(1U),cargo,unit,FoundationMixedLocation.Ground(from),FoundationMixedLocation.Ground(to),route)});
        }
        var history=shared.NextExact(opening,unit,traffic,1U,1U);
        var expectedOcean=book.AllocateShoreline(choice.Water,choice.Certificate!,cargo,true);
        var seaRows=history.Quotes.Where(q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.InteriorWaterSeam).ToArray();
        Assert.NotEmpty(expectedOcean.OceanLoads);
        Assert.Equal(expectedOcean.OceanLoads.Count,seaRows.Length);
        foreach(var load in expectedOcean.OceanLoads)
        {
            var seam=Assert.Single(seaRows,q=>q.Profile.Resource==SuefInteriorWaterTransit.Resource(load.Resource));
            Assert.Equal(checked(2UL*load.CargoMicro),seam.ObservedCargoMicro);
            Assert.Equal(book.Profile(load,policy.RiverReferenceCargoMicro,policy.Sensitivity.RiverMicro,provider.SeaReference),seam.Profile);
            Assert.Equal(seam.ForwardExact,seam.ReverseExact);
        }
        if(throughOcean)
        {
            var border=Assert.Single(history.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.OpenWaterBorder);
            Assert.Equal(checked(cargo*2),border.ObservedCargoMicro);
        }
        else
        {
            Assert.DoesNotContain(history.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.OpenWaterBorder);
            var portLoad=Assert.Single(history.Quotes,q=>q.Profile.Resource.Kind==FoundationLogisticsResourceKind.MaritimeAccess);
            Assert.Equal(checked(cargo*2),portLoad.ObservedCargoMicro);
        }
        var row=Assert.Single(history.Quotes,q=>q.Profile.Resource==resource);
        Assert.Equal(checked(cargo*2),row.ObservedCargoMicro);
        Assert.True(row.ForwardExact.CompareTo(default)>0);
        Assert.True(row.ReverseExact.CompareTo(default)>0);
        var riverKey=FoundationUniversalUseConsolidationPreview.Finite(resource);
        var seaKey=FoundationUniversalUseConsolidationPreview.MouthSea(FoundationMixedLocation.Water(riverAt),
            FoundationMixedLocation.Water(waterAt));
        Assert.True(history.Memory[riverKey]<FoundationGroundUseConsolidationPreview.ShareScale);
        Assert.True(history.Memory[seaKey]<FoundationGroundUseConsolidationPreview.ShareScale);
        Assert.Throws<ArgumentException>(()=>ordinary.Restore(history.CaptureCheckpoint()));
        Assert.Throws<ArgumentException>(()=>ordinary.Rebase(history));
        var restored=shared.Restore(history.CaptureCheckpoint());
        var next=shared.FreezeExact(land,policy.ReferenceAutonomyHalfEdges,policy.AutonomyLaw,restored,policy.PenaltyMicro);
        for(int i=0;i<owners.Length;i++)
        {
            var evidence=traffic[owners[i]][0];
            var service=next.Sellers[owners[i]];
            var from=new StrategicCellId(evidence.Origin.Ordinal);var to=new StrategicCellId(evidence.Destination.Ordinal);
            var route=service.CreateSearch().FindExactRoutes(from,new[]{to})[to]!;
            var audit=FoundationMixedRouteAuditor.AuditSuefExact(service,unit,new[]{evidence with {Route=route}});
            Assert.Equal(cargo,audit.DeliveredCargoMicro);
            {
                var transit=Assert.Single(audit.ShorelineTransits);
                Assert.Equal(i==0,transit.TowardOcean);
                Assert.Equal(choice.Water,transit.Through);
                if(throughOcean)Assert.Equal(choice.Exit,transit.Other);
                else Assert.Equal(choice.Shore,transit.OtherLand!.Value);
                Assert.Equal(expectedOcean!.OceanLoads.ToArray(),transit.Allocation.OceanLoads.ToArray());
                Assert.Empty(audit.InteriorTransits);
                var priced=Assert.Single(route.Steps,s=>s.From==FoundationMixedLocation.Water(waterAt));
                var geometry=choice.Certificate!;
                System.Numerics.BigInteger weighted=0;
                foreach(var channel in geometry.Channels)
                {
                    System.Numerics.BigInteger sum=0;
                    for(int j=1;j<channel.Faces.Count;j++)
                    {
                        var key=SuefInteriorWaterTransit.Resource(SuefInteriorWaterTransit.SeamKey.Of(choice.Water,
                            channel.Faces[j-1],channel.Faces[j]));
                        sum+=seaRows.SingleOrDefault(q=>q.Profile.Resource==key)?.ForwardExact.Exact??0;
                    }
                    weighted+=sum*channel.WidthQuanta;
                }
                Assert.Equal(FoundationWideMoney.From((weighted+geometry.WidthPico/2)/geometry.WidthPico),priced.Interior);
                var forged=route.Steps.ToArray();
                int forgedStepIndex=Array.IndexOf(forged,priced);
                forged[forgedStepIndex]=forged[forgedStepIndex] with {Interior=priced.Interior+new FoundationWideMoney(1)};
                Assert.Throws<InvalidOperationException>(()=>FoundationMixedRouteAuditor.AuditSuefExact(service,unit,
                    new[]{evidence with {Route=route with {Steps=forged}}}));
                Console.WriteLine($"GA_SHORELINE_TRANSIT river={choice.River.Value} water={choice.Water.Value} exit={choice.Exit.Value} downstream={i==0} width={geometry.WidthPico} seams={seaRows.Length} ocean_surcharge={priced.Interior.Exact}");
            }
            var mixed=Assert.Single(route.Steps,s=>s.Link is { } l&&FoundationUniversalUseConsolidationPreview.Mouth(l.A,l.B));
            ulong fluvial=i==0?split.RiverDownHalfMicro:split.RiverUpHalfMicro;
            ulong learnedRiver=FoundationUniversalUseConsolidationPreview.Quote(riverKey.Kind,fluvial,policy.PenaltyMicro,
                restored.Memory[riverKey]);
            ulong learnedSea=FoundationUniversalUseConsolidationPreview.Quote(seaKey.Kind,split.OceanHalfMicro,
                policy.PenaltyMicro,restored.Memory[seaKey]);
            Assert.Equal(new FoundationWideMoney(checked(learnedRiver+learnedSea-split.OceanHalfMicro))+
                (i==0?row.ForwardExact:row.ReverseExact),mixed.Additive);
            Console.WriteLine($"GA_SHORELINE_SHARED river={choice.River.Value} water={choice.Water.Value} sellers={owners.Length} downstream={i==0} cargo={cargo} shared_load={row.ObservedCargoMicro} capacity={capacity.Numerator}/{capacity.Denominator} river_memory={restored.Memory[riverKey]} sea_memory={restored.Memory[seaKey]} surcharge={(i==0?row.ForwardExact:row.ReverseExact).Exact} restored_cost={route.Cost.Exact}");
        }
    }

    [Fact]
    public void CorrectedTerminalEdgeUpstreamHalfIsSharedEvenWithoutAdmittedMouth()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(20261223UL,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=40},
            SuefPlanetMorphologyLab.Model.EllipticalMultiscale);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var provider=consumers.CreateAquaticAdmission().WaterFreight;
        var policy=config.Rules.Cycle;
        var owners=config.Roster.Civilizations.Take(2).ToArray();
        var resources=provider.ShorelineResources();
        // A physically existing upstream join; the first seller never
        // receives an artificial route to the ocean.
        var candidates=(from pair in resources.OrderBy(p=>p.Key.River)
            where pair.Value.UpstreamCorrection.HasValue
            let correction=pair.Value.UpstreamCorrection!.Value
            let river=FoundationAquaticLocation.River(correction.Half.Edge)
            from id in world.Topology.Vertices[checked((int)correction.Half.Endpoint.Value-1)].IncidentEdgeIds
            where id!=correction.Half.Edge
            let other=FoundationAquaticLocation.River(id)
            let observedJoin=provider.ObserveJoin(river,other)
            where observedJoin is not null&&observedJoin.RiverHalves.Contains(correction.Half)
            select (River:river,Other:other,Water:FoundationAquaticLocation.Sea(new StrategicCellId(pair.Key.Water)),
                Resource:pair.Value,Correction:correction)).ToArray();
        Assert.NotEmpty(candidates);
        var choice=candidates[0];
        var half=choice.Correction.Half;
        var key=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,
            half.Edge.Value,half.Endpoint.Value);
        var terminalKey=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,
            choice.Resource.Half.Edge.Value,choice.Resource.Half.Endpoint.Value);
        SuefAquaticResourceScope Make(CivilizationId owner,bool experimental,bool admitMouth)
        {
            var links=new List<SuefAdmittedWaterLink>{new(choice.River,choice.Other)};
            if(admitMouth)links.Add(new(choice.River,choice.Water));
            return new(provider,Array.Empty<FoundationAquaticPortQuote>(),links,policy.Sensitivity,
                policy.RiverReferenceFlowRaw,policy.RiverReferenceCargoMicro,policy.SeaLearningCargoMicro,
                seller:owner,shorelineResources:experimental);
        }
        var old=new SuefAquaticResourceScope.Shared(new Dictionary<CivilizationId,SuefAquaticResourceScope>
            {{owners[0],Make(owners[0],false,false)}});
        var local=Make(owners[0],true,false);
        var localShared=new SuefAquaticResourceScope.Shared(new Dictionary<CivilizationId,SuefAquaticResourceScope>{{owners[0],local}});
        Assert.DoesNotContain(localShared.ReadProfiles(),p=>p.Resource==terminalKey);
        var shared=new SuefAquaticResourceScope.Shared(new Dictionary<CivilizationId,SuefAquaticResourceScope>
            {{owners[0],local},{owners[1],Make(owners[1],true,true)}});
        var previous=Assert.Single(old.ReadProfiles(),p=>p.Resource==key);
        var updated=Assert.Single(shared.ReadProfiles(),p=>p.Resource==key);
        Assert.Equal(previous with {ForwardFreeHalfMicro=choice.Correction.Rate.DownstreamUnitCostMicro,
            ReverseFreeHalfMicro=choice.Correction.Rate.UpstreamUnitCostMicro},updated);
        Assert.Equal(updated,Assert.Single(localShared.ReadProfiles(),p=>p.Resource==key));
        var terminal=Assert.Single(shared.ReadProfiles(),p=>p.Resource==terminalKey);
        Assert.Equal(choice.Resource.Split.RiverDownHalfMicro,terminal.ForwardFreeHalfMicro);
        Assert.Equal(choice.Resource.Split.RiverUpHalfMicro,terminal.ReverseFreeHalfMicro);
        Assert.Equal(old.ReadProfiles().Select(p=>p.Resource).ToArray(),localShared.ReadProfiles().Select(p=>p.Resource).ToArray());
        Console.WriteLine($"GA_TERMINAL_EDGE_CONSISTENCY river={half.Edge.Value} upstream={half.Endpoint.Value} old_down={previous.ForwardFreeHalfMicro} old_up={previous.ReverseFreeHalfMicro} corrected_down={updated.ForwardFreeHalfMicro} corrected_up={updated.ReverseFreeHalfMicro} terminal_down={terminal.ForwardFreeHalfMicro} terminal_up={terminal.ReverseFreeHalfMicro} unchanged_capacity={updated.NaturalReferenceCargoMicro}");
    }

    [Theory]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.RiftedMultiscale)]
    public void ShorelineContactCoverageAcrossRemainingMorphologyCatalog(
        ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        // One distinct additional world for each previously untested
        // morphology, with its own procedural land target. Measure
        // uncovered contacts rather than invent geometry to close gaps.
        int landTarget=SuefPlanetMorphologyLab.VariedLandPercent(seed);
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=landTarget},model);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var consumers=new SuefPreparedFaultConsumers(world,config.Rules,100_000);
        var provider=consumers.CreateAquaticAdmission().WaterFreight;
        var registered=provider.ShorelineResources();
        Assert.Same(registered,provider.ShorelineResources());
        var independent=consumers.CreateAquaticAdmission().WaterFreight.ShorelineResources();
        Assert.Equal(registered.Keys.OrderBy(k=>k.River).ThenBy(k=>k.Water).ToArray(),
            independent.Keys.OrderBy(k=>k.River).ThenBy(k=>k.Water).ToArray());
        foreach(var pair in registered)
        {
            var other=independent[pair.Key];
            Assert.Equal(pair.Value.Split,other.Split);
            Assert.Equal(pair.Value.Half,other.Half);
            Assert.Equal(pair.Value.LimitingWidthPico,other.LimitingWidthPico);
            Assert.Equal(pair.Value.UpstreamCorrection,other.UpstreamCorrection);
            Assert.Equal(pair.Value.NaturalContacts.OrderBy(p=>p.Key).ToArray(),
                other.NaturalContacts.OrderBy(p=>p.Key).ToArray());
        }
        var seen=new HashSet<(ulong River,ulong Water)>();
        int direct=0,exposed=0,uncovered=0,datum=0,positiveOutlet=0;
        foreach(var reach in consumers.Aquatic.Reaches.Values.OrderBy(r=>r.Edge.Value))
        foreach(var vertex in new[]{reach.FromVertex,reach.ToVertex})
        foreach(var water in world.Topology.Vertices[checked((int)vertex.Value-1)].IncidentCellIds)
        {
            if(!world.WaterGeometry.Tiles.TryGetValue(water,out var tile)||!tile.Open)continue;
            if(provider.ObserveJoin(FoundationAquaticLocation.River(reach.Edge),FoundationAquaticLocation.Sea(water))
                is not { } admitted||admitted.Junction!=vertex)continue;
            var key=(reach.Edge.Value,water.Value);
            Assert.True(seen.Add(key));
            var approach=SuefRiverMouthApproach.Read(world,water,vertex);
            SuefPreparedAquaticFreight.NaturalRiverContact? contact=null;
            if(registered.TryGetValue(key,out var resource))
            {
                Assert.True(approach.RequiresContinuation);
                exposed++;
                contact=new(resource.LimitingWidthPico,resource.NaturalContacts);
            }
            else if(provider.ReadDirectWetRiverContact(reach.Edge,water) is { } wet)
            {
                Assert.True(approach.CornerDepthSumRaw>0);
                direct++;contact=wet;
            }
            else
            {
                uncovered++;
                if(approach.CornerDepthSumRaw==0)datum++;
                var terminals=SuefRiverMouthApproach.ReadTerminals(world);
                var terminal=terminals.Contacts.SingleOrDefault(t=>t.Edge==reach.Edge&&t.Water==water);
                var partition=terminal is null?"NoStrictTerminal":SuefRiverMouthHydraulicPartition.Read(world,terminal).Kind.ToString();
                bool split=provider.ShorelineSplits().ContainsKey(key);
                int otherJoins=world.Topology.Vertices[checked((int)vertex.Value-1)].IncidentEdgeIds
                    .Select(FoundationAquaticLocation.River)
                    .Concat(world.Topology.Vertices[checked((int)vertex.Value-1)].IncidentCellIds.Select(FoundationAquaticLocation.Sea))
                    .Count(at=>at!=FoundationAquaticLocation.River(reach.Edge)&&at!=FoundationAquaticLocation.Sea(water)&&
                        provider.ObserveJoin(FoundationAquaticLocation.River(reach.Edge),at) is { } j&&
                        j.RiverHalves.Contains(new FoundationRiverHalfReachKey(reach.Edge,vertex)));
                Console.WriteLine($"GA_SHORELINE_CATALOG_GAP seed={seed} model={model} river={reach.Edge.Value} water={water.Value} corner={approach.CornerDepthSumRaw} ocean={world.Geography.Ocean.Contains(water)} partition={partition} split={split} other_joins={otherJoins} missing_receiver={terminals.MissingReceiver} ambiguous_receiver={terminals.AmbiguousReceiver}");
            }
            if(contact is null)continue;
            Assert.True(contact.LimitingWidthPico>0);
            Assert.All(contact.NaturalContacts.Values,width=>Assert.True(width>=0));
            bool any=false;
            foreach(var exit in world.Topology.Cells[checked((int)water.Value-1)].AdjacentCellIds)
            {
                var certificate=provider.Interior!.QuoteShoreline(water,exit,contact.NaturalContacts,contact.LimitingWidthPico);
                if(certificate is null)continue;
                any=true;
                Assert.InRange(certificate.WidthPico,1L,contact.LimitingWidthPico);
                Assert.Equal(certificate.WidthPico,certificate.Channels.Sum(ch=>ch.WidthQuanta));
                Assert.Equal(certificate.WidthPico,certificate.Cut.Sum(part=>part.WidthPico));
            }
            if(any)positiveOutlet++;
        }
        Assert.Equal(seen.Count,direct+exposed+uncovered);
        Assert.Equal(registered.Count,exposed);
        AuditInheritedMouth(world,consumers,seed,37102UL);
        Console.WriteLine($"GA_SHORELINE_CATALOG seed={seed} model={model} land={landTarget} rivers={consumers.Aquatic.Reaches.Count} admitted={seen.Count} direct={direct} exposed={exposed} uncovered={uncovered} datum={datum} positive_outlet={positiveOutlet}");
    }

    // Preserve the strict rejection, then exercise the explicit tier
    // pilot on both original worlds. No substituted seed or tier alias.
    [Theory]
    [InlineData(314159UL,SuefPlanetMorphologyLab.Model.BalancedMultiscale)]
    [InlineData(161803UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    public void CatalogIdentityGapsPreventConsumerPublication(
        ulong seed,SuefPlanetMorphologyLab.Model model)
    {
        int landTarget=SuefPlanetMorphologyLab.VariedLandPercent(seed);
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=landTarget},model);
        var world=SuefPreparedFaultWorld.Prepare(donor,true,
            new SuefPreparedFaultWorld.AquaticCalibration(new(10_000,1_000,10_000),100_000_000UL));
        var rejection=Assert.Throws<InvalidOperationException>(()=>new SuefPreparedFaultConsumers(world,config.Rules,100_000));
        Assert.StartsWith("Experimental consumer composition has unresolved physical identities.",rejection.Message);
        Console.WriteLine($"GA_SHORELINE_CATALOG_BLOCKED seed={seed} model={model} land={landTarget} {rejection.Message}");
        var accepted=new SuefPreparedFaultConsumers(world,config.Rules,100_000,allowVerifiedTierHydrology:true);
        Assert.Empty(accepted.Aquatic.Unsupported);
        Assert.Empty(accepted.Logistics.ParallelRivers);
        Assert.Empty(accepted.Logistics.UnresolvedCoasts);
        Assert.Same(world,accepted.World);
        if(model==SuefPlanetMorphologyLab.Model.BalancedMultiscale)
        {
            var split=world.Rivers.Rivers.Where(r=>world.Relief.IsSplit(r.Edge!.Value)&&
                world.Topology.Edges[checked((int)r.Edge.Value.Value-1)].IncidentCellIds.All(
                    cell=>world.SurfaceAt(cell)==FoundationFineSurfaceKind.Land)).ToArray();
            Assert.Equal(18,split.Length);
            var admission=accepted.CreateAquaticAdmission();
            int active=0;
            foreach(var selected in split)
            {
                var edge=world.Topology.Edges[checked((int)selected.Edge!.Value.Value-1)];
                var own=SuefTierRiverMaterializationLab.VerifiedOwnBank(edge,selected,world.Geography.Graph)
                    ??throw new InvalidOperationException("Missing verified own bank.");
                var far=edge.IncidentCellIds.Single(cell=>cell!=own);
                var section=world.RiverSections!.Reaches[selected.Flow.Link];
                Assert.Equal(selected.Flow.Raw,section.FlowRaw);
                Assert.True(section.WithinApproachSpan);
                Assert.All(section.Samples,sample=>{
                    Assert.Equal(sample.First,sample.Second);
                    Assert.Equal(sample.FirstWidthMicro,sample.SecondWidthMicro);
                    Assert.True(sample.Section.EffectiveWidthPico>0);
                });
                if(!accepted.Aquatic.Reaches.TryGetValue(edge.Id,out var reach))continue;
                active++;
                Assert.Equal(own,reach.OwnBank);
                Assert.Equal(selected.Flow.From,reach.From);
                Assert.Equal(selected.Flow.To,reach.To);
                var water=FoundationAquaticLocation.River(edge.Id);
                Assert.True(accepted.Aquatic.IsPotentialAccess(new(own,water)));
                Assert.False(accepted.Aquatic.IsPotentialAccess(new(far,water)));
                Assert.NotNull(admission.RiverBankResource(new(own,water)));
                Assert.Null(admission.RiverBankResource(new(far,water)));
                var quote=admission.WaterFreight.QuoteCommercialReach(edge.Id,
                    config.Rules.Cycle.RiverReferenceFlowRaw,config.Rules.Cycle.RiverReferenceCargoMicro);
                Assert.NotNull(quote);
                Assert.Equal(SuefAquaticWidthCapacity.ExactForSection(section.Limiting.Section,
                    world.CalibratedAquatic!.CargoPerGaWidth),quote!.FractionalReference);
                foreach(var vertex in edge.IncidentVertexIds)
                foreach(var other in world.Topology.Vertices[checked((int)vertex.Value-1)].IncidentEdgeIds)
                {
                    if(other==edge.Id||!accepted.Aquatic.Reaches.TryGetValue(other,out var neighbor))continue;
                    bool sharesTier=reach.From==neighbor.From||reach.From==neighbor.To||
                        reach.To==neighbor.From||reach.To==neighbor.To;
                    Assert.Equal(sharesTier,accepted.Aquatic.ObserveJoin(water,FoundationAquaticLocation.River(other)) is not null);
                }
                Console.WriteLine($"GA_UNIQUE_FAULT_BANK seed={seed} edge={edge.Id.Value} own={own.Value} far={far.Value} flow={selected.Flow.Raw} effective={section.Limiting.Section.EffectiveWidthPico}");
            }
            Assert.True(active>0);
            Assert.Equal(2,world.Rivers.VerticalWitnesses.Count);
            Assert.Equal(world.Retention.Balance.InputRaw,checked(world.Retention.Balance.CoastalRaw+world.Retention.Balance.LossRaw));
            Console.WriteLine($"GA_UNIQUE_FAULT_BANK_TOTAL seed={seed} selected={split.Length} active={active} reaches={accepted.Aquatic.Reaches.Count} vertical={world.Rivers.VerticalWitnesses.Count}");
            _=new SuefAquaticApproachAudit(accepted,seed,model);
            return;
        }
        var transfer=Assert.Single(world.Rivers.VerticalWitnesses);
        var flow=transfer.Flow;
        var graph=world.Geography.Graph;
        var from=graph.Nodes[flow.From];var to=graph.Nodes[flow.To];
        Assert.True(graph.Links[flow.Link].Vertical);
        Assert.Equal(from.Vertex,to.Vertex);
        Assert.NotEqual(from.FloorSumRaw,to.FloorSumRaw);
        Assert.Contains(flow,world.Retention.Balance.Flows);
        Assert.Equal(world.Retention.Balance.InputRaw,checked(world.Retention.Balance.CoastalRaw+world.Retention.Balance.LossRaw));
        // No fictitious river edge, section, direct join or port across
        // the vertical transfer. All actual other joins stay available.
        Assert.DoesNotContain(world.RiverGeometry.Keys,key=>key==flow.Link);
        Assert.DoesNotContain(world.RiverSections!.Reaches.Keys,key=>key==flow.Link);
        var left=accepted.Aquatic.Reaches.Values.Where(r=>r.From==flow.From||r.To==flow.From).ToArray();
        var right=accepted.Aquatic.Reaches.Values.Where(r=>r.From==flow.To||r.To==flow.To).ToArray();
        int disjointPairs=0;
        foreach(var l in left)
        foreach(var r in right)
        {
            if(l.From==r.From||l.From==r.To||l.To==r.From||l.To==r.To)continue;
            Assert.Null(accepted.Aquatic.ObserveJoin(FoundationAquaticLocation.River(l.Edge),FoundationAquaticLocation.River(r.Edge)));
            disjointPairs++;
        }
        var natural=accepted.CreateAquaticAdmission().WaterFreight;
        Console.WriteLine($"GA_VERTICAL_HYDROLOGY_PILOT seed={seed} link={flow.Link} vertex={from.Vertex.Value} flow={flow.Raw} floor_from={from.FloorSumRaw} floor_to={to.FloorSumRaw} stage_from={world.Geography.Drainage.EscapeLevels[flow.From]} stage_to={world.Geography.Drainage.EscapeLevels[flow.To]} free_drop={world.Retention.Balance.FreeDrops.Any(d=>d.Link==flow.Link)} disjoint_pairs={disjointPairs} navigable_reaches={accepted.Aquatic.Reaches.Count} resolved_mouths={natural.ShorelineResources().Count}");
        // Actually prepare the remaining supported geography and run
        // the same contact audit; no world replacement or fabricated join.
        _=new SuefAquaticApproachAudit(accepted,seed,model);
        AuditInheritedMouth(world,accepted,seed,32856UL);
        AuditInheritedMouth(world,accepted,seed,5111UL);
    }

    private static void AuditInheritedMouth(SuefPreparedFaultWorld world,SuefPreparedFaultConsumers consumers,ulong seed,ulong river)
    {
        var terminal=Assert.Single(SuefRiverMouthApproach.ReadTerminals(world).Contacts,t=>t.Edge.Value==river);
        var partition=SuefRiverMouthHydraulicPartition.Read(world,terminal).Geometry!.Value;
        var provider=consumers.CreateAquaticAdmission().WaterFreight;
        var resource=provider.ShorelineResources()[(river,terminal.Water.Value)];
        var reach=consumers.Aquatic.Reaches[terminal.Edge];
        var seaRate=consumers.Aquatic.SeaRate;
        var rate=FoundationRiverDirectionalFreightPreview.Quote(seaRate,partition.TotalUnitHeadSumRaw);
        ulong extra=FoundationRiverDirectionalFreightPreview.ProceduralExcess(reach.Flow,
            partition.TotalUnitHeadSumRaw,reach.ThermalAvailabilityMicro,seaRate);
        var expected=new FoundationRiverDirectionalRate(checked(rate.DownstreamUnitCostMicro+extra),
            checked(rate.UpstreamUnitCostMicro+extra));
        Assert.Equal(expected,resource.UpstreamCorrection!.Value.Rate);
        Assert.Equal(SuefMouthDirectionalWork.SplitAtShoreline(terminal.Approach,expected,seaRate),resource.Split);
        long inherited=world.RiverSections!.Reaches[terminal.Link].Limiting.Section.EffectiveWidthPico!.Value;
        Assert.InRange(resource.LimitingWidthPico,1L,inherited);
        Assert.Equal(2,resource.NaturalContacts.Count);
        Assert.All(resource.NaturalContacts.Values,w=>Assert.Equal(resource.LimitingWidthPico,w));
        // Real geometry only: positive natural connectivity is a
        // separate question from the existence of the fluvial profile.
        var passages=world.Topology.Cells[checked((int)terminal.Water.Value-1)].AdjacentCellIds
            .Select(exit=>provider.Interior!.QuoteShoreline(terminal.Water,exit,resource.NaturalContacts,resource.LimitingWidthPico))
            .Where(c=>c is not null).ToArray();
        foreach(var passage in passages)
        {
            Assert.InRange(passage!.WidthPico,1L,resource.LimitingWidthPico);
            Assert.Equal(passage.WidthPico,passage.Cut.Sum(c=>c.WidthPico));
        }
        Console.WriteLine($"GA_MOUTH_INHERITED_REGRESSION seed={seed} river={river} head={partition.TotalHeadSumRaw} run={partition.TotalRunMicro} gradient={partition.TotalUnitHeadSumRaw} river_width={inherited} gate_width={resource.LimitingWidthPico} positive_outlets={passages.Length}");
    }
}
