using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryCrossDomainNativeTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OpposingCivilizationsConcealInterceptBlockSupplyAndEngageAcrossBands(bool nativeProcurement)
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,2);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        var a=owners[0];var b=owners[1];
        var founder=game.Session.Current.Workers.Workers.First(w=>w.Owner==a);
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(topology.Parameters,id);
        IReadOnlyList<StrategicCellId> Neighbors(StrategicCellId id)=>topology.Cells[checked((int)id.Value-1)].AdjacentCellIds;
        bool Ocean(StrategicCellId id)=>surface.SurfaceAt(id)==FoundationFineSurfaceKind.OpenWater && !surface.IsProposedLake(id);
        CommodityId? Crop(StrategicCellId id)=>Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i))
            .Where(c=>primary.Quote(Tile(id),PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput>2_000_000UL)
            .Select(c=>(CommodityId?)c).FirstOrDefault();
        var coast=(from sea in topology.Cells
            where Ocean(sea.Id)
            from other in sea.AdjacentCellIds
            where Ocean(other)
            from left in sea.AdjacentCellIds
            where surface.SurfaceAt(left)==FoundationFineSurfaceKind.Land && !Neighbors(other).Contains(left)
            from right in Neighbors(other)
            where surface.SurfaceAt(right)==FoundationFineSurfaceKind.Land && right!=left && !Neighbors(sea.Id).Contains(right)
            let lc=Crop(left)
            let rc=Crop(right)
            where lc.HasValue && rc.HasValue
            select (Left:left,Right:right,SeaA:sea.Id,SeaB:other,CropA:lc!.Value,CropB:rc!.Value)).First();
        var landA=Tile(coast.Left);var landB=Tile(coast.Right);
        var seaA=Tile(coast.SeaA);var seaB=Tile(coast.SeaB);
        StrategicCellId Province(PhysicalTacticalTileId t)=>game.Geography.Boards.OrderBy(p=>p.Key.Value)
            .First(p=>p.Value.Contains(t.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id,CivilizationId owner,PhysicalTacticalTileId tile,CommodityId item)
            =>new(new PhysicalWorkerId(id),owner,Province(tile),item,primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput,
                PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,tile,PhysicalWorkerOccupation.Agriculture,tile);
        var workers=new[]{Worker(1,a,landA,coast.CropA),Worker(2,a,landA,coast.CropA),
            Worker(3,b,landB,coast.CropB),Worker(4,b,landB,coast.CropB)};
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition);
        PhysicalTacticalEdgeId Edge(PhysicalTacticalTileId land,PhysicalTacticalTileId water)
            =>new(topology.Parameters,topology.Cells[checked((int)land.FineStrategicCellId.Value-1)].IncidentEdgeIds
                .Single(e=>topology.Edges[checked((int)e.Value-1)].IncidentCellIds.Contains(water.FineStrategicCellId)));
        var edgeA=Edge(landA,seaA);var edgeB=Edge(landB,seaB);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,topology.Parameters);
        var energy=new SuefElectricalPolicy(topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        SuefMilitaryUnitDefinition Type(uint id,SuefIndustrialFamily family,SuefMilitaryDomain domain,SuefMilitaryDomain mask,CommodityId crop)
            =>new(id,family,1UL,1UL,new[]{new SuefMilitaryUnitNeed(crop,500_000UL)},
                new SuefMilitaryTacticalProfile(domain,mask,20U,10U,1U,10U),nativeProcurement?id*1_000_000UL:1_000_000UL);
        var military=new SuefMilitaryUnitPolicy(new[]{
            Type(1U,SuefIndustrialFamily.Infantry,SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,coast.CropA),
            Type(2U,SuefIndustrialFamily.Naval,SuefMilitaryDomain.SurfaceNaval,SuefMilitaryDomain.SurfaceNaval|SuefMilitaryDomain.Submarine,coast.CropB),
            Type(3U,SuefIndustrialFamily.Naval,SuefMilitaryDomain.Submarine,SuefMilitaryDomain.SurfaceNaval,coast.CropA),
            Type(4U,SuefIndustrialFamily.Aeronautics,SuefMilitaryDomain.Air,SuefMilitaryDomain.Land|SuefMilitaryDomain.Air,coast.CropB)},
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),groundEffortUnitsPerTurn:1U,
            combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,
            coastalTransport:new SuefMilitaryCoastalTransportPolicy(1UL,250_000U),persistentEmbarkation:true,
            surfaceNavalEnabled:true,submarineEnabled:true,airEnabled:true,
            detection:new SuefMilitaryDetectionPolicy(new[]{4U}),militaryExploration:true,
            supply:nativeProcurement?SuefMilitarySupplyPolicy.Native(lastLegWork:true,settleSeaFreight:true,sharedSeaHistory:true,temporalSupply:true):new SuefMilitarySupplyPolicy(100_000U,200_000U,12U,12U),retainTemporaryTransport:true,sharedIndustrialThroughput:nativeProcurement);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,
            settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:energy,industrialWorkMoneyMicro:2UL,
            industrialMaintenance:maintenance,industrialEffects:effects,militaryUnits:military);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var steps=Array.Empty<SuefFounderStep>();
        session.Advance(steps);
        session.Advance(steps,funding:new[]{new SuefEdgeFundingOrder(a,edgeA,1000UL),new SuefEdgeFundingOrder(b,edgeB,1000UL)},
            construction:new[]{new FoundationConstructionWorkerAssignment(workers[1].Id,1UL),new FoundationConstructionWorkerAssignment(workers[3].Id,2UL)});
        session.Advance(steps,industrialFunding:new[]{new SuefIndustrialFundingOrder(a,landA,SuefIndustrialFamily.Infantry,2UL),
            new SuefIndustrialFundingOrder(b,landB,SuefIndustrialFamily.Naval,2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL),new SuefIndustrialWorkOrder(workers[3].Id,2UL)});
        session.Advance(steps,industrialFunding:new[]{new SuefIndustrialFundingOrder(a,landA,SuefIndustrialFamily.Naval,2UL),
            new SuefIndustrialFundingOrder(b,landB,SuefIndustrialFamily.Aeronautics,2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,3UL),new SuefIndustrialWorkOrder(workers[3].Id,4UL)});
        if(nativeProcurement)
        {
            var before=session.Current;
            var purchase=new SuefMilitaryPurchaseOrder(a,landA,Province(landA),3U);
            var failure=Assert.Throws<InvalidOperationException>(()=>session.Advance(steps,
                militaryPurchases:new[]{purchase,purchase,purchase}));
            Assert.Contains("industrial throughput",failure.Message);
            Assert.Same(before,session.Current);
        }
        var fleet=session.Advance(steps,militaryPurchases:new[]{
            new SuefMilitaryPurchaseOrder(a,landA,Province(landA),1U),
            new SuefMilitaryPurchaseOrder(a,landA,Province(landA),3U),
            new SuefMilitaryPurchaseOrder(b,landB,Province(landB),2U),
            new SuefMilitaryPurchaseOrder(b,landB,Province(landB),4U)});
        var passenger=fleet.State.Warfare.Units.Single(u=>u.UnitType==1U);
        var ship=fleet.State.Warfare.Units.Single(u=>u.UnitType==2U);
        var sub=fleet.State.Warfare.Units.Single(u=>u.UnitType==3U);
        var plane=fleet.State.Warfare.Units.Single(u=>u.UnitType==4U);
        Assert.Equal(1_000_000UL,military.TransportLoadFor(passenger));
        Assert.Equal(nativeProcurement?2_000_000UL:1_000_000UL,military.TransportLoadFor(ship));
        Assert.Equal(nativeProcurement?3_000_000UL:1_000_000UL,military.TransportLoadFor(sub));
        Assert.Equal(nativeProcurement?4_000_000UL:1_000_000UL,military.TransportLoadFor(plane));
        MilitaryUnitRuntimeState Unit(SuefFirstEconomicPublication p,MilitaryUnitId id)=>p.State.Warfare.Units.Single(u=>u.Id==id);
        Assert.Equal(seaA,sub.TacticalTile!.Value);Assert.Equal(seaB,ship.TacticalTile!.Value);
        // A qualified command can be represented without authorizing a
        // river traversal. Rejection must leave the accepted turn intact.
        var riverTarget=SuefMilitaryPosition.AtRiver(new PhysicalTacticalEdgeId(topology.Parameters,new StrategicEdgeId(1UL)));
        var qualifiedIntent=SuefMilitaryMoveOrder.AtPositions(b,ship.Id,ship.Position!.Value,riverTarget);
        var acceptedCount=session.Accepted.Count;
        var rejected=Assert.Throws<InvalidOperationException>(()=>session.Advance(steps,militaryMoves:new[]{qualifiedIntent}));
        Assert.Contains("integrated publication contract",rejected.Message);
        Assert.Same(fleet.State,session.Current);
        Assert.Equal(acceptedCount,session.Accepted.Count);
        var launched=session.Advance(steps,militaryMoves:new[]{new SuefMilitaryMoveOrder(a,passenger.Id,landA,seaA)});
        Assert.True(Unit(launched,passenger.Id).IsEmbarked);
        Assert.Equal(military.TransportLoadFor(passenger),military.TransportLoadFor(Unit(launched,passenger.Id)));
        if(nativeProcurement)
        {
            var needs=launched.Witness.MilitaryDemand.Where(d=>d.Unit==passenger.Id).ToArray();
            Assert.Contains(needs,d=>d.Remote is null);
            Assert.Contains(needs,d=>d.Remote?.Tile==seaA);
            var remote=Assert.Single(needs,d=>d.Remote is not null);
            Assert.Equal(remote,Assert.Single(launched.Witness.MilitaryLastLeg,r=>r.Need.Unit==passenger.Id).Need);
        }
        Assert.Contains(session.VisibilityFor(b).DetectedMilitary,c=>c.Unit==passenger.Id && c.Domain==SuefMilitaryDomain.SurfaceNaval);
        Assert.DoesNotContain(session.VisibilityFor(b).DetectedMilitary,c=>c.Unit==sub.Id);
        Assert.True(military.CanEngage(ship,sub)); // Capability alone is not detection.
        var fire=new SuefMilitaryEngagementOrder(a,sub.Id,ship.Id);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(steps,militaryEngagements:new[]{fire}));
        Assert.Same(launched.State,session.Current);
        var hostile=session.Advance(steps,militaryHostility:new[]{new SuefMilitaryHostilityOrder(a,b)});
        Assert.Throws<InvalidOperationException>(()=>session.Advance(steps,militaryEngagements:new[]{new SuefMilitaryEngagementOrder(b,ship.Id,sub.Id)}));
        Assert.Same(hostile.State,session.Current);
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);
        Assert.Equal(SuefEconomicReplayArchive.NamingFormatVersion,System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(archive.ToArray().AsSpan(8,4)));
        Assert.Equal(31U,System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(archive.ToArray().AsSpan(44,4)));
        archive.Position=0;
        var replay=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var intercept=new SuefMilitaryEngagementOrder(b,ship.Id,passenger.Id);
        var battle=session.Advance(steps,militaryEngagements:new[]{fire,intercept});
        var replayBattle=replay.Advance(steps,militaryEngagements:new[]{intercept,fire});
        Assert.Equal(battle.Hash,replayBattle.Hash);
        Assert.Equal(battle.Witness.MilitaryLastLeg.ToArray(),replayBattle.Witness.MilitaryLastLeg.ToArray());
        Assert.Empty(battle.Witness.MilitaryRetaliations);
        Assert.True(Unit(battle,ship.Id).IntegrityMicro+100_000UL<Unit(hostile,ship.Id).IntegrityMicro);
        Assert.True(Unit(battle,passenger.Id).IntegrityMicro+100_000UL<Unit(hostile,passenger.Id).IntegrityMicro);
        Assert.InRange(Unit(hostile,sub.Id).IntegrityMicro-Unit(battle,sub.Id).IntegrityMicro,0UL,1000UL);
        var accessible=military.Supply!.Project(battle.State,game.Geography,military)[sub.Id];
        Assert.True(accessible.FractionMicro>0U);
        if(nativeProcurement)
        {
            Assert.Equal(SuefMilitarySupplyPolicy.Scale,accessible.FractionMicro);
            Assert.Equal(1U,accessible.Hops!.Value);
            var leg=Assert.Single(battle.Witness.MilitaryLastLeg,r=>r.Need.Unit==sub.Id);
            Assert.False(leg.Air);Assert.Equal(1U,leg.Hops);
            Assert.Equal((UInt128)leg.Need.DemandMicro,leg.CargoHopMicro);
            Assert.Equal(edgeA,leg.Port!.Edge);
            Assert.Equal(seaA,Assert.Single(leg.Path!.Water));
            var raw=battle.Maintenance!.Buckets.SelectMany(x=>x.Shares).Single(s=>s.Asset.MilitaryUnit==sub.Id);
            var freight=Assert.Single(battle.Maintenance.MilitarySeaFreight,r=>r.Unit==sub.Id);
            Assert.Equal(SuefMilitarySeaFreight.ReceivedGoods(leg.Need.DemandMicro,raw),freight.GoodsMicro);
            Assert.True(freight.BurdenScaled>0);
            Assert.Equal(leg.Path,freight.Path);
            var portKey=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.MaritimeAccess,landA.FineStrategicCellId.Value,seaA.FineStrategicCellId.Value);
            Assert.True(battle.Witness.History.ReadResiduals().ContainsKey(FoundationUniversalUseConsolidationPreview.Finite(portKey)));
            Assert.Equal(battle.Maintenance.MilitarySeaFreight.ToArray(),replayBattle.Maintenance!.MilitarySeaFreight.ToArray());
            var fulfilled=Assert.Single(battle.Sustainability!.Materials,m=>m.Asset.MilitaryUnit==sub.Id);
            Assert.Equal(raw.MaintainedNumerator*fulfilled.Denominator,
                fulfilled.FulfilledNumerator*raw.Denominator*raw.Asset.DemandMicro);
        }
        // The passenger leaves the surface slot, the ship enters it and
        // the aircraft observes the submerged unit from the neighboring tile.
        var landing=new SuefMilitaryMoveOrder(a,passenger.Id,seaA,landA);
        var blockade=new SuefMilitaryMoveOrder(b,ship.Id,seaB,seaA);
        var recon=new SuefMilitaryMoveOrder(b,plane.Id,landB,seaB);
        var occupied=session.Advance(steps,militaryMoves:new[]{landing,blockade,recon});
        Assert.Equal(occupied.Hash,replay.Advance(steps,militaryMoves:new[]{recon,blockade,landing}).Hash);
        Assert.Equal(landA,Unit(occupied,passenger.Id).TacticalTile!.Value);
        Assert.False(Unit(occupied,passenger.Id).IsEmbarked);Assert.Null(Unit(occupied,passenger.Id).WaitingTransport);
        if(nativeProcurement)
        {
            var needs=occupied.Witness.MilitaryDemand.Where(d=>d.Unit==passenger.Id).ToArray();
            Assert.Contains(needs,d=>d.Remote is null);
            var remote=Assert.Single(needs,d=>d.Remote is not null);
            Assert.Equal(remote,Assert.Single(occupied.Witness.MilitaryLastLeg,r=>r.Need.Unit==passenger.Id).Need);
        }
        Assert.Equal(seaA,Unit(occupied,ship.Id).TacticalTile!.Value);
        Assert.Equal(seaA,Unit(occupied,sub.Id).TacticalTile!.Value);
        Assert.Contains(session.VisibilityFor(b).DetectedMilitary,c=>c.Unit==sub.Id && c.Domain==SuefMilitaryDomain.Submarine);
        Assert.Equal(0U,military.Supply.Project(occupied.State,game.Geography,military)[sub.Id].FractionMicro);
        var overflight=new SuefMilitaryMoveOrder(b,plane.Id,seaB,seaA);
        var allBands=session.Advance(steps,militaryMoves:new[]{overflight});
        Assert.Equal(allBands.Hash,replay.Advance(steps,militaryMoves:new[]{overflight}).Hash);
        Assert.Equal(3,allBands.State.Warfare.Units.Count(u=>u.IsActiveSuefUnit && u.TacticalTile==seaA));
        var material=Assert.Single(allBands.Sustainability!.Materials,m=>m.Asset.MilitaryUnit==sub.Id);
        Assert.True(material.FulfilledNumerator.IsZero);
        if(nativeProcurement)
        {
            var blocked=Assert.Single(allBands.Witness.UnreachableMilitaryDemand,d=>d.Unit==sub.Id);
            Assert.Equal(500_000UL,blocked.DemandMicro);Assert.Equal(landA,blocked.Node);
            Assert.Equal(blocked,Assert.Single(allBands.Witness.MilitaryDemand,d=>d.Unit==sub.Id));
            Assert.DoesNotContain(allBands.Witness.MilitaryProcurement,d=>d.Unit==sub.Id);
            Assert.DoesNotContain(allBands.Witness.MilitaryLastLeg,d=>d.Need.Unit==sub.Id);
            Assert.DoesNotContain(allBands.Maintenance!.MilitarySeaFreight,d=>d.Unit==sub.Id);
            Assert.DoesNotContain(allBands.Maintenance!.Buckets.SelectMany(x=>x.Shares),s=>s.Asset.MilitaryUnit==sub.Id);
            Assert.Equal(material.Denominator,material.UnmetNumerator);
            Assert.Equal(new System.Numerics.BigInteger(blocked.DemandMicro),material.DemandMicro);
        }
        else
        {
            Assert.Empty(allBands.Witness.UnreachableMilitaryDemand);
            Assert.Empty(allBands.Witness.MilitaryLastLeg);
            Assert.Empty(allBands.Maintenance!.MilitarySeaFreight);
            Assert.Contains(allBands.Maintenance!.Buckets.SelectMany(x=>x.Shares),s=>s.Asset.MilitaryUnit==sub.Id);
        }
        Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(allBands.State),c=>c.Tile==seaA);
        var airAttack=new SuefMilitaryEngagementOrder(b,plane.Id,passenger.Id);
        var antiSub=new SuefMilitaryEngagementOrder(b,ship.Id,sub.Id);
        var struck=session.Advance(steps,militaryEngagements:new[]{airAttack,antiSub});
        Assert.Equal(struck.Hash,replay.Advance(steps,militaryEngagements:new[]{antiSub,airAttack}).Hash);
        Assert.Equal(new SuefMilitaryEngagementOrder(a,sub.Id,ship.Id),Assert.Single(struck.Witness.MilitaryRetaliations));
        Assert.True(Unit(struck,sub.Id).IntegrityMicro<Unit(allBands,sub.Id).IntegrityMicro);
        Assert.True(Unit(struck,ship.Id).IntegrityMicro<Unit(allBands,ship.Id).IntegrityMicro);
        Assert.True(Unit(struck,passenger.Id).IntegrityMicro<Unit(allBands,passenger.Id).IntegrityMicro);
        Assert.Equal(landB,Unit(struck,plane.Id).SupplyTile);
        Assert.Equal(struck.State.Treasury.Get(a).TotalSuefMilitaryPurchaseDebitsScaled,
            fleet.State.Treasury.Get(a).TotalSuefMilitaryPurchaseDebitsScaled);
    }
}
