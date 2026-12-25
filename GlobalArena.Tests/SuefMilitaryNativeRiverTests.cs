using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryNativeRiverTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeBankTransferCarriesAndReplaysActualRiverPosition(bool mouth)
    {
        var template=SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Logistics=template.Rules.Logistics,
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var founder=game.Session.Current.Workers.Workers.Single();var owner=founder.Owner;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        var freight=new SuefPreparedAquaticFreight(surface,rules.Logistics.SeaRate);
        PhysicalTacticalTileId Tile(StrategicCellId id)=>new(topology.Parameters,id);
        CommodityId? Crop(StrategicCellId id)=>Enumerable.Range(3,6).Select(i=>new CommodityId((uint)i))
            .Where(c=>primary.Quote(Tile(id),PhysicalWorkerOccupation.Agriculture,c).WholeTurnOutput>2_000_000UL)
            .Select(c=>(CommodityId?)c).FirstOrDefault();
        IEnumerable<FoundationAquaticLocation> Targets(StrategicEdgeId river)
        {
            var at=FoundationAquaticLocation.River(river);
            var vertices=topology.Edges[checked((int)river.Value-1)].IncidentVertexIds
                .Select(v=>topology.Vertices[checked((int)v.Value-1)]);
            return (mouth?vertices.SelectMany(v=>v.IncidentCellIds).Distinct()
                    .Select(FoundationAquaticLocation.Sea):
                vertices.SelectMany(v=>v.IncidentEdgeIds).Distinct().Where(e=>e!=river)
                    .Select(FoundationAquaticLocation.River))
                .Where(t=>freight.IsMilitaryWater(t)&&freight.QuoteWaterLink(at,t) is not null)
                .Where(t=>t.Kind!=FoundationAquaticLocationKind.RiverEdge||
                    topology.Edges[checked((int)t.Ordinal-1)].IncidentCellIds.All(c=>Crop(c).HasValue))
                .OrderBy(t=>t.Ordinal);
        }
        var reach=(from r in surface.GameplayRivers
            where freight.QuoteReach(r.Residual.Edge).HasValue
            let edge=topology.Edges[checked((int)r.Residual.Edge.Value-1)]
            where edge.IncidentCellIds.All(c=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.Land)
            let a=edge.IncidentCellIds[0]
            let b=edge.IncidentCellIds[1]
            let ac=Crop(a)
            let bc=Crop(b)
            where ac.HasValue&&bc.HasValue
            from next in Targets(edge.Id)
            select (Edge:new PhysicalTacticalEdgeId(topology.Parameters,edge.Id),A:Tile(a),B:Tile(b),CropA:ac!.Value,CropB:bc!.Value,Next:next)).First();
        StrategicCellId Province(PhysicalTacticalTileId tile)=>game.Geography.Boards.OrderBy(b=>b.Key.Value)
            .First(b=>b.Value.Contains(tile.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id,PhysicalTacticalTileId tile,CommodityId item)
            =>new(new PhysicalWorkerId(id),owner,Province(tile),item,primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput,
                PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,tile,PhysicalWorkerOccupation.Agriculture,tile);
        var additional=reach.Next.Kind==FoundationAquaticLocationKind.RiverEdge?
            topology.Edges[checked((int)reach.Next.Ordinal-1)].IncidentCellIds
                .Where(c=>c!=reach.A.FineStrategicCellId&&c!=reach.B.FineStrategicCellId)
                .Select((c,i)=>Worker(checked((ulong)i+4UL),Tile(c),Crop(c)!.Value)):
            Enumerable.Empty<PhysicalWorkerRuntimeRecord>();
        var workers=new[]{Worker(1,reach.A,reach.CropA),Worker(2,reach.A,reach.CropA),Worker(3,reach.B,reach.CropB)}
            .Concat(additional).ToArray();
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition);
        Assert.True(genesis.IsKnownConstructionSite(owner,reach.Edge,reach.A,reach.A.FineStrategicCellId));
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,topology.Parameters);
        var energy=new SuefElectricalPolicy(topology.Parameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        var military=new SuefMilitaryUnitPolicy(new[]{
            new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
                new[]{new SuefMilitaryUnitNeed(reach.CropA,500_000UL)},
                new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,10U))},
            new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),groundEffortUnitsPerTurn:1U,
            simultaneousGroundMovement:true,coastalTransport:new SuefMilitaryCoastalTransportPolicy(1UL,250_000U),persistentEmbarkation:true,
            combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true),
            simultaneousCombat:true,groundRangeEnabled:true,surfaceNavalEnabled:true,militaryExploration:true,
            detection:new SuefMilitaryDetectionPolicy(Array.Empty<uint>()),
            supply:SuefMilitarySupplyPolicy.Native(lastLegWork:true,settleSeaFreight:true,sharedSeaHistory:true,temporalSupply:true),
            retainTemporaryTransport:true,
            environment:new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1000UL,0U,continuousGroundCapital:true,physicalGroundEffort:true),
            multiStepGround:true,temporalGroundContacts:true,temporalFixedDomains:true,unifiedTemporalMovement:true,
            groundCapacity:WarfareRuntimeState.UnboundedFriendlyCapacity);
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,
            settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:energy,industrialWorkMoneyMicro:2UL,
            industrialMaintenance:maintenance,industrialEffects:effects,militaryUnits:military);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var steps=Array.Empty<SuefFounderStep>();
        session.Advance(steps);
        session.Advance(steps,industrialFunding:new[]{new SuefIndustrialFundingOrder(owner,reach.A,SuefIndustrialFamily.Infantry,2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL)});
        var acquired=session.Advance(steps,militaryPurchases:new[]{new SuefMilitaryPurchaseOrder(owner,reach.A,Province(reach.A),1U)});
        var passenger=Assert.Single(acquired.State.Warfare.Units);
        var river=SuefMilitaryPosition.AtRiver(reach.Edge);
        var launch=SuefMilitaryMoveOrder.AtPositions(owner,passenger.Id,passenger.Position!.Value,river);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(steps,militaryMoves:new[]{launch}));
        Assert.Same(acquired.State,session.Current);
        var bank=session.Advance(steps,funding:new[]{new SuefEdgeFundingOrder(owner,reach.Edge,1000UL){RiverBank=reach.A.FineStrategicCellId}},
            construction:new[]{new FoundationConstructionWorkerAssignment(workers[1].Id,1UL)});
        Assert.True(Assert.Single(bank.State.Constructions.Projects).IsActivated);
        SuefFirstEconomicPublication Finish(SuefFirstEconomicPublication close)
        {
            int carried=0;
            while(Assert.Single(close.State.Warfare.Units).PendingPositionTravel is not null)
            {
                Assert.Empty(close.Witness.MilitaryCoastalTraversals);
                Assert.Empty(close.Witness.MilitaryNauticalTraversals);
                var waiting=Assert.Single(close.State.Warfare.Units);
                Assert.Equal(waiting.PendingPositionTravel!.RemainingMicro,SuefMilitaryFigures.Own(waiting).OwnRemainingTravelMicro);
                Assert.True(++carried<20,"Unexpectedly long bank transfer");
                close=session.Advance(steps);
            }
            return close;
        }
        // Use exactly the owner-scoped command boundary called by the
        // Godot draft on End Turn. Failed endpoint choices are atomic.
        SuefFirstEconomicPublication PlayerMove(SuefMilitaryMoveOrder order)
        {
            var player=new SuefPlayerSession(session,owner,Array.Empty<SuefAiGrowthRequest>());
            var before=session.Current;
            Assert.Throws<ArgumentException>(()=>player.AdvanceWithQualifiedMilitaryMove(order.Unit,
                order.OriginPosition.Tile,order.OriginPosition.River,null,null));
            Assert.Same(before,session.Current);
            return player.AdvanceWithQualifiedMilitaryMove(order.Unit,order.OriginPosition.Tile,
                order.OriginPosition.River,order.TargetPosition.Tile,order.TargetPosition.River).Publication;
        }
        var embarked=Finish(PlayerMove(launch));
        var vessel=Assert.Single(embarked.State.Warfare.Units);
        Assert.Equal(river,vessel.Position);Assert.Null(vessel.TacticalTile);Assert.True(vessel.IsEmbarked);
        Assert.Equal(CanonicalWorldStateHasher.SuefMilitaryQualifiedPositionFormatVersion,embarked.Hash.FormatVersion);
        var receipt=Assert.Single(embarked.Witness.MilitaryCoastalTraversals);
        Assert.Equal(FoundationAquaticLocation.River(reach.Edge.FineStrategicEdgeId),receipt.Access.Water);
        Assert.True(receipt.Embarking);
        Assert.Equal(military.TransportLoadFor(passenger),receipt.CargoMicro);
        var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverBankAccess,
            reach.A.FineStrategicCellId.Value,reach.Edge.FineStrategicEdgeId.Value);
        Assert.True(Assert.Single(embarked.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource).ObservedCargoMicro>=receipt.CargoMicro);
        Assert.Empty(embarked.Witness.MilitaryGroundTraversals);
        var stationary=session.Advance(steps);
        Assert.Contains(stationary.Witness.MilitaryDemand,d=>d.Remote?.Position==river);
        var originWater=FoundationAquaticLocation.River(reach.Edge.FineStrategicEdgeId);
        var nextPosition=SuefMilitaryPosition.AtWater(topology.Parameters,reach.Next);
        SuefFirstEconomicPublication Sail(SuefMilitaryPosition from,SuefMilitaryPosition to,
            FoundationAquaticLocation waterFrom,FoundationAquaticLocation waterTo)
        {
            var join=freight.ObserveJoin(waterFrom,waterTo)!;
            var order=SuefMilitaryMoveOrder.AtPositions(owner,vessel.Id,from,to);
            var close=Finish(PlayerMove(order));
            var moved=Assert.Single(close.State.Warfare.Units);
            Assert.Equal(to,moved.Position);
            Assert.Equal(vessel.Embarkation,moved.Embarkation);
            Assert.Empty(close.Witness.MilitaryCoastalTraversals);
            Assert.Empty(close.Witness.MilitaryGroundTraversals);
            var rows=close.Witness.MilitaryNauticalTraversals;
            Assert.Equal(mouth?1:2,rows.Count);
            foreach(var half in join.RiverHalves)
            {
                var key=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,
                    half.Edge.Value,half.Endpoint.Value);
                var row=Assert.Single(rows,r=>r.Resource==key);
                Assert.Equal(waterFrom,row.From);Assert.Equal(waterTo,row.To);
                Assert.Equal(vessel.Id,row.Unit);Assert.Equal(owner,row.Owner);
                Assert.Equal(freight.DownstreamAt(half.Edge,half.Endpoint,
                    waterFrom.Kind==FoundationAquaticLocationKind.RiverEdge&&waterFrom.Ordinal==half.Edge.Value),row.Downstream);
                Assert.Equal(military.TransportLoadFor(vessel),row.CargoMicro);
                var profile=freight.QuoteNauticalReach(half.Edge,rules.Logistics.RiverReferenceFlow,
                    rules.Logistics.RiverReferenceCargo)!.Profile(half,rules.Logistics.Sensitivity.RiverMicro);
                var observed=Assert.Single(close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==key);
                Assert.Equal(profile,observed.Profile);
                Assert.True(observed.ObservedCargoMicro>=row.CargoMicro);
            }
            return close;
        }
        var sailed=Sail(river,nextPosition,originWater,reach.Next);
        var paused=session.Advance(steps);
        Assert.Empty(paused.Witness.MilitaryNauticalTraversals);
        Assert.Contains(paused.Witness.MilitaryDemand,d=>d.Remote?.Position==nextPosition);
        var back=Sail(nextPosition,river,reach.Next,originWater);
        foreach(var forward in sailed.Witness.MilitaryNauticalTraversals)
            Assert.NotEqual(forward.Downstream,Assert.Single(back.Witness.MilitaryNauticalTraversals,r=>r.Resource==forward.Resource).Downstream);
        Console.WriteLine($"GA_NATIVE_RIVER_NAVIGATION mouth={mouth} halves={sailed.Witness.MilitaryNauticalTraversals.Count} reversed=true");
        var land=SuefMilitaryMoveOrder.AtPositions(owner,vessel.Id,river,SuefMilitaryPosition.AtTile(reach.B));
        var landed=Finish(PlayerMove(land));
        var returned=Assert.Single(landed.State.Warfare.Units);
        Assert.False(returned.IsAtSea);Assert.Equal(reach.B,returned.TacticalTile!.Value);
        Assert.Equal(river,returned.WaitingTransport!.Position);
        Assert.Equal(vessel.Embarkation,returned.WaitingTransport!.Launch);
        Assert.False(Assert.Single(landed.Witness.MilitaryCoastalTraversals).Embarking);
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);
        Assert.Equal(SuefEconomicReplayArchive.NamingFormatVersion,System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(archive.ToArray().AsSpan(8,4)));
        Assert.Equal(33U,System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(archive.ToArray().AsSpan(44,4)));
        archive.Position=0;
        var replay=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(landed.Hash,new CanonicalWorldStateHasher().Compute(replay.Current));
        Assert.Equal(returned.WaitingTransport,Assert.Single(replay.Current.Warfare.Units).WaitingTransport);
        Console.WriteLine($"GA_NATIVE_RIVER_BANK edge={reach.Edge.FineStrategicEdgeId.Value} cargo={receipt.CargoMicro} replay=true waiting=true");
    }
}
