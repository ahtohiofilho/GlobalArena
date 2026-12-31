using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryNativeCombatTests
{
    [Theory]
    [InlineData(false,false,false,false,false)]
    [InlineData(true,false,false,false,false)]
    [InlineData(true,true,false,false,false)]
    [InlineData(false,false,true,false,false)]
    [InlineData(true,true,true,true,false)]
    [InlineData(true,true,true,true,true)]
    public void TwoOwnersFundAcquireDeclareAndFightThroughVerifiedNativeTurns(bool victoryScenario,bool unified,bool physicalMovement,bool sharedVictory,bool mandatoryRing)
    {
        var template=physicalMovement?SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,2,
            continuousGeography:true,geographyComparison:sharedVictory?SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief,
            differentiatedCargo:sharedVictory):
            SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,2);
        config=config with {Rules=config.Rules with {
            Logistics=physicalMovement?template.Rules.Logistics:config.Rules.Logistics,
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL,
            Growth=mandatoryRing?new SuefPurchasedGrowthPricePolicy(1UL):config.Rules.Growth}};
        var game=config.Start();var rules=config.Rules;
        var owners=config.Roster.Civilizations.OrderBy(o=>o.Value).ToArray();
        var a=game.Session.Current.Workers.Workers.First(w=>w.Owner==owners[0]);
        var origin=a.TacticalTileId!.Value;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        // Deliberate native test scenario: neighboring founders, not a new
        // production spawn rule. Choose a revealed viable land neighbor.
        var candidate=game.Session.KnownGroundCrossings(a.Owner)
            .Where(c=>c.A==origin || c.B==origin)
            .Select(c=>c.A==origin?c.B:c.A)
            .SelectMany(t=>Enumerable.Range(3,6).Select(i=>(Node:t,Item:new CommodityId((uint)i))))
            .Where(x=>primary.Quote(x.Node,PhysicalWorkerOccupation.Agriculture,x.Item).WholeTurnOutput>0UL)
            .OrderByDescending(x=>primary.Quote(x.Node,PhysicalWorkerOccupation.Agriculture,x.Item).WholeTurnOutput)
            .ThenBy(x=>x.Node.FineStrategicCellId.Value).ThenBy(x=>x.Item.Value).First();
        var target=candidate.Node;
        var province=game.Geography.Boards.OrderBy(b=>b.Key.Value).First(b=>b.Value.Contains(target.FineStrategicCellId)).Key;
        PhysicalWorkerRuntimeRecord Worker(ulong id,CivilizationId owner,StrategicCellId region,PhysicalTacticalTileId tile,CommodityId item)
            =>new(new PhysicalWorkerId(id),owner,region,item,primary.Quote(tile,PhysicalWorkerOccupation.Agriculture,item).WholeTurnOutput,
                PhysicalWorkerActivity.Producing,a.DemandMultiplierMicro,tile,
                PhysicalWorkerOccupation.Agriculture,tile);
        var workers=new[]{Worker(1,owners[0],a.CellId,origin,a.Commodity),Worker(2,owners[0],a.CellId,origin,a.Commodity),
            Worker(3,owners[1],province,target,candidate.Item),Worker(4,owners[1],province,target,candidate.Item)};
        var openingDiplomacy=mandatoryRing?BaselineDiplomacyRuntimeState.CreateMandatoryWarRing(owners):null;
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,new PhysicalWorkerRuntimeState(workers,true,true),rules.Nutrition,openingDiplomacy);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),6_000_000UL,origin.FineGoldbergParameters);
        var energy=new SuefElectricalPolicy(origin.FineGoldbergParameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var maintenance=new SuefIndustrialMaintenancePolicy(SuefIndustrialFamilies.Military.Select(f=>
            new SuefIndustrialMaintenanceCoefficient(f,new CommodityId(1U),1_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(Array.Empty<SuefIndustrialBenefit>(),new SuefCapitalDegradationResponse.Inertia(1UL,1000UL),maintenanceOnly:true);
        var combat=new SuefMilitaryCombatPolicy(victoryScenario?1_000_000U:250_000U,Array.Empty<SuefMilitaryHostilePair>(),useRuntimeDiplomacy:true,infrastructureDamageMicro:500_000U);
        var environment=new SuefMilitaryEnvironmentPolicy(physicalMovement?Array.Empty<SuefTerrainProtection>():new[]{new SuefTerrainProtection(
            game.Geography.Surface.TerrainAt(target.FineStrategicCellId),1_500_000U)},1000UL,victoryScenario && !unified?500_000U:0U,continuousGroundCapital:!victoryScenario || unified,physicalGroundEffort:physicalMovement,physicalCover:physicalMovement);
        var military=new SuefMilitaryUnitPolicy(new[]{new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,1UL,
            // Synthetic fixture: designate its existing crop input as an operational
            // input to exercise receipt provenance without changing market amounts.
            new[]{new SuefMilitaryUnitNeed(a.Commodity,500_000UL){CausalUse=SuefMilitaryNeedUse.OperationalInput}},
             new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,10U,10U,1U,sharedVictory?1000U:10U))},new SuefCapitalDegradationResponse.Inertia(1UL,10UL),groundEffortUnitsPerTurn:1U,combat:combat,groundCapacity:unified?WarfareRuntimeState.UnboundedFriendlyCapacity:3,simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,environment:environment,advanceAfterVictory:true,detection:new SuefMilitaryDetectionPolicy(Array.Empty<uint>()),militaryExploration:victoryScenario,multiStepGround:!victoryScenario || unified,temporalGroundContacts:!victoryScenario || unified,unifiedTemporalMovement:unified,singleCombatTarget:unified,persistentConquest:unified,captureWorkers:unified,captureIndustry:unified,captureProductive:unified,captureGenerators:unified,captureEdges:unified,territorialTitles:unified,hostileBorderAccess:unified,sharedIndustrialThroughput:unified);
        SuefBoundNaturalLogistics Provider(SuefMilitaryUnitPolicy policy)=>new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:primary,purchasedGrowth:rules.Growth,inventoryDemand:rules.InventoryDemand,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,capitalLossPreviewPolicy:loss,
            settleExperimentalMaintenance:true,territorialProduction:territorial,electrical:energy,industrialWorkMoneyMicro:unified?8UL:2UL,
            industrialMaintenance:maintenance,industrialEffects:effects,militaryUnits:policy);
        var provider=Provider(military);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var moves=Array.Empty<SuefFounderStep>();
        var first=session.Advance(moves);
        if(unified)
        {
            Assert.Equal(owners[0],Assert.Single(first.State.Warfare.ConquestTitles,t=>t.Tile==origin).Owner);
            Assert.Equal(owners[1],Assert.Single(first.State.Warfare.ConquestTitles,t=>t.Tile==target).Owner);
            Assert.Equal(2,first.State.Warfare.ConquestTitles.Count);
        }
        var commissioned=session.Advance(moves,industrialFunding:new[]{
            new SuefIndustrialFundingOrder(owners[0],origin,SuefIndustrialFamily.Infantry,unified?8UL:2UL),
            new SuefIndustrialFundingOrder(owners[1],target,SuefIndustrialFamily.Infantry,unified?8UL:2UL)},
            industrialWork:new[]{new SuefIndustrialWorkOrder(workers[1].Id,1UL),new SuefIndustrialWorkOrder(workers[3].Id,2UL)});
        Assert.Equal(2,commissioned.State.Treasury.SuefIndustrialProjects.Count);
        Assert.All(commissioned.State.Treasury.SuefIndustrialProjects,p=>Assert.True(p.Activated));
        var acquired=session.Advance(moves,militaryPurchases:new[]{
            new SuefMilitaryPurchaseOrder(owners[0],origin,a.CellId,1U),
            new SuefMilitaryPurchaseOrder(owners[1],target,province,1U)});
        var units=acquired.State.Warfare.Units.OrderBy(u=>u.Owner.Value).ToArray();
        Assert.Equal(2,units.Length);
        foreach(var unit in units)
        {
            var readiness=acquired.ReadMilitaryOperatingReceipts(unit.Owner,unit.Id)!;
            Assert.False(readiness.HadOpeningClaim);
            Assert.Equal(0UL,Assert.Single(readiness.Inputs).Limit(1_000_000UL));
            Assert.Null(acquired.ReadMilitaryOperatingReceipts(units.Single(u=>u.Owner!=unit.Owner).Owner,unit.Id));
        }
        if(mandatoryRing)
        {
            var player=new SuefPlayerSession(session,config.Human,config.Ai);
            var snapshot=player.Snapshot();
            var seed=game.Geography.PhysicalIdentity.Seed;
            var own=units.Single(u=>u.Owner==config.Human);
            Assert.Equal(SuefPersonalNameAssignment.Commander(seed,own.Id,own.Owner).DisplayName,
                Assert.Single(snapshot.OwnMilitaryFigures).OwnCommanderName);
            Assert.All(snapshot.Workers,w=>Assert.Equal(SuefPersonalNameAssignment.Worker(seed,
                acquired.State.SuefExploration!.Observations.Single(o=>o.Worker==w.Worker)).DisplayName,w.DisplayName));
            var map=player.Map(1);
            Assert.All(map.MilitaryUnits.Where(u=>u.Owner!=config.Human),u=>Assert.Null(u.OwnCommanderName));
            Assert.Equal(Assert.Single(snapshot.OwnMilitaryFigures).OwnCommanderName,
                Assert.Single(map.MilitaryUnits,u=>u.Unit==own.Id).OwnCommanderName);
        }
        Assert.All(units,u=>{Assert.Equal(SuefMilitaryDomain.Land,military.ProfileFor(u)!.Domain);Assert.Equal(sharedVictory?1000U:10U,military.GroundSpeedFor(u));});
        if(sharedVictory)
        {
            Assert.True(provider.Policy.RiverLoadCongestion);
            if(mandatoryRing)
            {
                Assert.True(acquired.State.Diplomacy.IsMandatoryWar(owners[0],owners[1]));
                var withoutDefenderWorkers=new PhysicalWorkerRuntimeState(acquired.State.Workers.Workers.Where(w=>w.Owner!=owners[1]),true,true);
                Assert.Same(acquired.State.Diplomacy,WorldState.DeriveVerifiedSurvivorDiplomacy(
                    acquired.State.Diplomacy,withoutDefenderWorkers,acquired.State.Warfare));
                Assert.Equal(BaselineDiplomacyRelationKind.Enemy,acquired.State.Diplomacy.GetRelation(owners[0],owners[1]));
                Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryHostility:new[]{new SuefMilitaryHostilityOrder(owners[0],owners[1])}));
                Assert.Equal(acquired.Hash,new CanonicalWorldStateHasher().Compute(session.Current));
                session.Advance(moves);
            }
            else session.Advance(moves,militaryHostility:new[]{new SuefMilitaryHostilityOrder(owners[0],owners[1])});
            var purchase=new SuefMilitaryPurchaseOrder(owners[0],origin,a.CellId,1U);
            var assembled=session.Advance(moves,militaryPurchases:Enumerable.Repeat(purchase,4));
            var attackers=assembled.State.Warfare.Units.Where(u=>u.Owner==owners[0]&&u.IsActiveSuefUnit).ToArray();
            Assert.Equal(5,attackers.Length);
            var victoryEdge=session.KnownGroundCrossings(owners[0]).Single(c=>
                (c.A==origin&&c.B==target)||(c.A==target&&c.B==origin)).Edge;
            var resource=new FoundationLogisticsResourceKey(FoundationLogisticsResourceKind.GroundCrossing,victoryEdge.FineStrategicEdgeId.Value);
            var orders=attackers.Select(u=>new SuefMilitaryMoveOrder(u.Owner,u.Id,origin,target)).ToArray();
            using var sharedVictoryArchive=new MemoryStream();SuefEconomicReplayArchive.Write(sharedVictoryArchive,session);sharedVictoryArchive.Position=0;
            var replay=SuefEconomicReplayArchive.Read(sharedVictoryArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var close=session.Advance(moves,militaryMoves:orders);
            Assert.Equal(0UL,close.State.Warfare.Units.Single(u=>u.Id==units[1].Id).IntegrityMicro);
            Assert.Empty(close.Witness.MilitaryGroundTraversals);
            Assert.NotEmpty(close.PostCombatGroundTraversals);
            var arrived=close.State.Warfare.Units.Where(u=>u.Owner==owners[0]&&u.IsActiveSuefUnit&&u.TacticalTile==target).ToArray();
            Assert.Equal(arrived.Select(u=>u.Id.Value).OrderBy(id=>id),close.PostCombatGroundTraversals.Select(t=>t.Unit.Value));
            Assert.All(close.PostCombatGroundTraversals,t=>{Assert.Equal(victoryEdge,t.Edge);Assert.Equal(owners[0],t.Owner);});
            ulong militaryCargo=close.PostCombatGroundTraversals.Aggregate(0UL,(sum,t)=>checked(sum+t.CargoMicro));
            ulong civilian=close.Economic.Result.Market.RouteAudits.SelectMany(a=>a.Deliveries).Aggregate(0UL,(sum,d)=>
                checked(sum+d.CargoMicro*(ulong)d.Steps.Count(s=>s.Kind==FoundationMixedFreightLinkKind.Ground&&s.GroundEdge==victoryEdge.FineStrategicEdgeId)));
            var quote=Assert.Single(close.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource);
            Assert.Equal(civilian+militaryCargo,quote.ObservedCargoMicro);
            var previous=assembled.Economic.Result.NextAquaticHistory.Quotes.SingleOrDefault(q=>q.Profile.Resource==resource);
            var expectedSharedQuote=Assert.Single(FoundationLogisticsResourceCongestionPreview.Next(new[]{quote.Profile},
                new[]{new FoundationLogisticsResourceLoad(resource,civilian+militaryCargo)},rules.Cycle.CongestionRelaxation,
                new[]{FoundationLogisticsResourceCongestionPreview.RebaseOpening(quote.Profile,previous)}));
            Assert.Equal(expectedSharedQuote,quote);
            var key=FoundationUniversalUseConsolidationPreview.Finite(resource);
            uint residual=FoundationGroundUseConsolidationPreview.NextResidualShare(
                assembled.Economic.History.ReadResiduals().GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale),
                civilian+militaryCargo,quote.Profile.NaturalReferenceCargoMicro,rules.Cycle.LearningRelaxation);
            Assert.Equal(residual,close.Economic.History.ReadResiduals().GetValueOrDefault(key,FoundationGroundUseConsolidationPreview.ShareScale));
            if(mandatoryRing)Assert.True(replay.Current.Diplomacy.IsMandatoryWar(owners[0],owners[1]));
            var repeated=replay.Advance(moves,militaryMoves:orders.Reverse().ToArray());
            Assert.Equal(close.Hash,repeated.Hash);
            if(mandatoryRing)
            {
                Assert.DoesNotContain(close.State.Workers.Workers,w=>w.Owner==owners[1]);
                Assert.Equal(new[]{owners[0]},close.State.Diplomacy.ActiveWarRing.ToArray());
                Assert.Equal(new[]{owners[1]},close.State.Diplomacy.EliminatedCivilizations.ToArray());
                Assert.Empty(close.State.Diplomacy.Relations);
                Assert.Equal(2,close.State.Civilizations.Civilizations.Count);
                Assert.Equal(CanonicalWorldStateHasher.MandatoryWarSuccessionFormatVersion,close.Hash.FormatVersion);
                Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryPurchases:new[]{
                    new SuefMilitaryPurchaseOrder(owners[1],target,province,1U)}));
                Assert.Equal(close.Hash,new CanonicalWorldStateHasher().Compute(session.Current));
                using var eliminatedArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(eliminatedArchive,session);
                eliminatedArchive.Position=0;
                var loaded=SuefEconomicReplayArchive.Read(eliminatedArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                Assert.Equal(close.Hash,new CanonicalWorldStateHasher().Compute(loaded.Current));
                Assert.Equal(close.State.Diplomacy.EliminatedCivilizations.ToArray(),loaded.Current.Diplomacy.EliminatedCivilizations.ToArray());
            }
            Assert.Equal(close.PostCombatGroundTraversals.ToArray(),repeated.PostCombatGroundTraversals.ToArray());
            Assert.Equal(quote,Assert.Single(repeated.Economic.Result.NextAquaticHistory.Quotes,q=>q.Profile.Resource==resource));
            Assert.Equal(session.Advance(moves).Hash,replay.Advance(moves).Hash);
            if(mandatoryRing)
            {
                // Real native paid births after verified capture, including
                // the actual lottery parent, not a hypothetical birth branch.
                var before=session.Current;
                ulong seed=game.Geography.PhysicalIdentity.Seed;
                var origins=before.SuefExploration!.Observations.ToDictionary(o=>o.Worker);
                Assert.Contains(origins.Values,o=>o.Owner==owners[0]&&o.LinguisticOriginOwner==owners[1]);
                var growth=new[]{new SuefGrowthPurchaseOrder(owners[0],12UL)};
                var born=session.Advance(moves,growthOrders:growth);
                var bornAgain=replay.Advance(moves,growthOrders:growth);
                Assert.Equal(born.Hash,bornAgain.Hash);
                var reservation=Assert.Single(born.Witness.GrowthReservations);
                Assert.Equal(12,reservation.Parents.Count);
                var children=born.State.SuefExploration!.Observations.Where(o=>!origins.ContainsKey(o.Worker))
                    .OrderBy(o=>o.Worker.Value).ToArray();
                Assert.Equal(reservation.Parents.Count,children.Length);
                int inherited=0;
                for(int i=0;i<children.Length;i++)
                {
                    var child=children[i];
                    var parent=origins[reservation.Parents[i].Worker];
                    Assert.Equal(owners[0],child.Owner);
                    Assert.Equal(owners[0],child.AcquisitionOwner);
                    Assert.Equal(parent.LinguisticOriginOwner,child.LinguisticOriginOwner);
                    Assert.Equal(SuefPersonalNameAssignment.Worker(seed,parent).Matrix,
                        SuefPersonalNameAssignment.Worker(seed,child).Matrix);
                    if(parent.LinguisticOriginOwner==owners[1])inherited++;
                }
                Assert.True(inherited>0,"Fixture must exercise a captured parent's actual funded birth.");
                Assert.Equal(CanonicalWorldStateHasher.SuefInheritedLinguisticOriginFormatVersion,born.Hash.FormatVersion);
                Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(4095UL),
                    born.State.Treasury.Get(owners[0]).TotalDemographicPurchaseDebitsScaled-
                    before.Treasury.Get(owners[0]).TotalDemographicPurchaseDebitsScaled);
                using var lineageArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(lineageArchive,session);lineageArchive.Position=0;
                var restoredLineage=SuefEconomicReplayArchive.Read(lineageArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                Assert.Equal(born.Hash,new CanonicalWorldStateHasher().Compute(restoredLineage.Current));
                Assert.Equal(born.State.SuefExploration!.Observations.Select(o=>SuefPersonalNameAssignment.Worker(seed,o)).ToArray(),
                    restoredLineage.Current.SuefExploration!.Observations.Select(o=>SuefPersonalNameAssignment.Worker(seed,o)).ToArray());
                Console.WriteLine($"GA_NATIVE_CAPTURE_LINEAGE births={children.Length} inherited={inherited} paid=true replay=true");
            }
            Console.WriteLine($"GA_SHARED_GROUND_ADVANCE arrivals={arrived.Length} cargo={militaryCargo} commercial={civilian} surcharge={quote.ForwardNextSurchargeHalfMicro}");
            return;
        }
        if(physicalMovement)
        {
            // Independent native battle branch; compare the identical quiet
            // close against physical cover and verify archive replay.
            using(var coverArchive=new MemoryStream())
            {
                SuefEconomicReplayArchive.Write(coverArchive,session);coverArchive.Position=0;
                var coverBattle=SuefEconomicReplayArchive.Read(coverArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var coverDeclaration=new SuefMilitaryHostilityOrder(owners[0],owners[1]);
                var coverOpening=coverBattle.Advance(moves,militaryHostility:new[]{coverDeclaration});
                using var coverDeclaredArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(coverDeclaredArchive,coverBattle);coverDeclaredArchive.Position=0;
                var coverQuiet=SuefEconomicReplayArchive.Read(coverDeclaredArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                coverDeclaredArchive.Position=0;
                var coverReplay=SuefEconomicReplayArchive.Read(coverDeclaredArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var coverOrder=new SuefMilitaryEngagementOrder(owners[0],units[0].Id,units[1].Id);
                var coverReference=coverQuiet.Advance(moves);
                var coverResult=coverBattle.Advance(moves,militaryEngagements:new[]{coverOrder});
                Assert.Single(coverResult.Witness.MilitaryRetaliations);
                var coverExpected=SuefSimultaneousCombat.Resolve(coverReference.State.Warfare.Units,
                    coverOpening.State.Warfare.Units,new[]{coverOrder},Array.Empty<SuefMilitaryMovementContact>(),
                    Array.Empty<MilitaryUnitId>(),military,coverResult.Witness.MilitaryRetaliations,
                    physicalCoverAt:tile=>environment.Cover(game.Geography.Surface,tile));
                foreach(var coverUnit in coverResult.State.Warfare.Units)
                {
                    Assert.Equal(coverExpected.Single(u=>u.Id==coverUnit.Id).IntegrityMicro,coverUnit.IntegrityMicro);
                    Assert.True(coverUnit.IntegrityMicro<coverReference.State.Warfare.Units.Single(u=>u.Id==coverUnit.Id).IntegrityMicro);
                }
                Assert.Equal(coverResult.Hash,coverReplay.Advance(moves,militaryEngagements:new[]{coverOrder}).Hash);
            }
            var unit=units.First(u=>session.KnownGroundCrossings(u.Owner).Any(c=>
                (c.A==u.TacticalTile||c.B==u.TacticalTile)&&!units.Any(other=>other.TacticalTile==(c.A==u.TacticalTile?c.B:c.A))));
            var at=unit.TacticalTile!.Value;
            var crossing=session.KnownGroundCrossings(unit.Owner).First(c=>
                (c.A==at||c.B==at)&&!units.Any(other=>other.TacticalTile==(c.A==at?c.B:c.A)));
            var next=crossing.A==at?crossing.B:crossing.A;
            ulong effort=provider.MilitaryPhysicalEffortMicro(crossing.Edge);
            ulong duration=environment.PhysicalDurationMicro(effort,military.GroundSpeedFor(unit),0UL);
            Assert.InRange(duration,1UL,499_999UL);
            using var physicalArchive=new MemoryStream();SuefEconomicReplayArchive.Write(physicalArchive,session);physicalArchive.Position=0;
            var replay=SuefEconomicReplayArchive.Read(physicalArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var move=new SuefMilitaryMoveOrder(unit.Owner,unit.Id,at,next);
            var moved=session.Advance(moves,militaryMoves:new[]{move});
            Assert.Equal(next,moved.State.Warfare.Units.Single(u=>u.Id==unit.Id).TacticalTile!.Value);
            var demand=moved.Witness.MilitaryDemand.Where(d=>d.Unit==unit.Id).ToArray();
            ulong departure=(500_000UL*duration)/1_000_000UL;
            Assert.Equal(departure,demand.Where(d=>d.Node==at).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
            Assert.Equal(500_000UL-departure,demand.Where(d=>d.Node==next).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
            Assert.Equal(moved.Hash,replay.Advance(moves,militaryMoves:new[]{move}).Hash);
            var back=move with {Origin=next,Target=at};
            var circuit=session.Advance(moves,militaryMoves:new[]{back,move});
            Assert.Equal(next,circuit.State.Warfare.Units.Single(u=>u.Id==unit.Id).TacticalTile!.Value);
            var cycleDemand=circuit.Witness.MilitaryDemand.Where(d=>d.Unit==unit.Id).ToArray();
            Assert.Equal((500_000UL*2*duration)/1_000_000UL-departure,
                cycleDemand.Where(d=>d.Node==at).Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
            Assert.Equal(500_000UL,cycleDemand.Aggregate(0UL,(sum,d)=>sum+d.DemandMicro));
            Assert.Equal(circuit.Hash,replay.Advance(moves,militaryMoves:new[]{back,move}).Hash);
            return;
        }
        // Independent native branch exercises formation purchase, movement,
        // fiscal identity, control and replay without altering combat fixture.
        if(!victoryScenario)
        using(var formationArchive=new MemoryStream())
        {
            SuefEconomicReplayArchive.Write(formationArchive,session);formationArchive.Position=0;
            var formation=SuefEconomicReplayArchive.Read(formationArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var purchase=new SuefMilitaryPurchaseOrder(owners[0],origin,a.CellId,1U);
            var full=formation.Advance(moves,militaryPurchases:new[]{purchase,purchase});
            var members=full.State.Warfare.Units.Where(u=>u.Owner==owners[0] && u.IsActiveSuefUnit).OrderBy(u=>u.Id.Value).ToArray();
            Assert.Equal(3,members.Length);
            Assert.All(members,u=>Assert.Equal(origin,u.TacticalTile!.Value));
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2UL),
                full.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled-acquired.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled);
            var control=Assert.Single(SuefMilitaryTerritorialControl.Read(full.State),c=>c.Tile==origin);
            Assert.Equal(members.Select(u=>u.Id).ToArray(),control.GarrisonIds.ToArray());
            Assert.Throws<InvalidOperationException>(()=>formation.Advance(moves,militaryPurchases:new[]{purchase}));
            Assert.Same(full.State,formation.Current);
            var neighbor=formation.KnownGroundCrossings(owners[0]).Where(c=>c.A==origin || c.B==origin)
                .Select(c=>c.A==origin?c.B:c.A).Where(t=>t!=target).OrderBy(t=>t.FineStrategicCellId.Value).First();
            var orders=members.Take(2).Select(u=>new SuefMilitaryMoveOrder(owners[0],u.Id,origin,neighbor)).ToArray();
            var advanced=formation.Advance(moves,militaryMoves:orders);
            Assert.Equal(2,advanced.State.Warfare.Units.Count(u=>u.IsActiveSuefUnit && u.TacticalTile==neighbor));
            Assert.Single(advanced.State.Warfare.Units,u=>u.IsActiveSuefUnit && u.TacticalTile==origin);
            Assert.Equal(2,Assert.Single(SuefMilitaryTerritorialControl.Read(advanced.State),c=>c.Tile==neighbor).GarrisonIds.Count);
            foreach(var member in members)
                Assert.Equal(500_000UL,advanced.Witness.MilitaryDemand.Where(d=>d.Unit==member.Id)
                    .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
            Assert.Equal(full.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled,
                advanced.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled);
            using var movedArchive=new MemoryStream();SuefEconomicReplayArchive.Write(movedArchive,formation);movedArchive.Position=0;
            var singleSlot=new SuefMilitaryUnitPolicy(military.Definitions,military.LossInertia,military.GroundEffortUnitsPerTurn,combat,simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,environment:environment,advanceAfterVictory:true);
            Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(movedArchive,game.Geography,rules.Time,Provider(singleSlot),rules.Settlement,rules.Cycle));
            movedArchive.Position=0;
            var replayFormation=SuefEconomicReplayArchive.Read(movedArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(advanced.Hash,replayFormation.LatestAccepted!.Hash);
            var join=new SuefMilitaryMoveOrder(owners[0],members[2].Id,origin,neighbor);
            Assert.Equal(formation.Advance(moves,militaryMoves:new[]{join}).Hash,
                replayFormation.Advance(moves,militaryMoves:new[]{join}).Hash);
            Assert.Equal(3,Assert.Single(SuefMilitaryTerritorialControl.Read(formation.Current),c=>c.Tile==neighbor).GarrisonIds.Count);
            var start=formation.Current;
            var outbound=new SuefMilitaryMoveOrder(owners[0],members[0].Id,neighbor,origin);
            var inbound=outbound with {Origin=origin,Target=neighbor};
            Assert.Throws<InvalidOperationException>(()=>formation.Advance(moves,militaryMoves:new[]{outbound,
                inbound with {Origin=neighbor,Target=target}}));
            Assert.Same(start,formation.Current);
            var tooLong=Enumerable.Range(0,11).Select(i=>i%2==0?outbound:inbound).ToArray();
            Assert.Throws<InvalidOperationException>(()=>formation.Advance(moves,militaryMoves:tooLong));
            Assert.Same(start,formation.Current);
            var circuit=formation.Advance(moves,militaryMoves:new[]{outbound,inbound});
            Assert.Equal(circuit.Hash,replayFormation.Advance(moves,militaryMoves:new[]{outbound,inbound}).Hash);
            Assert.Empty(circuit.Witness.MilitaryContacts);
            Assert.Equal(neighbor,circuit.State.Warfare.Units.Single(u=>u.Id==members[0].Id).TacticalTile!.Value);
            var demand=circuit.Witness.MilitaryDemand.Where(d=>d.Unit==members[0].Id).ToArray();
            Assert.Equal(500_000UL,demand.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
            Assert.Contains(demand,d=>d.Node==origin && d.DemandMicro>0UL);
            Assert.Contains(demand,d=>d.Node==neighbor && d.DemandMicro>0UL);
            Assert.Equal(circuit.Hash,new GlobalArena.Simulation.CanonicalWorldStateHasher().Compute(circuit.State));
            var otherOut=outbound with {Unit=members[1].Id};
            var otherIn=inbound with {Unit=members[1].Id};
            var concurrent=formation.Advance(moves,militaryMoves:new[]{outbound,otherOut,inbound,otherIn});
            Assert.Equal(concurrent.Hash,replayFormation.Advance(moves,
                militaryMoves:new[]{otherOut,otherIn,outbound,inbound}).Hash);
            Assert.Empty(concurrent.Witness.MilitaryContacts);
            foreach(var member in members)
            {
                Assert.Equal(neighbor,concurrent.State.Warfare.Units.Single(u=>u.Id==member.Id).TacticalTile!.Value);
                Assert.Equal(500_000UL,concurrent.Witness.MilitaryDemand.Where(d=>d.Unit==member.Id)
                    .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
            }
            Assert.All(members.Take(2),member=>Assert.Contains(concurrent.Witness.MilitaryDemand,
                d=>d.Unit==member.Id && d.Node==origin));
        }
        var order=new SuefMilitaryEngagementOrder(owners[0],units[0].Id,units[1].Id);
        Assert.Equal(BaselineDiplomacyRelationKind.Neutral,acquired.State.Diplomacy.GetRelation(owners[0],owners[1]));
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryEngagements:new[]{order}));
        Assert.Same(acquired.State,session.Current);
        var declaration=new SuefMilitaryHostilityOrder(owners[0],owners[1]);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryEngagements:new[]{order},militaryHostility:new[]{declaration}));
        Assert.Same(acquired.State,session.Current);
        var declared=session.Advance(moves,militaryHostility:new[]{declaration});
        foreach(var unit in declared.State.Warfare.Units.Where(u=>u.IsActiveSuefUnit))
        {
            var readiness=declared.ReadMilitaryOperatingReceipts(unit.Owner,unit.Id)!;
            Assert.True(readiness.HadOpeningClaim);
            Assert.Equal(declared.State.Revision,readiness.SourceCycle);
            var input=Assert.Single(readiness.Inputs);
            var settledInput=Assert.Single(declared.Sustainability!.Materials,m=>m.Asset.MilitaryUnit==unit.Id);
            Assert.Equal(settledInput.FulfilledNumerator,input.FulfilledNumerator);
            Assert.Equal(settledInput.Denominator,input.Denominator);
            Assert.Equal((ulong)(1_000_000*settledInput.FulfilledNumerator/settledInput.Denominator),input.Limit(1_000_000UL));
        }
        Assert.Equal(declared.Hash,new CanonicalWorldStateHasher().Compute(session.Current));
        Assert.Equal(BaselineDiplomacyRelationKind.Enemy,declared.State.Diplomacy.GetRelation(owners[1],owners[0]));
        Assert.Single(declared.Witness.MilitaryHostility);
        Assert.Empty(declared.Witness.MilitaryEngagements);
        var contact=Assert.Single(session.VisibilityFor(owners[0]).DetectedMilitary);
        Assert.Equal(units[1].Id,contact.Unit);Assert.Equal(target,contact.Tile);
        Assert.Equal(SuefMilitaryDomain.Land,contact.Domain);
        Assert.Equal(units[0].Id,Assert.Single(session.VisibilityFor(owners[1]).DetectedMilitary).Unit);
        if(victoryScenario)
        {
            var purchase=new SuefMilitaryPurchaseOrder(owners[0],origin,a.CellId,1U);
            if(unified)
            {
                // Exercise two independent friendly stacks on a private branch.
                // Explicit targeting must not turn into an area attack.
                using var stackedArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(stackedArchive,session);stackedArchive.Position=0;
                var stacked=SuefEconomicReplayArchive.Read(stackedArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var defenderPurchase=new SuefMilitaryPurchaseOrder(owners[1],target,province,1U);
                var assembled=stacked.Advance(moves,militaryPurchases:Enumerable.Repeat(purchase,3).Concat(Enumerable.Repeat(defenderPurchase,3)));
                var friendly=assembled.State.Warfare.Units.Where(u=>u.Owner==owners[0]).ToArray();
                var opponents=assembled.State.Warfare.Units.Where(u=>u.Owner==owners[1]).ToArray();
                Assert.Equal(4,friendly.Length);Assert.Equal(4,opponents.Length);
                Assert.All(friendly,u=>Assert.Equal(origin,u.TacticalTile!.Value));
                Assert.All(opponents,u=>Assert.Equal(target,u.TacticalTile!.Value));
                using var attackArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(attackArchive,stacked);attackArchive.Position=0;
                var quiet=SuefEconomicReplayArchive.Read(attackArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                attackArchive.Position=0;
                var replayStack=SuefEconomicReplayArchive.Read(attackArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var selected=new SuefMilitaryEngagementOrder(owners[0],friendly[0].Id,opponents[1].Id);
                var secondTarget=selected with {Defender=opponents[2].Id};
                Assert.Throws<InvalidOperationException>(()=>stacked.Advance(moves,militaryEngagements:new[]{selected,secondTarget}));
                Assert.Same(assembled.State,stacked.Current);
                var reference=quiet.Advance(moves);
                var focused=stacked.Advance(moves,militaryEngagements:new[]{selected});
                Assert.Equal(focused.Hash,replayStack.Advance(moves,militaryEngagements:new[]{selected}).Hash);
                Assert.Equal(new SuefMilitaryEngagementOrder(owners[1],opponents[1].Id,friendly[0].Id),Assert.Single(focused.Witness.MilitaryRetaliations));
                foreach(var u in focused.State.Warfare.Units)
                {
                    var before=reference.State.Warfare.Units.Single(v=>v.Id==u.Id);
                    if(u.Id==selected.Attacker || u.Id==selected.Defender)Assert.True(u.IntegrityMicro<before.IntegrityMicro);
                    else Assert.Equal(before.IntegrityMicro,u.IntegrityMicro);
                    Assert.Equal(500_000UL,focused.Witness.MilitaryDemand.Where(d=>d.Unit==u.Id).Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
                }
            }
            var capturedFarm=new FoundationProductiveTarget(target,FoundationProductiveActivity.Agriculture);
            var formerFarmKey=new SuefCapitalAssetKey(owners[1],capturedFarm,null,null);
            var newFarmKey=formerFarmKey with {Owner=owners[0]};
            var conquestEdge=session.KnownGroundCrossings(owners[1]).Single(c=>(c.A==origin && c.B==target)||(c.B==origin && c.A==target)).Edge;
            var formerRoadKey=new SuefCapitalAssetKey(owners[1],null,conquestEdge,null);
            var newRoadKey=formerRoadKey with {Owner=owners[0]};
            if(unified)
            {
                var builtPower=session.Advance(moves,funding:new[]{new SuefEdgeFundingOrder(owners[1],conquestEdge,1000UL)},
                    construction:new[]{new FoundationConstructionWorkerAssignment(workers[2].Id,1UL)},electricalFunding:new[]{
                    new SuefElectricalFundingOrder(owners[1],target,null,FoundationGeneratorFamily.Solar,1UL),
                    new SuefElectricalFundingOrder(owners[1],target,null,FoundationGeneratorFamily.Solar,1UL),
                    new SuefElectricalFundingOrder(owners[1],null,conquestEdge,null,1UL)},
                    electricalWork:new[]{new SuefElectricalWorkOrder(workers[3].Id,1UL,null)});
                Assert.True(builtPower.State.Treasury.SuefElectricalProjects[0].Activated);
                Assert.False(builtPower.State.Treasury.SuefElectricalProjects[1].Activated);
                var built=session.Advance(moves,productiveFunding:new[]{new SuefProductiveFundingOrder(owners[1],capturedFarm,1000UL)},
                    productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(workers[3].Id,1UL)},
                    electricalWork:new[]{new SuefElectricalWorkOrder(workers[2].Id,null,conquestEdge)});
                Assert.True(Assert.Single(built.State.ProductiveInfrastructure.Projects).IsActivated);
                Assert.True(Assert.Single(built.State.Constructions.Projects).IsActivated);
                Assert.True(Assert.Single(built.State.Treasury.SuefElectricalProjects,p=>p.GeneratorId==0UL).Activated);
                Assert.Equal(owners[1],Assert.Single(built.State.Constructions.Projects).Investor);
                Assert.Equal(owners[1],Assert.Single(built.State.Warfare.ConquestTitles,t=>t.Tile==target).Owner);
                session.Advance(moves,militaryInfrastructure:new[]{new SuefMilitaryInfrastructureOrder(owners[0],units[0].Id,formerFarmKey)});
                Assert.True(session.Current.SuefCapitalTracking!.Read(formerFarmKey,1000UL).CumulativeLossMoneyMicro>0UL);
                session.Advance(moves,militaryInfrastructure:new[]{new SuefMilitaryInfrastructureOrder(owners[0],units[0].Id,formerRoadKey)});
                Assert.True(session.Current.SuefCapitalTracking!.Read(formerRoadKey,1000UL).CumulativeLossMoneyMicro>0UL);
                // Legal ownership and positive stock survive a hostile border;
                // neither seller may use the disputed physical crossing.
                Assert.Equal(owners[1],Assert.Single(session.Current.Constructions.Projects).Investor);
                var closedAccess=session.AuditCapitalLogistics(session.Current.SuefCapitalTracking!);
                Assert.All(closedAccess.Land.Values,g=>Assert.DoesNotContain(g.MixedGroundLinks,l=>l.InventoryEdge==conquestEdge));
                Assert.Empty(session.LatestAccepted!.Witness.Electrical!.Close.Balance.Lines);
                Assert.True(Assert.Single(session.Current.Treasury.SuefElectricalProjects,p=>p.GeneratorId==0UL).Activated);
            }
            int formationSize=unified?5:3;
            var formation=session.Advance(moves,militaryPurchases:Enumerable.Repeat(purchase,formationSize-1));
            var attackers=formation.State.Warfare.Units.Where(u=>u.Owner==owners[0] && u.IsActiveSuefUnit).ToArray();
            Assert.Equal(formationSize,attackers.Length);
            if(unified)Assert.Equal(owners[1],Assert.Single(formation.State.Warfare.ConquestTitles,t=>t.Tile==target).Owner);
            else Assert.Empty(formation.State.Warfare.ConquestTitles);
            var priorKnowledge=formation.State.SuefExploration!;
            var defenderKnowledge=Assert.Single(priorKnowledge.MilitaryObservations,r=>r.Owner==owners[1]).KnownTiles;
            Assert.Equal(2,priorKnowledge.MilitaryObservations.Count);
            if(unified)
            {
                // A complete outward-and-return itinerary leaves no unit
                // on the intermediate tile. Its title must nevertheless persist.
                using var transitArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(transitArchive,session);transitArchive.Position=0;
                var transit=SuefEconomicReplayArchive.Read(transitArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var transitTile=transit.KnownGroundCrossings(owners[0]).Where(c=>c.A==origin || c.B==origin)
                    .Select(c=>c.A==origin?c.B:c.A).Where(t=>t!=target).OrderBy(t=>t.FineStrategicCellId.Value).First();
                Assert.DoesNotContain(transit.Current.Warfare.ConquestTitles,t=>t.Tile==transitTile);
                var outLeg=new SuefMilitaryMoveOrder(owners[0],attackers[0].Id,origin,transitTile);
                var homeLeg=outLeg with {Origin=transitTile,Target=origin};
                var circuitClose=transit.Advance(moves,militaryMoves:new[]{outLeg,homeLeg});
                Assert.Equal(owners[0],Assert.Single(circuitClose.State.Warfare.ConquestTitles,t=>t.Tile==transitTile).Owner);
                Assert.DoesNotContain(circuitClose.State.Warfare.Units,u=>u.IsActiveSuefUnit && u.TacticalTile==transitTile);
                transitArchive.Position=0;
                var transitReplay=SuefEconomicReplayArchive.Read(transitArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                Assert.Equal(circuitClose.Hash,transitReplay.Advance(moves,militaryMoves:new[]{outLeg,homeLeg}).Hash);
                Assert.Equal(owners[0],Assert.Single(transit.Advance(moves).State.Warfare.ConquestTitles,t=>t.Tile==transitTile).Owner);
            }
            var advanceOrders=attackers.Select(u=>new SuefMilitaryMoveOrder(u.Owner,u.Id,origin,target)).ToArray();
            using var victoryArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(victoryArchive,session);victoryArchive.Position=0;
            var replayVictory=SuefEconomicReplayArchive.Read(victoryArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var victory=session.Advance(moves,militaryMoves:advanceOrders);
            Assert.Equal(victory.Hash,replayVictory.Advance(moves,militaryMoves:advanceOrders.Reverse().ToArray()).Hash);
            Assert.Equal(formationSize,victory.Witness.MilitaryContacts.Count);
            Assert.Equal(0UL,victory.State.Warfare.Units.Single(u=>u.Id==units[1].Id).IntegrityMicro);
            Assert.Empty(session.VisibilityFor(owners[0]).DetectedMilitary);
            var closedKnowledge=victory.State.SuefExploration!;
            Assert.Equal(unified?76U:69U,victory.Hash.FormatVersion);
            if(unified)Assert.Equal(new SuefConquestTitle(target,owners[0]),Assert.Single(victory.State.Warfare.ConquestTitles,t=>t.Tile==target));
            else Assert.Empty(victory.State.Warfare.ConquestTitles);
            if(unified)
                Assert.All(priorKnowledge.KnownByOwner(owners[1]),t=>Assert.Contains(t,closedKnowledge.KnownByOwner(owners[1])));
            else Assert.Equal(defenderKnowledge.ToArray(),Assert.Single(closedKnowledge.MilitaryObservations,r=>r.Owner==owners[1]).KnownTiles.ToArray());
            var attackerKnowledge=Assert.Single(closedKnowledge.MilitaryObservations,r=>r.Owner==owners[0]).KnownTiles;
            Assert.All(defenderKnowledge,t=>Assert.Contains(t,attackerKnowledge));
            Assert.All(priorKnowledge.KnownByOwner(owners[0]),t=>Assert.Contains(t,closedKnowledge.KnownByOwner(owners[0])));
            if(unified)
            {
                Assert.Equal(4,victory.State.Workers.Workers.Count);
                Assert.All(victory.State.Workers.Workers,w=>Assert.Equal(owners[0],w.Owner));
                Assert.Equal(formation.State.PurchasedDemography.Accounts.ToArray(),victory.State.PurchasedDemography.Accounts.ToArray());
                Assert.Empty(closedKnowledge.KnownByWorkers(owners[1]));
                Assert.All(priorKnowledge.KnownByWorkers(owners[1]),t=>Assert.Contains(t,closedKnowledge.KnownByWorkers(owners[0])));
                var h=victory.State.HumanEfficiency!;
                var diet=victory.ReadNutrition(h.SubsistenceMicroPerWholeGood,h.BetaNumerator,h.BetaDenominator);
                foreach(var original in formation.State.Workers.Workers)
                {
                    var captured=victory.State.Workers.Workers.Single(w=>w.Id==original.Id);
                    Assert.Equal(original.WithConquestOwner(owners[0]),captured);
                    Assert.Equal(original.Owner,closedKnowledge.Observations.Single(r=>r.Worker==original.Id).AcquisitionOwner);
                    // Real accepted capture changes political allegiance,
                    // never the original linguistic identity or personal name.
                    ulong namingSeed=game.Geography.PhysicalIdentity.Seed;
                    var beforeName=SuefPersonalNameAssignment.Worker(namingSeed,
                        formation.State.SuefExploration!.Observations.Single(r=>r.Worker==original.Id));
                    var afterName=SuefPersonalNameAssignment.Worker(namingSeed,
                        closedKnowledge.Observations.Single(r=>r.Worker==original.Id));
                    Assert.Equal(beforeName,afterName);
                    Assert.Equal(SuefPersonalNameAssignment.MatrixFor(namingSeed,original.Owner),afterName.Matrix);
                    var record=h.Records.Single(r=>r.Worker==original.Id);
                    var settled=diet.Records.Single(r=>r.Worker==original.Id);
                    Assert.Equal(original.Owner,settled.Owner);Assert.Equal(owners[0],record.Owner);
                    Assert.Equal(settled.EfficiencyMicro,record.EfficiencyMicro);
                }
            }
            else Assert.Equal(priorKnowledge.KnownByWorkers(owners[0]).ToArray(),closedKnowledge.KnownByWorkers(owners[0]).ToArray());
            var control=Assert.Single(SuefMilitaryTerritorialControl.Read(victory.State),c=>c.Tile==target);
            Assert.Equal(owners[0],control.Controller);
            var survivors=victory.State.Warfare.Units.Where(u=>u.Owner==owners[0] && u.IsActiveSuefUnit).ToArray();
            Assert.InRange(survivors.Length,unified?formationSize-1:formationSize,formationSize);
            Assert.Equal(survivors.Select(u=>u.Id).OrderBy(id=>id.Value),control.GarrisonIds);
            Assert.All(survivors,u=>Assert.Equal(target,u.TacticalTile!.Value));
            Assert.Equal(!unified,control.IsHostileOccupation);
            if(unified)
            {
                var prior=Assert.Single(formation.State.Treasury.SuefIndustrialProjects,p=>p.Node==target);
                var captured=Assert.Single(victory.State.Treasury.SuefIndustrialProjects,p=>p.Node==target);
                Assert.Equal(owners[0],captured.Owner);Assert.Equal(owners[1],captured.Investor);
                Assert.True(CivilizationTreasuryRuntimeState.MatchesIndustrialLoss(prior,captured.WithConquestOwner(prior.Owner)));
                Assert.Equal(prior.FundedMoneyMicro,captured.FundedMoneyMicro);
                Assert.Equal(new BigInteger(captured.SurvivingMoneyMicro),Assert.Single(SuefMilitaryIndustry.Read(victory.State.Treasury,owners[0]),p=>p.Node==target).SurvivingMoneyMicro);
                Assert.Empty(SuefMilitaryIndustry.Read(victory.State.Treasury,owners[1]));
                foreach(var owner in owners)
                    Assert.Equal(formation.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,victory.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
                Assert.Equal(3,victory.State.Treasury.SuefElectricalProjects.Count);
                var conqueredRoad=Assert.Single(victory.State.Constructions.Projects);
                Assert.Equal(owners[0],conqueredRoad.Investor);Assert.Equal(owners[1],conqueredRoad.HistoricalInvestor);
                Assert.Equal(Assert.Single(formation.State.Constructions.Projects),conqueredRoad.WithConquestOwner(owners[1]));
                var roadStock=victory.State.SuefCapitalTracking!.Read(newRoadKey,1000UL);
                Assert.True(roadStock.CumulativeLossMoneyMicro>=formation.State.SuefCapitalTracking!.Read(formerRoadKey,1000UL).CumulativeLossMoneyMicro);
                Assert.DoesNotContain(victory.State.SuefCapitalTracking.Entries,e=>e.Asset==formerRoadKey);
                Assert.Equal(roadStock.SurvivingMoneyMicro,SuefMilitaryEnvironmentPolicy.OwnGroundCapital(victory.State)[newRoadKey]);
                foreach(var plant in victory.State.Treasury.SuefElectricalProjects)
                {
                    Assert.Equal(owners[0],plant.Owner);Assert.Equal(owners[1],plant.Investor);
                    Assert.Equal(formation.State.Treasury.SuefElectricalProjects.Single(p=>p.Key==plant.Key),plant.WithConquestOwner(owners[1]));
                }
                Assert.All(victory.Witness.Electrical!.Close.Balance.Supply,p=>Assert.Equal(owners[1],p.Supply.Site.Owner));
                var farmBefore=Assert.Single(formation.State.ProductiveInfrastructure.Projects);
                var farmAfter=Assert.Single(victory.State.ProductiveInfrastructure.Projects);
                Assert.Equal(farmBefore,farmAfter.WithConquestOwner(owners[1]));
                Assert.Equal(owners[0],farmAfter.Investor);Assert.Equal(owners[1],farmAfter.HistoricalInvestor);
                Assert.Equal(owners[0],victory.State.ProductiveInfrastructure.Read(capturedFarm).ReservedOwner!.Value);
                var stock=victory.State.SuefCapitalTracking!.Read(newFarmKey,1000UL);
                Assert.True(stock.CumulativeLossMoneyMicro>=formation.State.SuefCapitalTracking!.Read(formerFarmKey,1000UL).CumulativeLossMoneyMicro);
                Assert.DoesNotContain(victory.State.SuefCapitalTracking.Entries,e=>e.Asset==formerFarmKey);
                Assert.Equal(victory.State.SuefCapitalTracking.Entries.ToArray(),
                    SuefVerifiedCapitalLossTransition.Preview(formation.State,victory).Entries.ToArray());
                Assert.Equal(stock.SurvivingMoneyMicro,SuefCapitalRead.Productive(victory.State,victory.State.ProductiveInfrastructure.Read(capturedFarm)));
                var projected=maintenance.Project(victory.State.Treasury);
                Assert.DoesNotContain(projected.Contributions,p=>p.Owner==owners[1]);
                Assert.Contains(projected.Contributions,p=>p.Owner==owners[0] && p.Node==target);
            }
            foreach(var attacker in attackers)
            {
                var demand=Assert.Single(victory.Witness.MilitaryDemand,d=>d.Unit==attacker.Id);
                Assert.Equal(origin,demand.Node);Assert.Equal(500_000UL,demand.DemandMicro);
            }
            using var settledArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(settledArchive,session);settledArchive.Position=0;
            var settledReplay=SuefEconomicReplayArchive.Read(settledArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(victory.Hash,settledReplay.LatestAccepted!.Hash);
            var resumedPower=unified?new[]{new SuefElectricalWorkOrder(workers[3].Id,2UL,null)}:Array.Empty<SuefElectricalWorkOrder>();
            if(unified)
            {
                var reopened=session.AuditCapitalLogistics(victory.State.SuefCapitalTracking!);
                Assert.Contains(reopened.Land[owners[0]].MixedGroundLinks,l=>l.InventoryEdge==conquestEdge);
                Assert.DoesNotContain(reopened.Land[owners[1]].MixedGroundLinks,l=>l.InventoryEdge==conquestEdge);
            }
            var nextTurn=session.Advance(moves,electricalWork:resumedPower);
            Assert.Equal(nextTurn.Hash,settledReplay.Advance(moves,electricalWork:resumedPower).Hash);
            if(unified)
            {
                Assert.All(nextTurn.State.Treasury.SuefElectricalProjects,p=>{Assert.True(p.Activated);Assert.Equal(owners[0],p.Owner);Assert.Equal(owners[1],p.Investor);});
                Assert.Equal(owners[0],Assert.Single(nextTurn.Witness.Electrical!.Close.Balance.Lines).Line.Owner);
                var supply=Assert.Single(nextTurn.Witness.Electrical!.Close.Balance.Supply);
                Assert.Equal(owners[0],supply.Supply.Site.Owner);Assert.Equal(1000UL,supply.Supply.AvailableMicro);
            }
            foreach(var attacker in survivors)
                Assert.Equal(target,Assert.Single(nextTurn.Witness.MilitaryDemand,d=>d.Unit==attacker.Id).Node);
            if(unified)
            {
                var conquestWithdrawal=survivors.Where(u=>nextTurn.State.Warfare.Units.Single(v=>v.Id==u.Id).IsActiveSuefUnit)
                    .Select(u=>new SuefMilitaryMoveOrder(u.Owner,u.Id,target,origin)).ToArray();
                Assert.NotEmpty(conquestWithdrawal);
                var withdrawn=session.Advance(moves,militaryMoves:conquestWithdrawal);
                Assert.Equal(withdrawn.Hash,settledReplay.Advance(moves,militaryMoves:conquestWithdrawal.Reverse().ToArray()).Hash);
                Assert.Equal(new SuefConquestTitle(target,owners[0]),Assert.Single(withdrawn.State.Warfare.ConquestTitles,t=>t.Tile==target));
                Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(withdrawn.State),c=>c.Tile==target);
                var retainedFactory=Assert.Single(withdrawn.State.Treasury.SuefIndustrialProjects,p=>p.Node==target);
                Assert.Equal(owners[0],retainedFactory.Owner);Assert.Equal(owners[1],retainedFactory.Investor);
                Assert.All(withdrawn.State.Workers.Workers.Where(w=>w.TacticalTileId==target),w=>Assert.Equal(owners[0],w.Owner));
                Assert.Equal(owners[0],Assert.Single(withdrawn.State.ProductiveInfrastructure.Projects).Investor);
                Assert.Equal(owners[1],Assert.Single(withdrawn.State.ProductiveInfrastructure.Projects).HistoricalInvestor);
                Assert.All(withdrawn.State.Treasury.SuefElectricalProjects,p=>{Assert.Equal(owners[0],p.Owner);Assert.Equal(owners[1],p.Investor);});
                Assert.Equal(2000UL,Assert.Single(withdrawn.Witness.Electrical!.Close.Balance.Supply).Supply.AvailableMicro);
                Assert.Equal(owners[0],Assert.Single(withdrawn.State.Constructions.Projects).Investor);
                Assert.Equal(owners[0],Assert.Single(withdrawn.Witness.Electrical!.Close.Balance.Lines).Line.Owner);
                Assert.Equal(76U,withdrawn.Hash.FormatVersion);

                // Close the production/conquest loop using the same captured
                // factory, without rebuilding or granting new capital.
                var capturedOrder=new SuefMilitaryPurchaseOrder(owners[0],target,province,1U);
                var formerOrder=capturedOrder with {Owner=owners[1]};
                var available=retainedFactory.SurvivingMoneyMicro;
                Assert.True(available>=2UL);
                var budget=checked((int)available);
                var excess=Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,
                    militaryPurchases:Enumerable.Repeat(capturedOrder,budget+1).ToArray()));
                Assert.Contains("industrial throughput",excess.Message);
                var wrongOwner=Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,
                    militaryPurchases:new[]{formerOrder}));
                Assert.Contains("industrial throughput",wrongOwner.Message);
                Assert.Same(withdrawn.State,session.Current);

                using var industrialArchive=new MemoryStream();
                SuefEconomicReplayArchive.Write(industrialArchive,session);industrialArchive.Position=0;
                var industrialReplay=SuefEconomicReplayArchive.Read(industrialArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
                var quietIndustry=settledReplay.Advance(moves);
                var produced=session.Advance(moves,militaryPurchases:new[]{capturedOrder,capturedOrder});
                Assert.Equal(produced.Hash,industrialReplay.Advance(moves,militaryPurchases:new[]{capturedOrder,capturedOrder}).Hash);
                var newUnits=produced.State.Warfare.Units.Where(u=>!withdrawn.State.Warfare.Units.Any(v=>v.Id==u.Id)).ToArray();
                Assert.Equal(2,newUnits.Length);
                Assert.All(newUnits,u=>{Assert.Equal(owners[0],u.Owner);Assert.Equal(target,u.TacticalTile!.Value);});
                Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(2UL),
                    produced.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled-
                    withdrawn.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled);
                Assert.Equal(quietIndustry.State.Treasury.SuefIndustrialProjects.ToArray(),
                    produced.State.Treasury.SuefIndustrialProjects.ToArray());
                foreach(var owner in owners)
                    Assert.Equal(withdrawn.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,
                        produced.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
                Assert.All(newUnits,u=>Assert.DoesNotContain(produced.Witness.MilitaryDemand,d=>d.Unit==u.Id));

                var renewed=session.Advance(moves,militaryPurchases:new[]{capturedOrder});
                Assert.Equal(renewed.Hash,industrialReplay.Advance(moves,militaryPurchases:new[]{capturedOrder}).Hash);
                foreach(var u in newUnits)
                {
                    var need=Assert.Single(renewed.Witness.MilitaryDemand,d=>d.Unit==u.Id);
                    Assert.Equal(target,need.Node);
                    Assert.Equal(500_000UL,need.DemandMicro);
                }
                Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),
                    renewed.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled-
                    produced.State.Treasury.Get(owners[0]).TotalSuefMilitaryPurchaseDebitsScaled);
            }
            return;
        }
        using(var temporalArchive=new MemoryStream())
        {
            SuefEconomicReplayArchive.Write(temporalArchive,session);temporalArchive.Position=0;
            var temporal=SuefEconomicReplayArchive.Read(temporalArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            temporalArchive.Position=0;
            var baseline=SuefEconomicReplayArchive.Read(temporalArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var charge=new SuefMilitaryMoveOrder(owners[0],units[0].Id,origin,target);
            var back=charge with {Origin=target,Target=origin};
            var encounter=temporal.Advance(moves,militaryMoves:new[]{charge,back});
            var quiet=baseline.Advance(moves);
            Assert.Single(encounter.Witness.MilitaryContacts);
            Assert.Equal(origin,encounter.State.Warfare.Units.Single(u=>u.Id==units[0].Id).TacticalTile!.Value);
            Assert.Equal(target,encounter.State.Warfare.Units.Single(u=>u.Id==units[1].Id).TacticalTile!.Value);
            Assert.Equal(quiet.Witness.MilitaryDemand.ToArray(),encounter.Witness.MilitaryDemand.ToArray());
            Assert.All(encounter.State.Warfare.Units,u=>Assert.True(u.IntegrityMicro<
                quiet.State.Warfare.Units.Single(v=>v.Id==u.Id).IntegrityMicro));
            temporalArchive.Position=0;
            var repeat=SuefEconomicReplayArchive.Read(temporalArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(encounter.Hash,repeat.Advance(moves,militaryMoves:new[]{charge,back}).Hash);
        }
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryHostility:new[]{declaration}));
        Assert.Same(declared.State,session.Current);
        using var archive=new MemoryStream();SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var changedCatalogue=new SuefMilitaryUnitPolicy(military.Definitions.Select(d=>d with {
            TacticalProfile=new SuefMilitaryTacticalProfile(SuefMilitaryDomain.Land,SuefMilitaryDomain.Land,11U,10U,1U,10U)}),
            military.LossInertia,military.GroundEffortUnitsPerTurn,combat,groundCapacity:3,simultaneousGroundMovement:true,simultaneousCombat:true,groundRangeEnabled:true,environment:environment,advanceAfterVictory:true);
        Assert.Throws<InvalidDataException>(()=>SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,Provider(changedCatalogue),rules.Settlement,rules.Cycle));
        archive.Position=0;
        var peaceful=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var noExchange=peaceful.Advance(moves);
        var actual=session.Advance(moves,militaryEngagements:new[]{order});
        var returnOrder=new SuefMilitaryEngagementOrder(owners[1],units[1].Id,units[0].Id);
        Assert.Equal(returnOrder,Assert.Single(actual.Witness.MilitaryRetaliations));
        var expected=SuefSimultaneousCombat.Resolve(noExchange.State.Warfare.Units,declared.State.Warfare.Units,new[]{order},Array.Empty<SuefMilitaryMovementContact>(),Array.Empty<MilitaryUnitId>(),military,new[]{returnOrder},tile=>game.Geography.Surface.TerrainAt(tile.FineStrategicCellId));
        Assert.Single(actual.Witness.MilitaryEngagements);
        Assert.Equal(noExchange.Witness.MilitaryDemand.ToArray(),actual.Witness.MilitaryDemand.ToArray());
        Assert.Equal(noExchange.Witness.Lines.ToArray(),actual.Witness.Lines.ToArray());
        Assert.Equal(noExchange.State.Workers.Workers.ToArray(),actual.State.Workers.Workers.ToArray());
        foreach(var owner in owners)
            Assert.Equal(noExchange.State.Treasury.Get(owner).CashScaled,actual.State.Treasury.Get(owner).CashScaled);
        foreach(var unit in actual.State.Warfare.Units)
        {
            var reference=expected.Single(u=>u.Id==unit.Id);
            Assert.Equal(reference.IntegrityMicro,unit.IntegrityMicro);
            Assert.True(unit.IntegrityMicro<noExchange.State.Warfare.Units.Single(u=>u.Id==unit.Id).IntegrityMicro);
            Assert.Equal(reference.IntegrityResidual,unit.IntegrityResidual);
            Assert.Equal(reference.AcquisitionMoneyMicro,unit.AcquisitionMoneyMicro);
        }
        Assert.NotEqual(noExchange.Hash,actual.Hash);
        using var combatArchive=new MemoryStream();SuefEconomicReplayArchive.Write(combatArchive,session);combatArchive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(combatArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(actual.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(BaselineDiplomacyRelationKind.Enemy,restored.Current.Diplomacy.GetRelation(owners[0],owners[1]));
        var edge=session.KnownGroundCrossings(owners[1]).Single(c=>(c.A==origin && c.B==target)||(c.B==origin && c.A==target)).Edge;
        var farm=new FoundationProductiveTarget(target,FoundationProductiveActivity.Agriculture);
        var groundAsset=new SuefCapitalAssetKey(owners[1],null,edge,null);
        var farmAsset=new SuefCapitalAssetKey(owners[1],farm,null,null);
        var funded=session.Advance(moves,funding:new[]{new SuefEdgeFundingOrder(owners[1],edge,1000UL)},
            construction:new[]{new FoundationConstructionWorkerAssignment(workers[2].Id,1UL)},
            productiveFunding:new[]{new SuefProductiveFundingOrder(owners[1],farm,1000UL)},
            productiveConstruction:new[]{new FoundationProductiveWorkerAssignment(workers[3].Id,1UL)});
        Assert.True(Assert.Single(funded.State.Constructions.Projects).IsActivated);
        Assert.True(Assert.Single(funded.State.ProductiveInfrastructure.Projects).IsActivated);
        Assert.Equal(1000UL,SuefMilitaryEnvironmentPolicy.OwnGroundCapital(funded.State)[groundAsset]);
        Assert.False(SuefMilitaryEnvironmentPolicy.OwnGroundCapital(funded.State).ContainsKey(farmAsset));
        // On a private replay branch, an own-road withdrawal and entry can
        // execute together; demand remains individually conserved.
        using(var roadArchive=new MemoryStream())
        {
            SuefEconomicReplayArchive.Write(roadArchive,session);roadArchive.Position=0;
            var roadSession=SuefEconomicReplayArchive.Read(roadArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var vacant=roadSession.KnownGroundCrossings(owners[0]).Where(c=>c.A==origin || c.B==origin)
                .Select(c=>c.A==origin?c.B:c.A).Where(t=>t!=target).OrderBy(t=>t.FineStrategicCellId.Value).First();
            var roadMove=new SuefMilitaryMoveOrder(owners[1],units[1].Id,target,origin);
            var roadTurn=roadSession.Advance(moves,militaryMoves:new[]{roadMove,new SuefMilitaryMoveOrder(owners[0],units[0].Id,origin,vacant)});
            Assert.Equal(origin,roadTurn.State.Warfare.Units.Single(u=>u.Id==units[1].Id).TacticalTile!.Value);
            Assert.Equal(500_000UL,roadTurn.Witness.MilitaryDemand.Where(d=>d.Unit==units[1].Id)
                .Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
        }
        var attack=new SuefMilitaryInfrastructureOrder(owners[0],units[0].Id,farmAsset);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryInfrastructure:new[]{attack with {Owner=owners[1]}}));
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,militaryEngagements:new[]{order},militaryInfrastructure:new[]{attack}));
        Assert.Same(funded.State,session.Current);
        using var fundedArchive=new MemoryStream();SuefEconomicReplayArchive.Write(fundedArchive,session);fundedArchive.Position=0;
        var referenceSession=SuefEconomicReplayArchive.Read(fundedArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var referenceTurn=referenceSession.Advance(moves);
        var damagedFarm=session.Advance(moves,militaryInfrastructure:new[]{attack});
        Assert.Single(damagedFarm.Witness.MilitaryInfrastructure);
        Assert.Equal(referenceTurn.Witness.Lines.ToArray(),damagedFarm.Witness.Lines.ToArray());
        Assert.Equal(referenceTurn.State.Treasury.Get(owners[1]).CashScaled,damagedFarm.State.Treasury.Get(owners[1]).CashScaled);
        ulong referenceFarm=referenceTurn.State.SuefCapitalTracking!.Read(farmAsset,1000UL).SurvivingMoneyMicro;
        ulong farmRemaining=damagedFarm.State.SuefCapitalTracking!.Read(farmAsset,1000UL).SurvivingMoneyMicro;
        Assert.True(farmRemaining<referenceFarm);
        Assert.Equal(referenceTurn.State.SuefCapitalTracking.Read(groundAsset,1000UL),damagedFarm.State.SuefCapitalTracking.Read(groundAsset,1000UL));
        Assert.Equal(damagedFarm.State.SuefCapitalTracking.Entries.ToArray(),
            SuefVerifiedCapitalLossTransition.Preview(funded.State,damagedFarm).Entries.ToArray());
        var damagedRoad=session.Advance(moves,militaryInfrastructure:new[]{attack with {Asset=groundAsset}});
        Assert.True(damagedRoad.State.SuefCapitalTracking!.Read(groundAsset,1000UL).SurvivingMoneyMicro<
            damagedFarm.State.SuefCapitalTracking.Read(groundAsset,1000UL).SurvivingMoneyMicro);
        Assert.True(SuefMilitaryEnvironmentPolicy.OwnGroundCapital(damagedRoad.State)[groundAsset]<
            SuefMilitaryEnvironmentPolicy.OwnGroundCapital(funded.State)[groundAsset]);
        Assert.Equal(1000UL,Assert.Single(damagedRoad.State.Constructions.Projects).FundedMoneyMicro);
        Assert.Equal(1000UL,Assert.Single(damagedRoad.State.ProductiveInfrastructure.Projects).FundedMoneyMicro);
        Assert.Equal(damagedRoad.State.SuefCapitalTracking.Entries.ToArray(),
            SuefVerifiedCapitalLossTransition.Preview(damagedFarm.State,damagedRoad).Entries.ToArray());
        using var damageArchive=new MemoryStream();SuefEconomicReplayArchive.Write(damageArchive,session);damageArchive.Position=0;
        var damageReplay=SuefEconomicReplayArchive.Read(damageArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(damagedRoad.Hash,damageReplay.LatestAccepted!.Hash);
        Assert.Equal(session.Advance(moves).Hash,damageReplay.Advance(moves).Hash);
        var beforeControl=session.Current;
        Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(beforeControl),r=>r.IsHostileOccupation);
        var withdrawal=session.KnownGroundCrossings(owners[1]).Where(c=>c.A==target || c.B==target)
            .Select(c=>c.A==target?c.B:c.A).Where(t=>t!=origin).OrderBy(t=>t.FineStrategicCellId.Value).First();
        var enter=new SuefMilitaryMoveOrder(owners[0],units[0].Id,origin,target);
        var leave=new SuefMilitaryMoveOrder(owners[1],units[1].Id,target,withdrawal);
        var reverse=new SuefMilitaryMoveOrder(owners[1],units[1].Id,target,origin);
        using var contactArchive=new MemoryStream();SuefEconomicReplayArchive.Write(contactArchive,session);contactArchive.Position=0;
        var contactBaseline=SuefEconomicReplayArchive.Read(contactArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        var noContact=contactBaseline.Advance(moves);
        var blocked=session.Advance(moves,militaryMoves:new[]{enter,reverse});
        Assert.Equal(noContact.Witness.MilitaryDemand.ToArray(),blocked.Witness.MilitaryDemand.ToArray());
        foreach(var u in blocked.State.Warfare.Units)
            Assert.True(u.IntegrityMicro<noContact.State.Warfare.Units.Single(v=>v.Id==u.Id).IntegrityMicro);
        Assert.Equal(blocked.Hash,damageReplay.Advance(moves,militaryMoves:new[]{reverse,enter}).Hash);
        Assert.Equal(new SuefMilitaryMovementContact(units[0].Id,units[1].Id),Assert.Single(blocked.Witness.MilitaryContacts));
        Assert.Equal(origin,blocked.State.Warfare.Units.Single(u=>u.Id==units[0].Id).TacticalTile!.Value);
        Assert.Equal(target,blocked.State.Warfare.Units.Single(u=>u.Id==units[1].Id).TacticalTile!.Value);
        var occupation=session.Advance(moves,militaryMoves:new[]{enter,leave});
        Assert.Equal(occupation.Hash,damageReplay.Advance(moves,militaryMoves:new[]{leave,enter}).Hash);
        Assert.Empty(occupation.Witness.MilitaryContacts);
        var controlled=Assert.Single(SuefMilitaryTerritorialControl.Read(occupation.State),r=>r.Tile==target);
        Assert.Equal(owners[0],controlled.Controller);Assert.True(controlled.IsHostileOccupation);
        Assert.Contains(owners[1],controlled.ResidentOwners);
        Assert.Contains(owners[1],controlled.AssetOwners);
        Assert.Equal(new[]{owners[1]},controlled.OccupiedEconomicOwners.ToArray());
        Assert.Empty(occupation.State.Territory.Controls);
        Assert.Equal(owners[1],Assert.Single(occupation.State.ProductiveInfrastructure.Projects).Investor);
        Assert.Equal(owners[1],Assert.Single(occupation.State.Constructions.Projects).Investor);
        Assert.Equal(beforeControl.Workers.Workers.Select(w=>(w.Id,w.Owner)).ToArray(),
            occupation.State.Workers.Workers.Select(w=>(w.Id,w.Owner)).ToArray());
        var occupyingPlayer=new SuefPlayerSession(session,owners[0],config.Ai);
        Assert.Contains(occupyingPlayer.Snapshot().MilitaryTileControl,r=>r.Tile==target && r.IsHostileOccupation);
        var occupiedPlayer=new SuefPlayerSession(session,owners[1],config.Ai.Select(r=>r with {Owner=owners[0]}));
        Assert.Contains(occupiedPlayer.Snapshot().MilitaryTileControl,r=>r.Tile==target && r.Controller==owners[0]);
        var retreat=enter with {Origin=target,Target=origin};
        var departed=session.Advance(moves,militaryMoves:new[]{retreat});
        Assert.Equal(departed.Hash,damageReplay.Advance(moves,militaryMoves:new[]{retreat}).Hash);
        Assert.DoesNotContain(SuefMilitaryTerritorialControl.Read(departed.State),r=>r.Tile==target);
        Assert.Equal(owners[1],Assert.Single(departed.State.ProductiveInfrastructure.Projects).Investor);
    }
}
