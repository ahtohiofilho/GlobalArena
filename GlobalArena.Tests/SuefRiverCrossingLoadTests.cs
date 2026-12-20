using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRiverCrossingLoadTests
{
    [Fact]
    public void IndividualPayloadLimitFallsWithResistanceAndRisesWithSurvivingCapital()
    {
        BigInteger Limit(ulong channel,ulong capital)=>SuefRiverCrossingLoad.Limit(1_000_000UL,channel,capital,1_000_000UL)!.Value;
        Assert.Null(SuefRiverCrossingLoad.Limit(1_000_000UL,0UL,0UL,1_000_000UL));
        Assert.Equal(new BigInteger(2_250_000UL),Limit(800_000UL,0UL));
        Assert.Equal(new BigInteger(1_500_000UL),Limit(2_000_000UL,0UL));
        Assert.Equal(new BigInteger(4_000_000UL),Limit(2_000_000UL,5_000_000UL));
        Assert.True(Limit(2_000_000UL,4_999_999UL)<4_000_000UL);
        Assert.True(Limit(2_000_000UL,ulong.MaxValue)>Limit(2_000_000UL,5_000_000UL));
        Assert.Throws<ArgumentException>(()=>SuefRiverCrossingLoad.Limit(0UL,1UL,0UL,1UL));
    }

    [Fact]
    public void NativeRiverRejectsHeavyUnitUntilCommissionedSurvivingCapitalSupportsIt()
    {
        var template=SuefExperimentalStartup.MilitaryCandidate(123456789UL,48,1,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Logistics=template.Rules.Logistics,
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=game.Session.Current.Workers.Workers.Single();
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
            where crop.HasValue && river.Residual.FlowRaw<16_000_000L
            select (River:river,Origin:Tile(origin),Target:Tile(target),Crop:crop.Value)).First();
        var at=witness.Origin;var next=witness.Target;var owner=founder.Owner;
        var edgeId=new PhysicalTacticalEdgeId(topology.Parameters,witness.River.Residual.Edge);
        var province=game.Geography.Boards.OrderBy(p=>p.Key.Value).First(p=>p.Value.Contains(at.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id)=>new(new PhysicalWorkerId(id),owner,province,witness.Crop,
            primary.Quote(at,PhysicalWorkerOccupation.Agriculture,witness.Crop).WholeTurnOutput,
            PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,at,PhysicalWorkerOccupation.Agriculture,at);
        var workers=new[]{Worker(1UL),Worker(2UL)};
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
            new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,10U),load);
        var military=new SuefMilitaryUnitPolicy(new[]{Type(1U,1_000_000UL),Type(2U,4_000_000UL)},
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),groundEffortUnitsPerTurn:10U,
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
        var light=acquired.State.Warfare.Units.Single(u=>u.UnitType==1U);
        var heavy=acquired.State.Warfare.Units.Single(u=>u.UnitType==2U);
        var natural=provider.RiverCrossingLoadLimit(edgeId,0UL,env.GroundCapitalReferenceMicro)!.Value;
        Assert.InRange(natural,new BigInteger(1_000_000UL),new BigInteger(3_999_999UL));
        var heavyOrder=new SuefMilitaryMoveOrder(owner,heavy.Id,at,next);
        var rejected=Assert.Throws<InvalidOperationException>(()=>session.Advance(empty,militaryMoves:new[]{heavyOrder}));
        Assert.Contains("transport load exceeds",rejected.Message);
        Assert.Same(acquired.State,session.Current);
        var lightOrder=new SuefMilitaryMoveOrder(owner,light.Id,at,next);
        var arrived=session.Advance(empty,militaryMoves:new[]{lightOrder});
        Assert.Equal(next,arrived.State.Warfare.Units.Single(u=>u.Id==light.Id).TacticalTile!.Value);
        var built=session.Advance(empty,funding:new[]{new SuefEdgeFundingOrder(owner,edgeId,5_000UL)},
            construction:new[]{new FoundationConstructionWorkerAssignment(workers[1].Id,1UL)});
        Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
        ulong capital=SuefMilitaryEnvironmentPolicy.OwnGroundCapital(built.State)[new(owner,null,edgeId,null)];
        Assert.True(provider.RiverCrossingLoadLimit(edgeId,capital,env.GroundCapitalReferenceMicro)!.Value>=4_000_000UL);
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var replay=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var moved=session.Advance(empty,militaryMoves:new[]{heavyOrder});
        Assert.Equal(next,moved.State.Warfare.Units.Single(u=>u.Id==heavy.Id).TacticalTile!.Value);
        Assert.Equal(moved.Hash,replay.Advance(empty,militaryMoves:new[]{heavyOrder}).Hash);
        Console.WriteLine($"GA_LOGISTICS_CROSSING_LOAD flow={witness.River.Residual.FlowRaw} natural={natural} capital={capital} improved={provider.RiverCrossingLoadLimit(edgeId,capital,env.GroundCapitalReferenceMicro)}");
    }
}
