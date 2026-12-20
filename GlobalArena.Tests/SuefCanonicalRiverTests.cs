using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCanonicalRiverTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void GameplayMaskPreservesPhysicalWaterAndBindsNativeConsumers(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var source=surface.Source;
        var topology=source.World.PhysicalTopology;
        long cutoff=surface.GameplayRiverCutoffRaw!.Value;
        Assert.Equal(2_000_000L,cutoff);
        Assert.Equal(8_000_000L,surface.GameplayMouthCutoffRaw);
        Assert.Equal(2_000_000L,surface.GameplayTributaryCutoffRaw);
        var old=SuefRetentionIntegratedCandidate.Generate(source,config.World.Retention,config.World.RetentionLossRaw,overflowAtSpill:true);
        Assert.Null(old.GameplayRiverCutoffRaw);
        Assert.Equal(old.Edges.ToArray(),surface.Edges.ToArray());
        Assert.Equal(old.OverflowLakes.ToArray(),surface.OverflowLakes.ToArray());
        Assert.Equal(old.Loss.Flow.CoastalRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw);
        Assert.Equal(old.Loss.Flow.TotalAppliedLossRaw,surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.NotEqual(SuefPhysicalGeographySignature.Compute(old),geography.PhysicalIdentity);
        Assert.Equal(surface.MaterializedRivers(cutoff).Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]>=8_000_000L&&surface.BranchMouthDischargeByEdge[r.Residual.Edge]>=2_000_000L).ToArray(),surface.GameplayRivers.ToArray());
        Assert.Equal(cutoff,surface.ResolveRiverCutoff(1L));
        Assert.Equal(cutoff,surface.ResolveRiverCutoff(4_000_000L));
        var noncanonical=old.GameplayRivers.Where(r=>!surface.HasGameplayRiver(r.Residual.Edge)).ToArray();
        Assert.NotEmpty(noncanonical);
        var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
        var admission=new SuefKnownAquaticAdmission(surface,config.Rules.Logistics.SeaRate);
        var provider=new SuefBoundNaturalLogistics(geography,config.Rules.Logistics);
        var world=source.World;
        int I(ulong id)=>checked((int)id-1);
        var witness=noncanonical.First(r=>topology.Edges[I(r.Residual.Edge.Value)].IncidentCellIds
            .All(c=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.Land));
        var witnessEdge=topology.Edges[I(witness.Residual.Edge.Value)];
        var a=witnessEdge.IncidentCellIds[0];var b=witnessEdge.IncidentCellIds[1];
        var id=new PhysicalTacticalEdgeId(topology.Parameters,witnessEdge.Id);
        var ta=world.Tiles[I(a.Value)];var tb=world.Tiles[I(b.Value)];
        ulong noRiver=config.Rules.Logistics.Operating.Ground(ta.TemperatureRaw,ta.MoistureRaw,
            tb.TemperatureRaw,tb.MoistureRaw,source.SharedRelief!.Boundaries[I(witnessEdge.Id.Value)].MinimumSampledVariationRaw,0L);
        Assert.Equal(noRiver,provider.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit);
        Assert.False(provider.HasNavigableRiverBank(id,a));
        Assert.Null(admission.RiverBankResource(new FoundationAquaticBankAccess(a,FoundationAquaticLocation.River(witnessEdge.Id))));
        Assert.Null(freight.QuoteReach(witnessEdge.Id));
        Assert.Null(geography.NaturalEnergy.RiverAt(id));
        var scout=new SuefMovementExplorationCandidate(surface,new PhysicalTacticalTileId(topology.Parameters,a),4_000_000L);
        Assert.Equal(cutoff,scout.RiverCutoffRaw);
        Assert.All(noncanonical,r=>Assert.Null(freight.QuoteReach(r.Residual.Edge)));
        Assert.All(geography.NaturalEnergy.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge)));
        var admitted=surface.GameplayRivers.First(r=>freight.QuoteReach(r.Residual.Edge).HasValue);
        Assert.True(surface.HasGameplayRiver(admitted.Residual.Edge));

        // The individual nautical burden and the commercial resource use
        // precisely the same canonical water reach, directional rate and
        // flow-derived capacity, without a hard maximum ship load.
        var logistics=config.Rules.Logistics;
        Assert.All(noncanonical,r=>Assert.Null(freight.QuoteNauticalReach(r.Residual.Edge,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)));
        var nautical=freight.QuoteNauticalReach(admitted.Residual.Edge,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)!;
        Assert.Equal(admitted.Residual.FlowRaw,nautical.FlowRaw);
        Assert.Equal(admitted.Residual.From,nautical.From);
        Assert.Equal(admitted.Residual.To,nautical.To);
        Assert.Equal(freight.QuoteReach(admitted.Residual.Edge)!.Value,nautical.FreeRate);
        Assert.Equal(FoundationCanonicalRiverCapacityPreview.ReferenceCapacity(admitted.Residual.FlowRaw,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo),nautical.ReferenceCargoMicro);
        const uint sensitivity=50_000U;
        var light=nautical.RateForLoad(nautical.ReferenceCargoMicro,sensitivity);
        var heavy=nautical.RateForLoad(checked(2UL*nautical.ReferenceCargoMicro),sensitivity);
        Assert.True(heavy.DownstreamUnitCostMicro>light.DownstreamUnitCostMicro);
        Assert.True(heavy.UpstreamUnitCostMicro>light.UpstreamUnitCostMicro);
        Assert.True(heavy.UpstreamUnitCostMicro>=heavy.DownstreamUnitCostMicro);
        Assert.Equal(nautical.FreeRate,nautical.RateForLoad(nautical.ReferenceCargoMicro,0U));
        Assert.Throws<ArgumentOutOfRangeException>(()=>nautical.RateForLoad(0UL,sensitivity));
        var riverIds=surface.GameplayRivers.Select(r=>r.Residual.Edge).ToHashSet();
        var pair=(from river in surface.GameplayRivers
            from endpoint in topology.Edges[I(river.Residual.Edge.Value)].IncidentVertexIds
            from neighbor in topology.Vertices[I(endpoint.Value)].IncidentEdgeIds
            where neighbor!=river.Residual.Edge && riverIds.Contains(neighbor)
            let first=FoundationAquaticLocation.River(river.Residual.Edge)
            let second=FoundationAquaticLocation.River(neighbor)
            where freight.QuoteWaterLink(first,second) is not null
            select new SuefAdmittedWaterLink(first,second)).First();
        var seller=new CivilizationId(1UL);
        var scope=new SuefAquaticResourceScope(freight,Array.Empty<FoundationAquaticPortQuote>(),new[]{pair},
            logistics.Sensitivity,logistics.RiverReferenceFlow,logistics.RiverReferenceCargo,logistics.SeaLearningCargo,seller:seller);
        var shared=new SuefAquaticResourceScope.Shared(new Dictionary<CivilizationId,SuefAquaticResourceScope>{{seller,scope}});
        var halves=freight.ObserveJoin(pair.A,pair.B)!.RiverHalves;
        Assert.Equal(2,halves.Count);
        foreach(var half in halves)
        {
            var reach=freight.QuoteNauticalReach(half.Edge,logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)!;
            var profile=reach.Profile(half,logistics.Sensitivity.RiverMicro);
            Assert.Equal(profile,Assert.Single(shared.ReadProfiles(),p=>p.Resource==profile.Resource));
        }
        // Exact local knowledge of both banks and both junctions is
        // required. A river location is its edge, not a surrogate tile.
        var required=new[]{pair.A,pair.B}.SelectMany(at=>
        {
            var reachEdge=topology.Edges[I(at.Ordinal)];
            return reachEdge.IncidentCellIds.Concat(reachEdge.IncidentVertexIds
                .SelectMany(v=>topology.Vertices[I(v.Value)].IncidentCellIds));
        }).Distinct().OrderBy(c=>c.Value).Select(c=>new PhysicalTacticalTileId(topology.Parameters,c)).ToArray();
        var empty=SuefRevealedTerritorySnapshot.EmptyFromScout(scout);
        var local=empty.WithAdditionalKnownTiles(required);
        var missing=empty.WithAdditionalKnownTiles(required.Skip(1));

        // A military remote delivery is one real bank transfer followed
        // by the commercial water path. No terminal at the destination.
        var bankCell=topology.Edges[I(pair.A.Ordinal)].IncidentCellIds[0];
        var bank=new PhysicalTacticalTileId(topology.Parameters,bankCell);
        var bankAccess=new FoundationAquaticBankAccess(bankCell,pair.A);
        ulong construction=logistics.Construction.CoastBaseCostMoneyMicro;
        var bankTile=world.Tiles[I(bankCell.Value)];
        var bankRelief=source.SharedRelief!.Boundaries[I(pair.A.Ordinal)].MinimumSampledApproachRaw(bankCell);
        var portQuote=new FoundationAquaticPortQuote(bankAccess,
            logistics.Operating.Access(bankTile.TemperatureRaw,surface.EffectiveMoistureAt(bankCell),bankRelief),
            construction,logistics.CoastCargo,seller,construction);
        var destinationPosition=SuefMilitaryPosition.AtWater(topology.Parameters,pair.B);
        SuefAutonomyOpening SupplyOpening(SuefRevealedTerritorySnapshot knowledge,FoundationAquaticPortQuote terminal,
            bool restrict=false)
        {
            var known=admission.CaptureTerritory(knowledge,new[]{terminal});
            // Use the real known-water links. Ground movement is not
            // needed for this last-leg fixture; no fake terminal added.
            var land=new SuefFrozenLandFreight(freight.Identity,seller,cutoff,
                admission.LandTopology.CaptureTerritory(knowledge).Land,
                new(),0,Array.Empty<FoundationSpillMixedLink>(),Array.Empty<FoundationLogisticsResourceProfile>());
            var supplyScope=new SuefAquaticResourceScope(freight,known.Ports,known.Links.Where(l=>
                (l.A==pair.A&&l.B==pair.B)||(l.A==pair.B&&l.B==pair.A)),
                logistics.Sensitivity,logistics.RiverReferenceFlow,logistics.RiverReferenceCargo,
                logistics.SeaLearningCargo,seller:seller);
            if(restrict)supplyScope.RestrictTerminals(_=>false);
            return supplyScope.FreezeAutonomy(land,10UL,FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        }
        var supplyOpening=SupplyOpening(local,portQuote);
        var supplied=Assert.IsType<SuefMilitaryAquaticSupplyRoute>(supplyOpening.FindMilitaryAquaticSupply(bank,destinationPosition));
        // Actual native bank quote: same profile as the commercial
        // terminal, never the land crossing or the opposite bank.
        var bankProfile=provider.MilitaryRiverBankProfile(bankAccess,construction);
        var naturalBankProfile=provider.MilitaryRiverBankProfile(bankAccess,0UL);
        Assert.True(admission.KnownMilitaryRiverBank(local,bankAccess));
        Assert.False(admission.KnownMilitaryRiverBank(empty,bankAccess));
        Assert.False(admission.KnownMilitaryRiverBank(empty.WithAdditionalKnownTiles(new[]{bank}),bankAccess));
        Assert.False(admission.KnownMilitaryRiverBank(local,new FoundationAquaticBankAccess(a,FoundationAquaticLocation.River(id.FineStrategicEdgeId))));
        var bankLandPosition=SuefMilitaryPosition.AtTile(bank);
        var bankWaterPosition=SuefMilitaryPosition.AtWater(topology.Parameters,pair.A);
        var bankPassenger=new MilitaryUnitRuntimeState(new MilitaryUnitId(777UL),seller,new StrategicCellId(1UL))
        {UnitType=1U,Family=SuefIndustrialFamily.Infantry,TacticalTile=bank,AcquisitionMoneyMicro=1UL};
        var bankTransport=new SuefMilitaryCoastalTransportPolicy(construction,250_000U);
        var embarkOrder=SuefMilitaryMoveOrder.AtPositions(seller,bankPassenger.Id,bankLandPosition,bankWaterPosition);
        var bankCargo=logistics.CoastCargo;
        var embarkQuote=bankTransport.PreviewRiverBank(bankPassenger,embarkOrder,bankAccess,bankProfile,seller,
            bankPassenger.StrategicCellId,bankCargo,0UL);
        Assert.Equal(bankAccess,embarkQuote.Access);Assert.True(embarkQuote.Embarking);
        Assert.Equal(bankWaterPosition,embarkQuote.Arrival.Position);
        Assert.Null(embarkQuote.Arrival.TacticalTile);
        Assert.Equal(bank,embarkQuote.Arrival.Embarkation!.Port);
        Assert.Equal(construction,embarkQuote.Arrival.Embarkation.LaunchCapitalMicro);
        Assert.Throws<InvalidOperationException>(()=>bankTransport.PreviewRiverBank(bankPassenger,embarkOrder,bankAccess,
            naturalBankProfile,null,bankPassenger.StrategicCellId,bankCargo,0UL));
        Assert.Throws<InvalidOperationException>(()=>bankTransport.PreviewRiverBank(bankPassenger,embarkOrder,bankAccess,
            bankProfile,new CivilizationId(2UL),bankPassenger.StrategicCellId,bankCargo,0UL));
        var pressuredBank=bankTransport.PreviewRiverBank(bankPassenger,embarkOrder,bankAccess,bankProfile,seller,
            bankPassenger.StrategicCellId,bankCargo,checked(2UL*bankProfile.ForwardFreeHalfMicro));
        Assert.True(pressuredBank.DurationMicro>embarkQuote.DurationMicro);
        var landOrder=SuefMilitaryMoveOrder.AtPositions(seller,bankPassenger.Id,bankWaterPosition,bankLandPosition);
        var landQuote=bankTransport.PreviewRiverBank(embarkQuote.Arrival,landOrder,bankAccess,naturalBankProfile,null,
            bankPassenger.StrategicCellId,bankCargo,0UL);
        Assert.False(landQuote.Embarking);Assert.False(landQuote.Arrival.IsAtSea);
        Assert.Equal(bankLandPosition,landQuote.Arrival.Position);
        Assert.Equal(bankTransport.LoadedDurationMicro(construction,naturalBankProfile,bankCargo,0UL),landQuote.DurationMicro);
        void VerifyBankClock(MilitaryUnitRuntimeState origin,SuefMilitaryMoveOrder move,SuefMilitaryRiverBankTransfer transfer)
        {
            var intent=new SuefPositionedMilitaryMove(move.Owner,move.Unit,move.OriginPosition,move.TargetPosition);
            var occupants=new[]{new SuefPositionedMilitaryUnit(origin,move.OriginPosition)};
            var leg=new SuefTimedPositionLeg(intent,transfer.DurationMicro,transfer.Arrival);
            var result=SuefTemporalGroundMovement.ResolvePositions(occupants,new[]{leg},1,
                BaselineDiplomacyRuntimeState.Empty,fixedDomains:true,carryNautical:true);
            if(transfer.DurationMicro<=1_000_000UL)
            {
                var batch=Assert.Single(result.Arrivals);
                Assert.Equal(transfer.DurationMicro,batch.AtMicro);
                Assert.Same(transfer.Arrival,Assert.Single(batch.Legs).CoastalArrival);
                Assert.Empty(result.Pending);
            }
            else
            {
                Assert.Empty(result.Arrivals);
                var pending=Assert.Single(result.Pending).Value;
                Assert.Equal(transfer.DurationMicro-1_000_000UL,pending.RemainingMicro);
                Assert.Equal(move.TargetPosition,pending.Target);
            }
        }
        VerifyBankClock(bankPassenger,embarkOrder,embarkQuote);
        VerifyBankClock(embarkQuote.Arrival,landOrder,landQuote);
        // Retain the real river position without requiring a second port
        // investment for the same vessel. Its original launch quality
        // survives natural landing, land relocation and damage.
        var retainedLanding=bankTransport.PreviewRiverBank(embarkQuote.Arrival,landOrder,bankAccess,
            naturalBankProfile,null,bankPassenger.StrategicCellId,bankCargo,0UL,retainTransport:true).Arrival;
        var retainedVessel=Assert.IsType<SuefWaitingTransport>(retainedLanding.WaitingTransport);
        Assert.Equal(bankWaterPosition,retainedVessel.Position);
        Assert.Equal(embarkQuote.Arrival.Embarkation,retainedVessel.Launch);
        Assert.True(SuefMilitaryPositionEncoding.RequiresQualifiedFormat(retainedLanding));
        var oppositeBank=new PhysicalTacticalTileId(topology.Parameters,
            topology.Edges[I(pair.A.Ordinal)].IncidentCellIds.Single(c=>c!=bankCell));
        var walked=retainedLanding.WithVerifiedPosition(oppositeBank,retainedLanding.StrategicCellId);
        Assert.Equal(retainedVessel,walked.WaitingTransport);
        var oppositeAccess=new FoundationAquaticBankAccess(oppositeBank.FineStrategicCellId,pair.A);
        var oppositeNatural=provider.MilitaryRiverBankProfile(oppositeAccess,0UL);
        var returnOrder=SuefMilitaryMoveOrder.AtPositions(seller,walked.Id,walked.Position!.Value,bankWaterPosition);
        var reembarked=bankTransport.PreviewRiverBank(walked,returnOrder,oppositeAccess,oppositeNatural,null,
            bankPassenger.StrategicCellId,bankCargo,0UL,retainTransport:true);
        Assert.Equal(retainedVessel.Launch,reembarked.Arrival.Embarkation);
        Assert.Null(reembarked.Arrival.WaitingTransport);
        Assert.Throws<InvalidOperationException>(()=>bankTransport.PreviewRiverBank(walked,returnOrder,oppositeAccess,
            oppositeNatural,null,bankPassenger.StrategicCellId,bankCargo,0UL));
        var enemyOwner=new CivilizationId(2UL);
        var enemyShip=new MilitaryUnitRuntimeState(new MilitaryUnitId(778UL),enemyOwner,new StrategicCellId(1UL))
        {UnitType=2U,Family=SuefIndustrialFamily.Naval,Position=bankWaterPosition,AcquisitionMoneyMicro=1UL,
            Embarkation=new SuefMilitaryEmbarkation(oppositeBank,construction)};
        var enemies=BaselineDiplomacyRuntimeState.Empty.WithRelation(seller,enemyOwner,BaselineDiplomacyRelationKind.Enemy);
        var interceptors=new HashSet<MilitaryUnitId>{enemyShip.Id};
        var ashore=walked.WithVerifiedIntegrity(800_000UL,System.Numerics.BigInteger.Zero);
        Assert.Equal(retainedVessel,ashore.WaitingTransport);
        var intercepted=SuefWaitingTransport.Intercept(new[]{ashore,enemyShip},interceptors,enemies)[0];
        Assert.Null(intercepted.WaitingTransport);
        Assert.Equal(ashore.Position,intercepted.Position);
        Assert.Equal(ashore.IntegrityMicro,intercepted.IntegrityMicro);
        var elsewhere=enemyShip.WithVerifiedPhysicalPosition(destinationPosition,enemyShip.StrategicCellId,enemyShip.Embarkation);
        Assert.Same(ashore,SuefWaitingTransport.Intercept(new[]{ashore,elsewhere},interceptors,enemies)[0]);
        Assert.Same(ashore,SuefWaitingTransport.Intercept(new[]{ashore,enemyShip},interceptors,BaselineDiplomacyRuntimeState.Empty)[0]);

        // An unfinished launch persists on its actual land origin.
        // Resume only the frozen remaining time; never award an early arrival.
        var launchIntent=new SuefPositionedMilitaryMove(seller,bankPassenger.Id,bankLandPosition,bankWaterPosition);
        var launchLeg=new SuefTimedPositionLeg(launchIntent,embarkQuote.DurationMicro,embarkQuote.Arrival);
        var launchTick=SuefTemporalGroundMovement.ResolvePositions(new[]{new SuefPositionedMilitaryUnit(bankPassenger,bankLandPosition)},
            new[]{launchLeg},1,BaselineDiplomacyRuntimeState.Empty,fixedDomains:true,carryNautical:true);
        var launchPending=Assert.Single(launchTick.Pending).Value;
        var waitingPassenger=bankPassenger.WithVerifiedPendingPositionTravel(launchPending);
        Assert.Equal(bankLandPosition,waitingPassenger.Position);
        Assert.False(waitingPassenger.IsAtSea);
        Assert.True(SuefMilitaryPositionEncoding.RequiresQualifiedFormat(waitingPassenger));
        var carriedLaunch=new Dictionary<MilitaryUnitId,SuefPendingPositionTravel>{{waitingPassenger.Id,launchPending}};
        var launchOpening=new[]{new SuefPositionedMilitaryUnit(waitingPassenger,bankLandPosition)};
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.ResolvePositions(launchOpening,
            new[]{launchLeg},1,BaselineDiplomacyRuntimeState.Empty,fixedDomains:true,carryNautical:true,carried:carriedLaunch));
        var launchFinish=SuefTemporalGroundMovement.ResolvePositions(launchOpening,
            new[]{launchLeg with {DurationMicro=launchPending.RemainingMicro}},1,
            BaselineDiplomacyRuntimeState.Empty,fixedDomains:true,carryNautical:true,carried:carriedLaunch);
        Assert.Equal(launchPending.RemainingMicro,Assert.Single(launchFinish.Arrivals).AtMicro);
        Assert.Empty(launchFinish.Pending);
        Assert.Null(Assert.Single(launchFinish.Arrivals[0].Legs).CoastalArrival!.PendingPositionTravel);
        Console.WriteLine($"GA_RIVER_RETAIN seed={seed} frozen_launch={retainedVessel.Launch.LaunchCapitalMicro} remaining={launchPending.RemainingMicro} intercepted=true");

        Console.WriteLine($"GA_RIVER_BANK_TRANSFER seed={seed} launch={embarkQuote.DurationMicro} landing={landQuote.DurationMicro} pressure={pressuredBank.DurationMicro}");

        Assert.Equal(bankAccess,supplied.Origin);
        Assert.Equal(destinationPosition,supplied.Destination);
        Assert.Equal(0UL,supplied.SeaDistanceHalfEdges);
        Assert.Equal(0UL,supplied.SeaPhysicalHalfMicro);
        Assert.Equal(0UL,supplied.SeaConsolidationHalfMicro);
        var link=Assert.Single(supplied.AquaticWitness);
        var from=FoundationMixedLocation.Water(pair.A);
        Assert.Equal(link.A==from?link.AtoBHalfMicro:link.BtoAHalfMicro,supplied.RiverPhysicalHalfMicro);
        Assert.Equal(checked(2UL*portQuote.EffectiveUnitCostMicro),supplied.DepartureHalfMicro);
        Assert.Equal(checked(supplied.DepartureHalfMicro+supplied.RiverPhysicalHalfMicro),supplied.TotalHalfMicro);
        Assert.Equal(FoundationMaritimeAutonomyPreview.Capability(construction,construction),supplied.CapabilityMicro);
        var stationed=Assert.IsType<SuefMilitaryAquaticSupplyRoute>(supplyOpening.FindMilitaryAquaticSupply(bank,
            SuefMilitaryPosition.AtWater(topology.Parameters,pair.A)));
        Assert.Empty(stationed.AquaticWitness);
        Assert.Equal(stationed.DepartureHalfMicro,stationed.TotalHalfMicro);
        Assert.Null(supplyOpening.FindMilitaryAquaticSupply(bank,destinationPosition,
            new HashSet<SuefMilitaryPosition>{destinationPosition}));
        Assert.Null(supplyOpening.FindMilitaryAquaticSupply(bank,destinationPosition,
            new HashSet<SuefMilitaryPosition>{SuefMilitaryPosition.AtWater(topology.Parameters,pair.A)}));
        Assert.Null(SupplyOpening(empty,portQuote).FindMilitaryAquaticSupply(bank,destinationPosition));
        Assert.Null(SupplyOpening(local,portQuote with {HypotheticalOwner=null,HypotheticalActivatedCapitalMicro=0UL})
            .FindMilitaryAquaticSupply(bank,destinationPosition));
        Assert.Null(SupplyOpening(local,portQuote with {HypotheticalOwner=new CivilizationId(2UL)})
            .FindMilitaryAquaticSupply(bank,destinationPosition));
        Assert.Null(SupplyOpening(local,portQuote,restrict:true).FindMilitaryAquaticSupply(bank,destinationPosition));
        Assert.Equal(required,local.KnownTiles.ToArray());
        Console.WriteLine($"GA_RIVER_SUPPLY seed={seed} access={supplied.DepartureHalfMicro} river={supplied.RiverPhysicalHalfMicro} total={supplied.TotalHalfMicro}");
        // Actual native market allocation and the one shared physical close.
        // Explicit detached production fixture: two claimants at the bank
        // share one million goods, not two independent markets.
        var marketLand=new SuefFrozenLandFreight(freight.Identity,seller,cutoff,
            admission.LandTopology.CaptureTerritory(local).Land,new(),0,
            Array.Empty<FoundationSpillMixedLink>(),Array.Empty<FoundationLogisticsResourceProfile>());
        var supplyShared=new SuefAquaticResourceScope.Shared(
            new Dictionary<CivilizationId,SuefAquaticResourceScope>{{seller,supplyOpening.Scope}});
        var sharedOpening=supplyShared.Freeze(
            new Dictionary<CivilizationId,SuefFrozenLandFreight>{{seller,marketLand}},10UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        var frozenRoute=Assert.IsType<SuefMilitaryAquaticSupplyRoute>(
            sharedOpening.Sellers[seller].Autonomy.FindMilitaryAquaticSupply(bank,destinationPosition));
        Assert.Equal(bankProfile,Assert.Single(supplyShared.ReadProfiles(),p=>p.Resource==bankProfile.Resource));
        Assert.Equal(supplied,frozenRoute);
        Assert.Equal(supplied.GetHashCode(),frozenRoute.GetHashCode());
        byte[] EncodeRoute(SuefMilitaryAquaticSupplyRoute route)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            SuefMilitaryPositionEncoding.WriteSupplyRoute(writer,route);
            writer.Flush();return stream.ToArray();
        }
        Assert.Equal(EncodeRoute(supplied),EncodeRoute(frozenRoute));
        Assert.False(EncodeRoute(frozenRoute).SequenceEqual(EncodeRoute(frozenRoute with {
            RiverPhysicalHalfMicro=checked(frozenRoute.RiverPhysicalHalfMicro+1UL)})));
        var linkChanged=frozenRoute.AquaticWitness.Select(l=>l with {
            ReferenceCargoMicro=l.ReferenceCargoMicro==ulong.MaxValue?ulong.MaxValue-1UL:checked(l.ReferenceCargoMicro+1UL)}).ToArray();
        var samePrice=frozenRoute with {AquaticWitness=linkChanged};
        Assert.Equal(frozenRoute.TotalHalfMicro,samePrice.TotalHalfMicro);
        Assert.False(EncodeRoute(frozenRoute).SequenceEqual(EncodeRoute(samePrice)));
        // A numeric cell ordinal and the identical numeric edge ordinal
        // must never have the same canonical bytes.
        var sameOrdinal=pair.A.Ordinal;
        var cellPosition=SuefMilitaryPosition.AtTile(new PhysicalTacticalTileId(topology.Parameters,
            new StrategicCellId(sameOrdinal)));
        var riverPosition=SuefMilitaryPosition.AtWater(topology.Parameters,pair.A);
        byte[] EncodePosition(SuefMilitaryPosition position)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            SuefMilitaryPositionEncoding.Write(writer,position);
            writer.Flush();return stream.ToArray();
        }
        SuefMilitaryPosition DecodePosition(byte[] bytes)
        {
            using var reader=new BinaryReader(new MemoryStream(bytes));
            return SuefMilitaryPositionEncoding.Read(reader,topology);
        }
        Assert.True(sameOrdinal<=(ulong)topology.Cells.Count);
        Assert.Equal(12,EncodePosition(riverPosition).Length);
        Assert.Equal(cellPosition,DecodePosition(EncodePosition(cellPosition)));
        Assert.Equal(riverPosition,DecodePosition(EncodePosition(riverPosition)));
        Assert.False(EncodePosition(cellPosition).SequenceEqual(EncodePosition(riverPosition)));
        var invalidKind=EncodePosition(riverPosition);invalidKind[0]=99;
        Assert.Throws<InvalidDataException>(()=>DecodePosition(invalidKind));
        var invalidOrdinal=EncodePosition(riverPosition);Array.Clear(invalidOrdinal,4,8);
        Assert.Throws<InvalidDataException>(()=>DecodePosition(invalidOrdinal));
        // Malformed input must be constructed at the wire boundary,
        // not by bypassing the already validated physical ID constructor.
        byte[] Outside(uint kind,ulong ordinal)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            writer.Write(kind);writer.Write(ordinal);writer.Flush();
            return stream.ToArray();
        }
        Assert.Throws<InvalidDataException>(()=>DecodePosition(Outside(2U,checked((ulong)topology.Edges.Count+1UL))));
        Assert.Throws<InvalidDataException>(()=>DecodePosition(Outside(1U,checked((ulong)topology.Cells.Count+1UL))));
        Assert.Throws<InvalidDataException>(()=>DecodePosition(Outside(2U,ulong.MaxValue)));
        Assert.Throws<EndOfStreamException>(()=>DecodePosition(EncodePosition(riverPosition).Take(11).ToArray()));
        // Preserve the legacy tile-only byte contract while representing
        // all three mixed move kinds in one qualified order stream.
        var moveId=new MilitaryUnitId(99UL);
        var secondRiver=SuefMilitaryPosition.AtWater(topology.Parameters,pair.B);
        var riverOrders=new[]{
            SuefMilitaryMoveOrder.AtPositions(seller,moveId,cellPosition,riverPosition),
            SuefMilitaryMoveOrder.AtPositions(seller,moveId,riverPosition,secondRiver),
            SuefMilitaryMoveOrder.AtPositions(seller,moveId,secondRiver,cellPosition)};
        Assert.All(riverOrders,o=>Assert.True(o.IsQualified));
        var legacyMove=new SuefMilitaryMoveOrder(seller,moveId,cellPosition.Tile!.Value,required[0]);
        Assert.False(legacyMove.IsQualified);
        var allOrders=new[]{legacyMove}.Concat(riverOrders).ToArray();
        byte[] EncodeMoves(IReadOnlyList<SuefMilitaryMoveOrder> rows,bool qualified)
        {
            using var stream=new MemoryStream();
            using var writer=new BinaryWriter(stream);
            SuefMilitaryUnitPolicy.WriteMoves(writer,rows,qualified);
            writer.Flush();return stream.ToArray();
        }
        var legacyBytes=EncodeMoves(new[]{legacyMove},false);
        Assert.Equal(36,legacyBytes.Length);
        using(var oldReader=new BinaryReader(new MemoryStream(legacyBytes)))
        {
            Assert.Equal(legacyMove,Assert.Single(SuefMilitaryUnitPolicy.ReadMoves(oldReader,topology.Parameters,n=>Assert.Equal(1,n))));
            Assert.Equal(oldReader.BaseStream.Length,oldReader.BaseStream.Position);
        }
        Assert.Throws<InvalidOperationException>(()=>EncodeMoves(riverOrders,false));
        byte[] qualifiedBytes=EncodeMoves(allOrders,true);
        Assert.Equal(4+40*allOrders.Length,qualifiedBytes.Length);
        SuefMilitaryMoveOrder[] DecodeMoves(byte[] bytes)
        {
            using var reader=new BinaryReader(new MemoryStream(bytes));
            return SuefMilitaryUnitPolicy.ReadQualifiedMoves(reader,topology,n=>Assert.Equal(allOrders.Length,n));
        }
        Assert.Equal(allOrders,DecodeMoves(qualifiedBytes));
        var badOrder=(byte[])qualifiedBytes.Clone();badOrder[20]=99;
        Assert.Throws<InvalidDataException>(()=>DecodeMoves(badOrder));
        Assert.Throws<EndOfStreamException>(()=>DecodeMoves(qualifiedBytes.Take(qualifiedBytes.Length-1).ToArray()));
        Assert.NotEqual(riverOrders[0],riverOrders[0] with {TargetPosition=cellPosition});
        Assert.Equal(cellPosition,legacyMove.OriginPosition);
        Console.WriteLine($"GA_QUALIFIED_MOVE_CODEC seed={seed} legacy_bytes={legacyBytes.Length} qualified_bytes={qualifiedBytes.Length}");

        var item=new CommodityId(1U);
        var need=new SuefMilitaryUnitDemand(new MilitaryUnitId(7UL),seller,bank,new StrategicCellId(1UL),
            item,1_000_000UL,new SuefMilitaryRemotePosition(destinationPosition,false));
        // Generate the receipt claim through the same temporal admission
        // and classification that the native calendar now calls.
        SuefMilitarySupplyPolicy.RemoteRequest Request(SuefMilitaryUnitDemand row)
            =>new(row.Owner,row.Node,row.Remote!);
        var request=Request(need);
        var clear=new HashSet<SuefMilitaryPosition>();
        var access=SuefMilitarySupplyPolicy.ProjectRiverRequests(sharedOpening,new[]{request,request},_=>clear,_=>true);
        Assert.Single(access);
        var admittedClaims=SuefMilitarySupplyPolicy.ClassifyTemporalClaims(new[]{need},access);
        Assert.Empty(admittedClaims.Unreachable);
        var claim=Assert.Single(admittedClaims.LastLeg);
        Assert.Equal(2U,claim.Hops);
        Assert.Equal(frozenRoute,claim.AquaticRoute);
        Assert.Null(claim.Path);
        Assert.Null(claim.Port);

        // A single basket follows actual presence, without duplicating
        // procurement at a common anchor. A blockade on the second reach
        // isolates only that slice; the first remains supplied.
        var initialPosition=new SuefMilitaryTimedPosition(bank,need.Province,
            new SuefMilitaryRemotePosition(SuefMilitaryPosition.AtWater(topology.Parameters,pair.A),false));
        var finalPosition=new SuefMilitaryTimedPosition(bank,need.Province,need.Remote);
        var timeline=SuefMilitaryPresenceCalendar.Build(initialPosition,
            new[]{new SuefMilitaryTimedArrival(finalPosition,400_000UL)});
        var split=SuefMilitaryPresenceCalendar.Attribute(need,timeline);
        Assert.Equal(new[]{400_000UL,600_000UL},split.Select(n=>n.DemandMicro));
        var splitRequests=split.Select(Request).ToArray();
        var isolated=SuefMilitarySupplyPolicy.ProjectRiverRequests(sharedOpening,splitRequests,
            _=>new HashSet<SuefMilitaryPosition>{destinationPosition},_=>true);
        var splitClaims=SuefMilitarySupplyPolicy.ClassifyTemporalClaims(split,isolated);
        Assert.Equal(split[1],Assert.Single(splitClaims.Unreachable));
        Assert.Equal(split[0],Assert.Single(splitClaims.LastLeg).Need);
        Assert.Equal(1U,Assert.Single(splitClaims.LastLeg).Hops);
        Assert.Equal(split[0],Assert.Single(SuefMilitarySupplyPolicy.AdmittedClaims(split,splitClaims.Unreachable)));
        var disallowed=SuefMilitarySupplyPolicy.ProjectRiverRequests(sharedOpening,splitRequests,_=>clear,_=>false);
        var deniedClaims=SuefMilitarySupplyPolicy.ClassifyTemporalClaims(split,disallowed);
        Assert.Equal(split.ToArray(),deniedClaims.Unreachable.ToArray());
        Assert.Empty(deniedClaims.LastLeg);
        var electric=need with {Item=FoundationElectricityCommodity.Item};
        Assert.Empty(SuefMilitarySupplyPolicy.ClassifyTemporalClaims(new[]{electric},access).LastLeg);
        Assert.Throws<InvalidOperationException>(()=>SuefMilitarySupplyPolicy.ProjectRiverRequests(sharedOpening,
            new[]{request with {Position=request.Position with {Air=true}}},_=>clear,_=>true));
        Console.WriteLine($"GA_RIVER_TEMPORAL_ADMISSION seed={seed} admitted={split[0].DemandMicro} isolated={split[1].DemandMicro} hops={claim.Hops}");
        var cyclePolicy=config.Rules.Cycle;
        var market=new FoundationPhysicalCommodityMarketInputs(
            new[]{new FoundationPhysicalCommodityDemandLine(bank,seller,item,1,2_000_000UL)},
            new[]{new FoundationPhysicalCommodityMarketDemand(bank,item,1,2_000_000UL)},
            new[]{new FoundationPhysicalSupplyLot(bank,seller,PhysicalWorkerOccupation.Agriculture,item,1,1_000_000UL)},
            cyclePolicy.Cargo.Commodities,1,2_000_000UL,1_000_000UL);
        var close=SuefEconomicClose.Evaluate(sharedOpening,market,cyclePolicy.Cargo,
            new Dictionary<CivilizationId,uint>{{seller,0U}},new[]{seller},1_000_000UL,
            cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,
            (opening,accounting)=>SuefMilitarySeaFreight.ReadShared(opening,market,accounting,provider,cyclePolicy,new[]{claim}));
        var receipt=Assert.Single(close.MilitarySeaFreight);
        Assert.Equal(500_000UL,receipt.GoodsMicro);
        Assert.Equal(cyclePolicy.Cargo.CargoMicro(item,receipt.GoodsMicro),receipt.CargoMicro);
        Assert.Equal(frozenRoute.TotalHalfMicro,receipt.RateHalfMicro);
        Assert.Equal(SuefMilitarySeaFreight.Burden(receipt.CargoMicro,receipt.RateHalfMicro),receipt.BurdenScaled);
        Assert.Null(receipt.Path);
        Assert.Equal(frozenRoute,receipt.AquaticRoute);
        var bankResource=admission.RiverBankResource(bankAccess)!.Value;
        var resources=halves.Select(h=>freight.QuoteNauticalReach(h.Edge,logistics.RiverReferenceFlow,
            logistics.RiverReferenceCargo)!.Profile(h,logistics.Sensitivity.RiverMicro).Resource).Append(bankResource).ToHashSet();
        Assert.Equal(3,resources.Count);
        foreach(var quote in close.NextAquaticHistory.Quotes)
            Assert.Equal(resources.Contains(quote.Profile.Resource)?receipt.CargoMicro:0UL,quote.ObservedCargoMicro);
        Assert.All(resources,resource=>Assert.Contains(close.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource));
        // A zero actual receipt must create no new freight or use.
        var noReceipts=new FoundationPhysicalEconomicAccountingProposal(
            Array.Empty<FoundationPhysicalEconomicAccountingLine>(),Array.Empty<FoundationPhysicalEconomicAccountTotal>());
        Assert.Empty(SuefMilitarySeaFreight.ReadShared(sharedOpening,market,noReceipts,provider,cyclePolicy,new[]{claim}));
        Assert.Throws<InvalidOperationException>(()=>SuefMilitarySeaFreight.ReadShared(sharedOpening,market,close.Accounting,
            provider,cyclePolicy,new[]{claim,claim,claim}));
        // Forged component that otherwise reconciles its money total
        // must fail the independent native physical witness audit.
        var forged=frozenRoute with {RiverPhysicalHalfMicro=checked(frozenRoute.RiverPhysicalHalfMicro+1UL)};
        var badReceipt=receipt with {AquaticRoute=forged,RateHalfMicro=forged.TotalHalfMicro,
            BurdenScaled=SuefMilitarySeaFreight.Burden(receipt.CargoMicro,forged.TotalHalfMicro)};
        var idleDeliveries=new Dictionary<CivilizationId,IReadOnlyList<FoundationAutonomyDeliveryEvidence>>
            {{seller,Array.Empty<FoundationAutonomyDeliveryEvidence>()}};
        Assert.Throws<InvalidOperationException>(()=>supplyShared.Next(sharedOpening,cyclePolicy.Cargo.CargoUnitCode,
            idleDeliveries,cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,new[]{badReceipt}));
        // Actual movement and received supply share the same two finite
        // half-reach keys. A duplicate or reversed receipt cannot inflate
        // either the physical load or learning observation.
        var nauticalRows=halves.Select(h=>new SuefMilitaryNauticalTraversal(
            bankPassenger.Id,seller,pair.A,pair.B,
            new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.RiverHalfReach,h.Edge.Value,h.Endpoint.Value),
            freight.DownstreamAt(h.Edge,h.Endpoint,h.Edge.Value==pair.A.Ordinal),bankCargo)).ToArray();
        var combinedHistory=supplyShared.Next(sharedOpening,cyclePolicy.Cargo.CargoUnitCode,idleDeliveries,
            cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,new[]{receipt},nauticalTraversals:nauticalRows);
        foreach(var row in nauticalRows)
        {
            var physical=Assert.Single(combinedHistory.Quotes,q=>q.Profile.Resource==row.Resource);
            Assert.Equal(checked(bankCargo+receipt.CargoMicro),physical.ObservedCargoMicro);
            var expected=Assert.Single(FoundationLogisticsResourceCongestionPreview.NextSparse(
                new[]{physical.Profile},new[]{new FoundationLogisticsResourceLoad(row.Resource,physical.ObservedCargoMicro)},
                cyclePolicy.CongestionRelaxation,new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>()));
            Assert.Equal(expected,physical);
        }
        Assert.Throws<InvalidOperationException>(()=>supplyShared.Next(sharedOpening,cyclePolicy.Cargo.CargoUnitCode,
            idleDeliveries,cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,nauticalTraversals:
                nauticalRows.Append(nauticalRows[0]).ToArray()));
        Assert.Throws<InvalidOperationException>(()=>supplyShared.Next(sharedOpening,cyclePolicy.Cargo.CargoUnitCode,
            idleDeliveries,cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,nauticalTraversals:
                new[]{nauticalRows[0] with {Downstream=!nauticalRows[0].Downstream},nauticalRows[1]}));
        Assert.Throws<InvalidOperationException>(()=>supplyShared.Next(sharedOpening,cyclePolicy.Cargo.CargoUnitCode,
            idleDeliveries,cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,nauticalTraversals:nauticalRows.Take(1).ToArray()));
        Console.WriteLine($"GA_RIVER_NAVIGATION_HISTORY seed={seed} combined_cargo={bankCargo+receipt.CargoMicro} halves={nauticalRows.Length}");

        Console.WriteLine($"GA_RIVER_SUPPLY_RECEIPT seed={seed} goods={receipt.GoodsMicro} cargo={receipt.CargoMicro} resources={resources.Count} rate={receipt.RateHalfMicro}");
        // A commissioned improvement after procurement changes the
        // closing stock, not the already admitted last-leg price.
        var improvedScope=SupplyOpening(local,portQuote with {
            HypotheticalActivatedCapitalMicro=checked(2UL*construction)}).Scope;
        var improvedShared=new SuefAquaticResourceScope.Shared(
            new Dictionary<CivilizationId,SuefAquaticResourceScope>{{seller,improvedScope}});
        var improvedOpening=improvedShared.Freeze(
            new Dictionary<CivilizationId,SuefFrozenLandFreight>{{seller,marketLand}},10UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        var improvedRoute=Assert.IsType<SuefMilitaryAquaticSupplyRoute>(
            improvedOpening.Sellers[seller].Autonomy.FindMilitaryAquaticSupply(bank,destinationPosition));
        Assert.NotEqual(frozenRoute.DepartureHalfMicro,improvedRoute.DepartureHalfMicro);
        Assert.Throws<InvalidOperationException>(()=>improvedShared.Next(improvedOpening,cyclePolicy.Cargo.CargoUnitCode,
            idleDeliveries,cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,new[]{receipt}));
        var improvedClose=SuefEconomicClose.Evaluate(improvedOpening,market,cyclePolicy.Cargo,
            new Dictionary<CivilizationId,uint>{{seller,0U}},new[]{seller},1_000_000UL,
            cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,
            (opening,accounting)=>SuefMilitarySeaFreight.ReadShared(opening,market,accounting,provider,cyclePolicy,new[]{claim}),
            militarySupplyOpening:sharedOpening);
        Assert.Equal(receipt,Assert.Single(improvedClose.MilitarySeaFreight));
        var improvedBank=Assert.Single(improvedClose.NextAquaticHistory.Quotes,q=>q.Profile.Resource==bankResource);
        Assert.Equal(checked(2UL*construction),improvedBank.Profile.ActivatedCapitalMoneyMicro);
        Assert.Equal(receipt.CargoMicro,improvedBank.ObservedCargoMicro);

        // Even if no longer offered at close, the actual beginning-of-turn
        // bank service contributes once to history, without granting access.
        var absentScope=new SuefAquaticResourceScope(freight,Array.Empty<FoundationAquaticPortQuote>(),
            new[]{pair},logistics.Sensitivity,logistics.RiverReferenceFlow,logistics.RiverReferenceCargo,
            logistics.SeaLearningCargo,seller:seller);
        var absentShared=new SuefAquaticResourceScope.Shared(
            new Dictionary<CivilizationId,SuefAquaticResourceScope>{{seller,absentScope}});
        var absentOpening=absentShared.Freeze(
            new Dictionary<CivilizationId,SuefFrozenLandFreight>{{seller,marketLand}},10UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy);
        Assert.Null(absentOpening.Sellers[seller].Autonomy.FindMilitaryAquaticSupply(bank,destinationPosition));
        var absentHistory=absentShared.Next(absentOpening,cyclePolicy.Cargo.CargoUnitCode,idleDeliveries,
            cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,new[]{receipt},militarySupplyOpening:sharedOpening);
        var dormantBank=Assert.Single(absentHistory.Quotes,q=>q.Profile.Resource==bankResource);
        Assert.Equal(construction,dormantBank.Profile.ActivatedCapitalMoneyMicro);
        Assert.Equal(receipt.CargoMicro,dormantBank.ObservedCargoMicro);
        Assert.Equal(Assert.Single(close.NextAquaticHistory.Quotes,q=>q.Profile.Resource==bankResource),dormantBank);
        Assert.DoesNotContain(absentShared.ReadProfiles(),p=>p.Resource==bankResource);
        Assert.Equal(close.NextAquaticHistory.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary),
            absentHistory.Memory.OrderBy(p=>p.Key.Kind).ThenBy(p=>p.Key.Primary).ThenBy(p=>p.Key.Secondary));
        Console.WriteLine($"GA_RIVER_SUPPLY_RECONCILE seed={seed} frozen={receipt.RateHalfMicro} improved={improvedRoute.TotalHalfMicro} actual={improvedBank.ObservedCargoMicro} dormant={dormantBank.ObservedCargoMicro}");
        // Both opening captures restore one identical preceding checkpoint.
        // Reconciliation must not relax a prior a second time.
        var checkpoint=close.NextAquaticHistory.CaptureCheckpoint();
        var sameLand=new Dictionary<CivilizationId,SuefFrozenLandFreight>{{seller,marketLand}};
        var priorSupply= supplyShared.Freeze(sameLand,10UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,supplyShared.Restore(checkpoint));
        var priorClose=improvedShared.Freeze(sameLand,10UL,
            FoundationMaritimeAutonomyLaw.OriginCapabilityInRateAndAutonomy,improvedShared.Restore(checkpoint));
        var carriedRoute=Assert.IsType<SuefMilitaryAquaticSupplyRoute>(
            priorSupply.Sellers[seller].Autonomy.FindMilitaryAquaticSupply(bank,destinationPosition));
        var carriedReceipt=receipt with {AquaticRoute=carriedRoute,RateHalfMicro=carriedRoute.TotalHalfMicro,
            BurdenScaled=SuefMilitarySeaFreight.Burden(receipt.CargoMicro,carriedRoute.TotalHalfMicro)};
        var reconciled=improvedShared.Next(priorClose,cyclePolicy.Cargo.CargoUnitCode,idleDeliveries,
            cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,new[]{carriedReceipt},militarySupplyOpening:priorSupply);
        var expectedBank=Assert.Single(FoundationLogisticsResourceCongestionPreview.NextSparse(
            new[]{improvedBank.Profile},new[]{new FoundationLogisticsResourceLoad(bankResource,receipt.CargoMicro)},
            cyclePolicy.CongestionRelaxation,checkpoint.ReadSurcharges().Where(p=>p.Key==bankResource).ToDictionary(p=>p.Key,p=>p.Value)));
        Assert.Equal(expectedBank,Assert.Single(reconciled.Quotes,q=>q.Profile.Resource==bankResource));
        Assert.Throws<ArgumentException>(()=>improvedShared.Next(priorClose,cyclePolicy.Cargo.CargoUnitCode,idleDeliveries,
            cyclePolicy.CongestionRelaxation,cyclePolicy.LearningRelaxation,new[]{receipt},militarySupplyOpening:sharedOpening));




        const ulong seaClock=250_000UL;
        ulong load=checked(2UL*halves.Select(h=>freight.QuoteNauticalReach(h.Edge,
            logistics.RiverReferenceFlow,logistics.RiverReferenceCargo)!.ReferenceCargoMicro).Max());
        SuefNauticalLeg? Quote(SuefRevealedTerritorySnapshot known,FoundationAquaticLocation from,FoundationAquaticLocation to,
            ulong payload,IReadOnlyDictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>? pressure=null)
            =>admission.QuoteKnownNauticalLeg(known,from,to,payload,logistics.RiverReferenceFlow,
                logistics.RiverReferenceCargo,logistics.Sensitivity.RiverMicro,seaClock,pressure);
        Assert.Null(Quote(empty,pair.A,pair.B,load));
        Assert.Null(Quote(missing,pair.A,pair.B,load));
        Assert.Null(Quote(local,pair.A,pair.A,load));
        var firstLeg=Assert.IsType<SuefNauticalLeg>(Quote(local,pair.A,pair.B,1UL));
        var loadedLeg=Assert.IsType<SuefNauticalLeg>(Quote(local,pair.A,pair.B,load));
        var reverseLeg=Assert.IsType<SuefNauticalLeg>(Quote(local,pair.B,pair.A,load));
        var commercialLink=freight.QuoteWaterLink(pair.A,pair.B)!;
        Assert.Equal(commercialLink.AtoBHalfMicro,firstLeg.FreeHalfMicro);
        Assert.Equal(commercialLink.BtoAHalfMicro,reverseLeg.FreeHalfMicro);
        Assert.True(loadedLeg.DurationMicro>firstLeg.DurationMicro);
        Assert.True(loadedLeg.DurationMicro>1_000_000UL);
        ulong reference=checked(2UL*logistics.SeaRate);
        ulong ExpectedDuration(ulong work)
        {
            UInt128 numerator=(UInt128)seaClock*work;
            return checked((ulong)((numerator+reference-1UL)/reference));
        }
        Assert.Equal(ExpectedDuration(loadedLeg.EffectiveHalfMicro),loadedLeg.DurationMicro);
        foreach(var halfWork in loadedLeg.RiverHalves)
        {
            var reverseHalf=Assert.Single(reverseLeg.RiverHalves,h=>h.Profile.Resource==halfWork.Profile.Resource);
            Assert.Equal(halfWork.Profile,reverseHalf.Profile);
            Assert.NotEqual(halfWork.Downstream,reverseHalf.Downstream);
            Assert.Equal(halfWork.Profile,Assert.Single(shared.ReadProfiles(),p=>p.Resource==halfWork.Profile.Resource));
        }
        var selected=loadedLeg.RiverHalves[0];
        ulong surcharge=checked(4UL*selected.EffectiveHalfMicro);
        var history=new Dictionary<FoundationLogisticsResourceKey,(ulong Forward,ulong Reverse)>
        {{selected.Profile.Resource,selected.Downstream?(surcharge,0UL):(0UL,surcharge)}};
        var congestedLeg=Assert.IsType<SuefNauticalLeg>(Quote(local,pair.A,pair.B,load,history));
        var congestedHalf=Assert.Single(congestedLeg.RiverHalves,h=>h.Profile.Resource==selected.Profile.Resource);
        ulong freeSelected=selected.Downstream?selected.Profile.ForwardFreeHalfMicro:selected.Profile.ReverseFreeHalfMicro;
        Assert.Equal(checked(freeSelected+surcharge),congestedHalf.EffectiveHalfMicro);
        Assert.Equal(ExpectedDuration(checked(loadedLeg.EffectiveHalfMicro-selected.EffectiveHalfMicro+congestedHalf.EffectiveHalfMicro)),
            congestedLeg.DurationMicro);
        Assert.Equal(reverseLeg.DurationMicro,Quote(local,pair.B,pair.A,load,history)!.DurationMicro);
        Assert.Equal(required,local.KnownTiles.ToArray());
        // Schedule a real native reach quote, not an invented duration.
        // This is detached occupancy: no unit purchase, supply or turn
        // publication is implied by the maritime metadata fixture.
        var fromPosition=SuefMilitaryPosition.AtWater(topology.Parameters,loadedLeg.From);
        var toPosition=SuefMilitaryPosition.AtWater(topology.Parameters,loadedLeg.To);
        var ship=new MilitaryUnitRuntimeState(new MilitaryUnitId(1UL),seller,new StrategicCellId(1UL))
        {
            UnitType=2U,Family=SuefIndustrialFamily.Naval,AcquisitionMoneyMicro=1UL,
            Position=fromPosition,Embarkation=new SuefMilitaryEmbarkation(required[0],1000UL)
        };
        Assert.Null(ship.TacticalTile);
        Assert.Equal(required[0],ship.SupplyTile);
        Assert.True(SuefMilitaryPositionEncoding.RequiresQualifiedFormat(ship));
        var tileShip=new MilitaryUnitRuntimeState(new MilitaryUnitId(99UL),seller,new StrategicCellId(1UL))
        {
            UnitType=2U,Family=SuefIndustrialFamily.Naval,AcquisitionMoneyMicro=1UL,
            TacticalTile=required[0],Embarkation=new SuefMilitaryEmbarkation(required[0],1000UL)
        };
        Assert.False(SuefMilitaryPositionEncoding.RequiresQualifiedFormat(tileShip));
        var tileJourney=tileShip.WithVerifiedPendingPositionTravel(
            new SuefPendingPositionTravel(riverPosition,2_000_000UL,1_000_000UL));
        Assert.True(SuefMilitaryPositionEncoding.RequiresQualifiedFormat(tileJourney));
        Assert.True(provider.KnownMilitaryWaterJoin(local,fromPosition,toPosition));
        Assert.True(provider.KnownMilitaryWaterJoin(local,toPosition,fromPosition));
        Assert.False(provider.KnownMilitaryWaterJoin(empty,fromPosition,toPosition));
        Assert.False(provider.KnownMilitaryWaterJoin(missing,fromPosition,toPosition));
        Assert.False(provider.KnownMilitaryWaterJoin(local,fromPosition,fromPosition));
        Assert.True(provider.KnownMilitaryWaterJoin(local,fromPosition,fromPosition,allowSame:true));
        var footprint=SuefMilitaryDetection.Footprint(topology,fromPosition);
        Assert.Equal(2,footprint.Count);
        Assert.Equal(topology.Edges[I(pair.A.Ordinal)].IncidentCellIds.OrderBy(c=>c.Value),
            footprint.Select(t=>t.FineStrategicCellId).OrderBy(c=>c.Value));
        var observer=new CivilizationId(2UL);
        var contactIndex=footprint.Select(t=>(Tile:t,Unit:ship)).ToLookup(r=>r.Tile,r=>r.Unit);
        IReadOnlyList<PhysicalTacticalTileId> Footprint(SuefMilitaryPosition p)=>SuefMilitaryDetection.Footprint(topology,p);
        var noSonar=new HashSet<PhysicalTacticalTileId>();
        Assert.Empty(SuefMilitaryDetection.ReadPositions(observer,footprint.Take(1),noSonar,contactIndex,Footprint));
        var detected=Assert.Single(SuefMilitaryDetection.ReadPositions(observer,footprint,noSonar,contactIndex,Footprint));
        Assert.Equal(ship.Id,detected.Unit);
        Assert.Equal(fromPosition,detected.Position);
        Assert.Equal(SuefMilitaryDomain.SurfaceNaval,detected.Domain);
        Assert.Null(detected.Position.Tile);
        Assert.Empty(SuefMilitaryDetection.ReadPositions(seller,footprint,noSonar,contactIndex,Footprint));
        Assert.Equal(detected,Assert.Single(SuefMilitaryDetection.ReadPositions(observer,footprint.Reverse(),noSonar,contactIndex,Footprint)));
        var figure=SuefMilitaryFigures.Own(ship);
        Assert.Equal(fromPosition,figure.Position);
        Assert.Equal(fromPosition.River,figure.River);
        Assert.Null(figure.TilePosition);
        var visibleRivers=new HashSet<PhysicalTacticalEdgeId>{fromPosition.River!.Value};
        var visibleBanks=footprint.ToHashSet();
        Assert.Empty(SuefMilitaryFigures.Project(seller,new[]{figure},Array.Empty<SuefDetectedMilitaryUnit>(),visibleBanks));
        Assert.Equal(figure,Assert.Single(SuefMilitaryFigures.Project(seller,new[]{figure},
            Array.Empty<SuefDetectedMilitaryUnit>(),visibleBanks,visibleRivers)));
        var foreignFigure=Assert.Single(SuefMilitaryFigures.Project(observer,Array.Empty<SuefMapMilitaryUnit>(),
            new[]{detected},visibleBanks,visibleRivers));
        Assert.Equal(fromPosition,foreignFigure.Position);
        Assert.Equal(SuefMilitaryFigureKind.Naval,foreignFigure.Kind);
        Assert.Null(foreignFigure.OwnType);Assert.Null(foreignFigure.OwnIntegrityMicro);
        Assert.Empty(SuefMilitaryFigures.Project(observer,new[]{figure},new[]{detected},visibleBanks,
            new HashSet<PhysicalTacticalEdgeId>()));
        Console.WriteLine($"GA_RIVER_MAP seed={seed} edge={foreignFigure.River!.Value.FineStrategicEdgeId.Value} bank_alias=false");

        Console.WriteLine($"GA_RIVER_DETECTION seed={seed} banks={footprint.Count} contact={detected.Position.River!.Value.FineStrategicEdgeId.Value} known_join=true");

        // Native local air range includes the actual endpoint incidence,
        // never an invented unit position in a bank tile.
        var airReachEdge=topology.Edges[I(pair.A.Ordinal)];
        var airCells=airReachEdge.IncidentCellIds.Concat(airReachEdge.IncidentVertexIds
            .SelectMany(v=>topology.Vertices[I(v.Value)].IncidentCellIds)).Distinct().ToHashSet();
        var farCell=topology.Cells.First(c=>!airCells.Contains(c.Id)).Id;
        var farAir=new PhysicalTacticalTileId(topology.Parameters,farCell);
        var withFar=local.WithAdditionalKnownTiles(new[]{farAir});
        foreach(var cell in airCells)
        {
            var airTile=new PhysicalTacticalTileId(topology.Parameters,cell);
            Assert.True(provider.KnownMilitaryAirRiverRange(local,airTile,fromPosition.River!.Value));
            Assert.False(provider.KnownMilitaryAirRiverRange(empty,airTile,fromPosition.River!.Value));
        }
        var incompleteAir=empty.WithAdditionalKnownTiles(footprint.Take(1));
        Assert.False(provider.KnownMilitaryAirRiverRange(incompleteAir,footprint[0],fromPosition.River!.Value));
        Assert.False(provider.KnownMilitaryAirRiverRange(withFar,farAir,fromPosition.River!.Value));
        Assert.False(provider.KnownMilitaryAirRiverRange(local,footprint[0],
            new PhysicalTacticalEdgeId(new GoldbergParameters(3,0),fromPosition.River!.Value.FineStrategicEdgeId)));
        var nonRiverKnown=local.WithAdditionalKnownTiles(witnessEdge.IncidentCellIds.Concat(witnessEdge.IncidentVertexIds
            .SelectMany(v=>topology.Vertices[I(v.Value)].IncidentCellIds))
            .Distinct().Select(c=>new PhysicalTacticalTileId(topology.Parameters,c)));
        Assert.False(provider.KnownMilitaryAirRiverRange(nonRiverKnown,new PhysicalTacticalTileId(topology.Parameters,a),id));
        Console.WriteLine($"GA_AIR_RIVER_RANGE seed={seed} incident_cells={airCells.Count} remote_rejected=true");

        var occupant=new SuefPositionedMilitaryUnit(ship,fromPosition);
        var order=new SuefPositionedMilitaryMove(seller,ship.Id,fromPosition,toPosition);
        var leg=new SuefTimedPositionLeg(order,loadedLeg.DurationMicro);
        var opening=new[]{occupant};
        Assert.Throws<InvalidOperationException>(()=>SuefTemporalGroundMovement.ResolvePositions(opening,new[]{leg},1,
            BaselineDiplomacyRuntimeState.Empty,fixedDomains:true));
        var travel=SuefTemporalGroundMovement.ResolvePositions(opening,new[]{leg},1,
            BaselineDiplomacyRuntimeState.Empty,fixedDomains:true,carryNautical:true);
        Assert.Empty(travel.Arrivals);
        ulong remaining=loadedLeg.DurationMicro-1_000_000UL;
        int elapsedTurns=1;
        while(remaining>0)
        {
            var pending=Assert.Single(travel.Pending).Value;
            Assert.Equal(toPosition,pending.Target);
            Assert.Equal(loadedLeg.DurationMicro,pending.OriginalDurationMicro);
            Assert.Equal(remaining,pending.RemainingMicro);
            ship=ship.WithVerifiedPendingPositionTravel(pending);
            Assert.Equal(fromPosition,ship.Position!.Value);
            Assert.Null(ship.TacticalTile);
            Assert.Equal(pending,ship.PendingPositionTravel);
            var damaged=ship.WithVerifiedIntegrity(500_000UL,System.Numerics.BigInteger.Zero);
            Assert.True(MilitaryUnitRuntimeState.MatchesVerifiedLoss(ship,damaged));
            Assert.Equal(fromPosition,damaged.Position!.Value);
            Assert.Equal(pending,damaged.PendingPositionTravel);
            var destroyed=ship.WithVerifiedIntegrity(0UL,System.Numerics.BigInteger.Zero);
            Assert.Equal(fromPosition,destroyed.Position!.Value);
            Assert.Null(destroyed.PendingPositionTravel);
            opening=new[]{new SuefPositionedMilitaryUnit(ship,ship.Position!.Value)};
            travel=SuefTemporalGroundMovement.ResolvePositions(opening,new[]{leg with {DurationMicro=remaining}},1,
                BaselineDiplomacyRuntimeState.Empty,fixedDomains:true,carryNautical:true,
                carried:new Dictionary<MilitaryUnitId,SuefPendingPositionTravel>{{ship.Id,ship.PendingPositionTravel!}});
            if(remaining<=1_000_000UL)
            {
                var batch=Assert.Single(travel.Arrivals);
                Assert.Equal(remaining,batch.AtMicro);
                Assert.Equal(order,Assert.Single(batch.Legs).Order);
                Assert.Empty(travel.Pending);
                var arrived=ship.WithVerifiedPhysicalPosition(toPosition,ship.StrategicCellId,ship.Embarkation);
                Assert.Equal(toPosition,arrived.Position!.Value);
                Assert.Null(arrived.TacticalTile);
                Assert.Null(arrived.PendingPositionTravel);
                Assert.Equal(ship.Embarkation,arrived.Embarkation);
                Assert.True(MilitaryUnitRuntimeState.MatchesVerifiedRelocation(ship,arrived));
                break;
            }
            Assert.Empty(travel.Arrivals);
            remaining-=1_000_000UL;
            elapsedTurns++;
        }
        Assert.Empty(travel.Contacts);
        Console.WriteLine($"GA_NAUTICAL_CLOCK seed={seed} duration={loadedLeg.DurationMicro} carried_turns={elapsedTurns} arrival_tick={remaining}");
        Console.WriteLine($"GA_NAUTICAL_LEG seed={seed} light_time={firstLeg.DurationMicro} loaded_time={loadedLeg.DurationMicro} reverse_time={reverseLeg.DurationMicro} congested_time={congestedLeg.DurationMicro}");
        Console.WriteLine($"GA_NAUTICAL_REACH seed={seed} flow={nautical.FlowRaw} capacity={nautical.ReferenceCargoMicro} light_down={light.DownstreamUnitCostMicro} heavy_down={heavy.DownstreamUnitCostMicro} heavy_up={heavy.UpstreamUnitCostMicro}");
        Console.WriteLine(FormattableString.Invariant($"GA_RIVERCANON seed={seed} physical_positive={old.GameplayRivers.Count} canonical={surface.GameplayRivers.Count} excluded={noncanonical.Length} hydro_sites={geography.NaturalEnergy.Rivers.Count} runoff={source.TotalLiquidRunoffRaw}"));
    }
}
