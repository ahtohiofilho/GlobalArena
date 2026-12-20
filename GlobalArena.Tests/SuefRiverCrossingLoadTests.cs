using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRiverCrossingLoadTests
{
    [Fact]
    public void PayloadUsesExistingQuarticLawWithoutAnIndividualLimit()
    {
        const ulong reference=1_000_000UL,channel=800_000UL,natural=1_800_000UL,construction=100UL;
        const uint sensitivity=50_000U;
        ulong Effort(ulong load,ulong capital=0UL)=>SuefRiverCrossingLoad.Effort(natural,channel,load,reference,sensitivity,capital,construction);
        Assert.Equal(1_840_000UL,Effort(reference));
        Assert.Equal(2_440_000UL,Effort(2*reference));
        Assert.Equal(12_040_000UL,Effort(4*reference));
        ulong capacity=FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(reference,500UL,construction);
        Assert.Equal(natural-channel+FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(channel,4*reference,capacity,sensitivity,500UL,construction),Effort(4*reference,500UL));
        Assert.True(Effort(4*reference,500UL)<Effort(4*reference));
        Assert.True(Effort(4*reference,500UL)<Effort(4*reference,250UL));
        Assert.Equal(natural,SuefRiverCrossingLoad.Effort(natural,0UL,4*reference,reference,sensitivity,0UL,construction));
        Assert.True(Effort(8*reference)>Effort(4*reference));
    }

    [Fact]
    public void SharedLaggedPressureAndIndividualRiverFloorAreNotAdded()
    {
        const ulong natural=1_800_000UL,channel=800_000UL,individual=2_440_000UL,free=100UL;
        Assert.Equal(individual,SuefRiverCrossingLoad.WithHistory(natural,channel,individual,0UL,free));
        Assert.Equal(individual,SuefRiverCrossingLoad.WithHistory(natural,channel,individual,50UL,free));
        Assert.Equal(3_400_000UL,SuefRiverCrossingLoad.WithHistory(natural,channel,individual,200UL,free));
        Assert.Equal(5_400_000UL,SuefRiverCrossingLoad.WithHistory(natural,0UL,natural,200UL,free));
    }

    [Theory]
    [InlineData(100U)]
    [InlineData(8U)]
    public void NativeHeavyAndLightUnitsCanCrossWithoutInfrastructureAndCapitalReducesDuration(uint speed)
    {
        var template=SuefExperimentalStartup.MilitaryCandidate(123456789UL,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,2);
        config=config with {Rules=config.Rules with {
            Logistics=template.Rules.Logistics,
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founders=game.Session.Current.Workers.Workers.OrderBy(w=>w.Owner.Value).ToArray();
        var founder=founders[0];var other=founders[1];
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(topology.Parameters,id);
        CommodityId? Crop(StrategicCellId id)=>Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i))
            .Where(c=>primary.Quote(Tile(id),PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput>2_000_000UL)
            .Select(c=>(CommodityId?)c).FirstOrDefault();
        var witness=(from river in surface.GameplayRivers
            orderby river.Residual.FlowRaw,river.Residual.Edge.Value
            let edge=topology.Edges[checked((int)river.Residual.Edge.Value-1)]
            where edge.IncidentCellIds.All(c=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.Land)
            from origin in edge.IncidentCellIds
            let target=edge.IncidentCellIds.Single(c=>c!=origin)
            let crop=Crop(origin)
            where crop.HasValue && river.Residual.FlowRaw<16_000_000L && origin!=other.TacticalTileId!.Value.FineStrategicCellId && target!=other.TacticalTileId!.Value.FineStrategicCellId
            select (River:river,Origin:Tile(origin),Target:Tile(target),Crop:crop.Value)).First();
        var at=witness.Origin;var next=witness.Target;var owner=founder.Owner;
        var edgeId=new PhysicalTacticalEdgeId(topology.Parameters,witness.River.Residual.Edge);
        var province=game.Geography.Boards.OrderBy(p=>p.Key.Value).First(p=>p.Value.Contains(at.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id)=>new(new PhysicalWorkerId(id),owner,province,witness.Crop,
            primary.Quote(at,PhysicalWorkerOccupation.Agriculture,witness.Crop).WholeTurnOutput,
            PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,at,PhysicalWorkerOccupation.Agriculture,at);
        var workers=new[]{Worker(1UL),Worker(2UL),new PhysicalWorkerRuntimeRecord(
            new PhysicalWorkerId(3UL),other.Owner,other.CellId,other.Commodity,
            primary.Quote(other.TacticalTileId!.Value,PhysicalWorkerOccupation.Agriculture,other.Commodity).WholeTurnOutput,
            PhysicalWorkerActivity.Producing,other.DemandMultiplierMicro,other.TacticalTileId!.Value,
            PhysicalWorkerOccupation.Agriculture,other.TacticalTileId!.Value)};
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition);
        Assert.Contains(genesis.KnownLand(owner).Crossings,c=>c.Edge==edgeId);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,topology.Parameters);
        var energy=new SuefElectricalPolicy(topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        var env=new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1000UL,0U,
            continuousGroundCapital:true,physicalGroundEffort:true);
        SuefMilitaryUnitDefinition Type(uint id,ulong load)=>new(id,SuefIndustrialFamily.Infantry,1UL,1UL,
            new[]{new SuefMilitaryUnitNeed(witness.Crop,50_000UL)},
            new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,speed),load);
        var military=new SuefMilitaryUnitPolicy(new[]{Type(1U,1_000_000UL),Type(2U,4_000_000UL)},
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),groundEffortUnitsPerTurn:speed,
            combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            groundCapacity:2,simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,
            environment:env,multiStepGround:true,temporalGroundContacts:true,unifiedTemporalMovement:true);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,primaryProduction:primary,
            inventoryDemand:rules.InventoryDemand,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:territorial,
            electrical:energy,industrialWorkMoneyMicro:2UL,industrialMaintenance:maintenance,industrialEffects:effects,militaryUnits:military);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var empty=Array.Empty<SuefFounderStep>();
        session.Advance(empty);
        session.Advance(empty,industrialFunding:new[]{new SuefIndustrialFundingOrder(owner,at,SuefIndustrialFamily.Infantry,2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL)});
        var acquired=session.Advance(empty,militaryPurchases:new[]{new SuefMilitaryPurchaseOrder(owner,at,province,1U),
            new SuefMilitaryPurchaseOrder(owner,at,province,2U)});
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,edgeId.FineStrategicEdgeId.Value);
        ulong CheckShared(SuefFirstEconomicPublication prior,SuefFirstEconomicPublication close,ulong expectedMilitary)
        {
            var traversal=close.Witness.MilitaryGroundTraversals;
            Assert.All(traversal,t=>{Assert.Equal(edgeId,t.Edge);Assert.Equal(owner,t.Owner);});
            Assert.Equal(expectedMilitary,traversal.Aggregate(0UL,(sum,t)=>checked(sum+t.CargoMicro)));
            var market=close.Economic.Result.Market;
            ulong civilian=market.RouteAudits.SelectMany(a=>a.Deliveries).Aggregate(0UL,(sum,d)=>
                checked(sum+d.CargoMicro*(ulong)d.Steps.Count(s=>s.Kind==FoundationMixedFreightLinkKind.Ground&&s.GroundEdge==edgeId.FineStrategicEdgeId)));
            var quote=Assert.Single(close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource);
            Assert.Equal(checked(civilian+expectedMilitary),quote.ObservedCargoMicro);
            var previous=prior.Economic.Result.NextAquaticHistory.Quotes.SingleOrDefault(q=>q.Profile.Resource==resource);
            var expected=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(new[]{quote.Profile},
                new[]{new FoundationLogisticsResourceLoad(resource,civilian+expectedMilitary)},rules.Cycle.CongestionRelaxation,
                new[]{FoundationLogisticsResourceCongestionPreview.RebaseOpening(quote.Profile,previous)}));
            Assert.Equal(expected,quote);
            Console.WriteLine($"GA_SHARED_GROUND_LOAD speed={speed} turn={close.State.Revision} commercial={civilian} military={expectedMilitary} total={quote.ObservedCargoMicro} next_surcharge={quote.ForwardNextSurchargeHalfMicro}");
            return civilian;
        }
        var light=acquired.State.Warfare.Units.Single(u=>u.UnitType==1U);
        var heavy=acquired.State.Warfare.Units.Single(u=>u.UnitType==2U);
        Assert.True(provider.Policy.RiverLoadCongestion);
        ulong Lagged(SuefFirstEconomicPublication prior)=>prior.Economic.History.ReadSurcharges().GetValueOrDefault(resource).Forward;
        ulong lightDuration=military.GroundDurationForUnit(light,edgeId,0,speed,0UL,provider,Lagged(acquired));
        ulong heavyDuration=military.GroundDurationForUnit(heavy,edgeId,0,speed,0UL,provider,Lagged(acquired));
        Assert.True(heavyDuration>lightDuration);
        Assert.InRange(lightDuration,1UL,999_999UL);
        if(speed==8U)Assert.True(heavyDuration>1_000_000UL);
        else Assert.InRange(heavyDuration,1UL,999_999UL);
        var heavyOrder=new SuefMilitaryMoveOrder(owner,heavy.Id,at,next);
        var lightOrder=new SuefMilitaryMoveOrder(owner,light.Id,at,next);
        using var naturalArchive=new MemoryStream();
        SuefEconomicReplayArchive.Write(naturalArchive,session);naturalArchive.Position=0;
        var naturalReplay=SuefEconomicReplayArchive.Read(naturalArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var arrived=session.Advance(empty,militaryMoves:new[]{lightOrder,heavyOrder});
        Assert.Empty(arrived.State.Constructions.Projects);
        CheckShared(acquired,arrived,heavyDuration>1_000_000UL?1_000_000UL:5_000_000UL);
        Assert.Equal(next,arrived.State.Warfare.Units.Single(u=>u.Id==light.Id).TacticalTile!.Value);
        Assert.Equal(heavyDuration>1_000_000UL?at:next,arrived.State.Warfare.Units.Single(u=>u.Id==heavy.Id).TacticalTile!.Value);
        Assert.Equal(50_000UL*lightDuration/1_000_000UL,arrived.Witness.MilitaryDemand.Where(d=>d.Unit==light.Id&&d.Node==at).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
        Assert.Equal(50_000UL*Math.Min(heavyDuration,1_000_000UL)/1_000_000UL,arrived.Witness.MilitaryDemand.Where(d=>d.Unit==heavy.Id&&d.Node==at).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
        Assert.Equal(arrived.Hash,naturalReplay.Advance(empty,militaryMoves:new[]{lightOrder,heavyOrder}).Hash);
        ulong remaining=heavyDuration>1_000_000UL?heavyDuration-1_000_000UL:0UL;
        var last=arrived;
        if(remaining>0UL)
        {
            using var carriedArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(carriedArchive,session);carriedArchive.Position=0;
            naturalReplay=SuefEconomicReplayArchive.Read(carriedArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(last.Hash,naturalReplay.LatestAccepted!.Hash);
            Assert.Throws<InvalidOperationException>(()=>session.Advance(empty,militaryMoves:new[]{heavyOrder}));
            Assert.Same(last.State,session.Current);
        }
        while(remaining>0UL)
        {
            var busy=last.State.Warfare.Units.Single(u=>u.Id==heavy.Id);
            Assert.Equal(new SuefMilitaryPendingGroundTravel(next,heavyDuration,remaining),busy.PendingGroundTravel);
            Assert.Equal(at,busy.TacticalTile!.Value);
            ulong consumed=Math.Min(remaining,1_000_000UL);
            var prior=last;
            last=session.Advance(empty);
            CheckShared(prior,last,remaining<=1_000_000UL?4_000_000UL:0UL);
            Assert.Equal(last.Hash,naturalReplay.Advance(empty).Hash);
            Assert.Equal(50_000UL*consumed/1_000_000UL,last.Witness.MilitaryDemand.Where(d=>d.Unit==heavy.Id&&d.Node==at).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
            remaining-=consumed;
        }
        Assert.Equal(next,last.State.Warfare.Units.Single(u=>u.Id==heavy.Id).TacticalTile!.Value);
        Assert.Null(last.State.Warfare.Units.Single(u=>u.Id==heavy.Id).PendingGroundTravel);
        var built=session.Advance(empty,funding:new[]{new SuefEdgeFundingOrder(owner,edgeId,5_000UL)},
            construction:new[]{new FoundationConstructionWorkerAssignment(workers[1].Id,1UL)});
        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        CheckShared(last,built,0UL);
        ulong capital=SuefMilitaryEnvironmentPolicy.OwnGroundCapital(built.State)[new(owner,null,edgeId,null)];
        ulong improved=military.GroundDurationForUnit(heavy,edgeId,0,speed,capital,provider);
        Assert.True(capital>0UL&&improved<heavyDuration);
        var back=heavyOrder with {Origin=next,Target=at};
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var replay=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        ulong lagged=Lagged(built);
        ulong actual=military.GroundDurationForUnit(heavy,edgeId,0,speed,capital,provider,lagged);
        Assert.True(lagged>0UL&&actual>improved);
        var moved=session.Advance(empty,militaryMoves:new[]{back});
        CheckShared(built,moved,actual<=1_000_000UL?4_000_000UL:0UL);
        Assert.Equal(moved.Hash,replay.Advance(empty,militaryMoves:new[]{back}).Hash);
        Assert.Equal(50_000UL*Math.Min(actual,1_000_000UL)/1_000_000UL,moved.Witness.MilitaryDemand.Where(d=>d.Unit==heavy.Id&&d.Node==next).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
        ulong left=actual>1_000_000UL?actual-1_000_000UL:0UL;
        while(left>0UL)
        {
            var traveling=moved.State.Warfare.Units.Single(u=>u.Id==heavy.Id);
            Assert.Equal(new SuefMilitaryPendingGroundTravel(at,actual,left),traveling.PendingGroundTravel);
            var prior=moved;
            moved=session.Advance(empty);
            CheckShared(prior,moved,left<=1_000_000UL?4_000_000UL:0UL);
            Assert.Equal(moved.Hash,replay.Advance(empty).Hash);
            left-=Math.Min(left,1_000_000UL);
        }
        Assert.Equal(at,moved.State.Warfare.Units.Single(u=>u.Id==heavy.Id).TacticalTile!.Value);
        Console.WriteLine($"GA_SHARED_GROUND_FEEDBACK speed={speed} lagged={lagged} individual_duration={improved} actual_duration={actual}");
        Console.WriteLine($"GA_LOGISTICS_CROSSING_LOAD speed={speed} flow={witness.River.Residual.FlowRaw} light_duration={lightDuration} heavy_duration={heavyDuration} capital={capital} improved_duration={improved}");
    }
}
