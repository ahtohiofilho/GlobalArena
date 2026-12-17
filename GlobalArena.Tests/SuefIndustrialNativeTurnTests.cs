using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefIndustrialNativeTurnTests
{
    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(true,true)]
    public void NativeCalendarFundsBuildsAndReplaysIndustrialCapitalWithActualWorkerTime(bool effectsEnabled,bool military)
    {
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=25_000_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;
        var founder=game.Session.Current.Workers.Workers.Single();
        var owner=founder.Owner;var node=founder.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),owner,
            founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,PhysicalWorkerActivity.Producing,
            founder.DemandMultiplierMicro,node,founder.Occupation,node);
        var genesis=WorldState.SuefGenesisExploration.Create(game.Geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        var loss=rules.CapitalLossPolicy!;
        var territorial=new FoundationTerritorialProjection(FoundationTerritorialProductionPolicy.SurfaceCandidate(),
            6_000_000UL,node.FineGoldbergParameters);
        var energy=new SuefElectricalPolicy(node.FineGoldbergParameters,
            Enum.GetValues<FoundationGeneratorFamily>().Select(f=>new FoundationGeneratorReference(f,1UL,1000UL,2UL)),
            new FoundationElectricalLineReference(1UL,1000UL,2UL,500_000U),1000UL,4,16L);
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var cargo=primary.Quote(node,PhysicalWorkerOccupation.Mining,new CommodityId(2U)).WholeTurnOutput>0UL
            ?new CommodityId(2U):new CommodityId(1U);
        var occupation=cargo.Value==2U?PhysicalWorkerOccupation.Mining:PhysicalWorkerOccupation.Forestry;
        Assert.True(primary.Quote(node,occupation,cargo).WholeTurnOutput>0UL);
        var family=military?SuefIndustrialFamily.Infantry:SuefIndustrialFamily.Metallurgy;
        var maintenance=new SuefIndustrialMaintenancePolicy((military?SuefIndustrialFamilies.Military:SuefIndustrialFamilies.Civilian)
            .Select(f=>new SuefIndustrialMaintenanceCoefficient(f,cargo,1_000_000UL))
            .Append(new(family,FoundationElectricityCommodity.Item,100_000_000UL)));
        var effects=new SuefIndustrialEffectsPolicy(military?Array.Empty<SuefIndustrialBenefit>():
            new[]{new SuefIndustrialBenefit(family,founder.Commodity,1UL,1_000_000U)},
            new SuefCapitalDegradationResponse.Inertia(1UL,1UL),maintenanceOnly:military);
        var militaryPolicy=new SuefMilitaryUnitPolicy(new[]{
            new SuefMilitaryUnitDefinition(1U,SuefIndustrialFamily.Infantry,1UL,2UL,
                new[]{new SuefMilitaryUnitNeed(founder.Commodity,500_000UL),new SuefMilitaryUnitNeed(cargo,200_000UL),new SuefMilitaryUnitNeed(FoundationElectricityCommodity.Item,50UL)}),
            new SuefMilitaryUnitDefinition(2U,SuefIndustrialFamily.HeavyLand,1UL,2UL,
                new[]{new SuefMilitaryUnitNeed(cargo,1_000_000UL)})},new SuefCapitalDegradationResponse.Inertia(1UL,10UL),groundEffortUnitsPerTurn:10U,combat:new SuefMilitaryCombatPolicy(250_000U,Array.Empty<SuefMilitaryHostilePair>()));
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:game.Session.CurrentProvider.PrimaryProduction,purchasedGrowth:rules.Growth,
            inventoryDemand:rules.InventoryDemand,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:territorial,
            electrical:energy,industrialWorkMoneyMicro:2UL,industrialMaintenance:maintenance,industrialEffects:effectsEnabled?effects:null,militaryUnits:military?militaryPolicy:null);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var moves=Array.Empty<SuefFounderStep>();
        var order=new SuefIndustrialFundingOrder(owner,node,family,3UL);
        var work=new SuefIndustrialWorkOrder(second.Id,1UL);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,industrialFunding:new[]{order}));
        Assert.Equal(0UL,session.Current.Revision);
        var first=session.Advance(moves);
        Assert.Empty(first.State.Treasury.SuefIndustrialProjects);
        Assert.DoesNotContain(first.Sustainability!.Materials,m=>m.Asset.Industry.HasValue);
        Assert.True(first.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(3UL));
        Assert.Throws<ArgumentException>(()=>session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work,work}));
        Assert.Throws<ArgumentException>(()=>session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work},
            electricalWork:new[]{new SuefElectricalWorkOrder(second.Id,1UL,null)}));
        Assert.Throws<ArgumentException>(()=>session.Advance(moves,industrialFunding:new[]{order with {Owner=new CivilizationId(999UL)}}));
        Assert.Same(first.State,session.Current);
        var player=military?new SuefPlayerSession(session,owner,Array.Empty<SuefAiGrowthRequest>()):null;
        if(player is not null)
        {
            Assert.Empty(player.MilitaryIndustryCapacity());
            Assert.Equal(order,player.MilitaryIndustryFundingForUnit(node,1U,3UL));
            Assert.Throws<ArgumentException>(()=>player.MilitaryIndustryFundingForUnit(node,999U,3UL));
            Assert.Same(first.State,session.Current);
            Assert.Throws<ArgumentException>(()=>player.AdvanceWithMilitaryIndustryOrders(
                new[]{order with {Family=SuefIndustrialFamily.Metallurgy}},new[]{work}));
            Assert.Same(first.State,session.Current);
        }
        var pending=player is null?session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work}):
            player.AdvanceWithMilitaryIndustryOrders(new[]{order},new[]{work}).Publication;
        if(player is not null)
        {
            Assert.Empty(player.MilitaryIndustryCapacity());
            Assert.Throws<InvalidOperationException>(()=>player.AdvanceWithMilitaryPurchase(node,founder.CellId,1U));
            Assert.Same(pending.State,session.Current);
        }
        var pendingView=new SuefPlayerSession(session,owner,Array.Empty<SuefAiGrowthRequest>()).Map(1L);
        Assert.Contains(pendingView.IndustrialAssets,a=>a.Node==node&&a.Family==family&&a.Phase==SuefInfrastructurePhase.Funded);
        Assert.DoesNotContain(pendingView.IndustrialAssets,a=>a.Phase==SuefInfrastructurePhase.Active);
        var project=Assert.Single(pending.State.Treasury.SuefIndustrialProjects);
        Assert.False(project.Activated);
        Assert.DoesNotContain(pending.Sustainability!.Materials,m=>m.Asset.Industry.HasValue);
        Assert.Equal(1_500_000UL,project.RequiredWorkMicro);
        Assert.Equal(1_000_000UL,project.CompletedWorkMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled-
            first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var slice=Assert.Single(pending.Witness.Timeline,s=>s.Worker==second.Id);
        Assert.Equal(1UL,slice.IndustrialProjectId);
        Assert.Equal(PhysicalWorkerActivity.Other,slice.Activity);
        Assert.Equal(1_000_000U,slice.DurationMicro);
        Assert.Equal(1000UL,Assert.Single(pending.Witness.Electrical!.Close.Receipts).Demand.Demand.RequestedMicro);
        var commissioned=player is null?session.Advance(moves,industrialWork:new[]{work}):
            player.AdvanceWithMilitaryIndustryOrders(Array.Empty<SuefIndustrialFundingOrder>(),new[]{work}).Publication;
        var commissionedView=new SuefPlayerSession(session,owner,Array.Empty<SuefAiGrowthRequest>()).Map(1L);
        Assert.Contains(commissionedView.IndustrialAssets,a=>a.Node==node&&a.Family==family&&a.Phase==SuefInfrastructurePhase.Active&&a.IsMilitary==military);
        if(player is not null)
        {
            var capacity=Assert.Single(player.MilitaryIndustryCapacity());
            Assert.Equal(family,capacity.Family);Assert.Equal(new BigInteger(3),capacity.SurvivingMoneyMicro);
            // Independent branch verifies purchase without changing the
            // original construction/maintenance scenario.
            using var beforePurchase=new MemoryStream();
            SuefEconomicReplayArchive.Write(beforePurchase,session);beforePurchase.Position=0;
            var militarySession=SuefEconomicReplayArchive.Read(beforePurchase,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var militaryPlayer=new SuefPlayerSession(militarySession,owner,Array.Empty<SuefAiGrowthRequest>());
            var opening=militarySession.Current;
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMilitaryPurchase(node,founder.CellId,2U));
            var foreignProvince=game.Geography.Boards.First(b=>!b.Value.Contains(node.FineStrategicCellId)).Key;
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMilitaryPurchase(node,foreignProvince,1U));
            Assert.Same(opening,militarySession.Current);
            var acquired=militaryPlayer.AdvanceWithMilitaryPurchase(node,founder.CellId,1U).Publication;
            var unit=Assert.Single(militaryPlayer.OwnMilitaryUnits());
            Assert.Equal(1U,unit.UnitType);Assert.Equal(family,unit.Family!.Value);
            var figure=Assert.Single(militaryPlayer.Map(1L).MilitaryUnits);
            Assert.Equal(unit.Id,figure.Unit);Assert.Equal(unit.TacticalTile!.Value,figure.Tile);Assert.Equal(1U,figure.OwnType);Assert.Equal(SuefMilitaryFigureKind.Infantry,figure.Kind);
            Assert.Equal(node,unit.TacticalTile!.Value);Assert.Equal(founder.CellId,unit.StrategicCellId);
            Assert.Equal(opening.Workers.Workers.ToArray(),acquired.State.Workers.Workers.ToArray());
            Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(1UL),acquired.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
            Assert.Equal(opening.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,acquired.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
            Assert.Equal(CanonicalWorldStateHasher.SuefIndependentMilitaryFormatVersion,acquired.Hash.FormatVersion);
            var needs=militaryPolicy.Project(acquired.State);
            Assert.Equal(3,needs.Count);
            Assert.Empty(acquired.Witness.MilitaryDemand);
            Assert.Equal(MilitaryUnitRuntimeState.FullIntegrityMicro,unit.IntegrityMicro);
            Assert.Equal(BigInteger.Zero,unit.IntegrityResidual);
            Assert.All(needs,n=>{Assert.Equal(node,n.Node);Assert.Equal(founder.CellId,n.Province);Assert.Equal(unit.Id,n.Unit);});
            Assert.Equal(500_000UL,needs.Single(n=>n.Item==founder.Commodity).DemandMicro);
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMilitaryPurchase(node,founder.CellId,1U));
            Assert.Same(acquired.State,militarySession.Current);
            var pathsForMilitary=militarySession.CaptureMultiOwnerTerritorialPaths(16,1024L,10_000_000L);
            var forecastForMilitary=SuefMultiOwnerTerritorialBaseline.Compare(militarySession,pathsForMilitary,1024,100_000L);
            var continued=militaryPlayer.AdvanceWithReceipt().Publication;
            Assert.Single(continued.State.Warfare.Units);
            Assert.Equal(needs.ToArray(),continued.Witness.MilitaryDemand.ToArray());
            Assert.Equal(forecastForMilitary.Inputs.DemandByCivilization.ToArray(),continued.Witness.Demand.ToArray());
            Assert.Equal(forecastForMilitary.Inputs.SupplyLots.ToArray(),continued.Witness.Supply.ToArray());
            var food=continued.Maintenance!.Buckets.Single(b=>b.Owner==owner && b.Node==node && b.Item==founder.Commodity);
            var militaryShare=Assert.Single(food.Shares,s=>s.Asset.MilitaryUnit==unit.Id);
            Assert.Equal(500_000UL,militaryShare.Asset.DemandMicro);
            Assert.True(militaryShare.MaintainedNumerator>BigInteger.Zero);
            var actualMilitaryFood=(ulong)((UInt128)food.Market.ReceivedMicro*militaryShare.Asset.DemandMicro/food.Market.DemandMicro);
            Assert.True(actualMilitaryFood>0UL);
            var efficiency=continued.State.HumanEfficiency!;
            var nutrition=continued.ReadNutrition(efficiency.SubsistenceMicroPerWholeGood,efficiency.BetaNumerator,efficiency.BetaDenominator);
            Assert.Equal(food.Market.ReceivedMicro-actualMilitaryFood,nutrition.Intake.Where(i=>i.Commodity==founder.Commodity)
                .Aggregate(0UL,(sum,i)=>checked(sum+i.ConsumedMicro)));
            var militaryMaterials=continued.Sustainability!.Materials.Where(m=>m.Asset.MilitaryUnit==unit.Id).ToArray();
            Assert.Equal(3,militaryMaterials.Length);
            Assert.Equal(new BigInteger(50),militaryMaterials.Single(m=>m.Item==FoundationElectricityCommodity.Item).DemandMicro);
            Assert.Equal(new BigInteger(200_000),militaryMaterials.Single(m=>m.Item==cargo).DemandMicro);
            var response=SuefCapitalDegradationResponse.Evaluate(militaryMaterials,militaryMaterials.Select(m=>new SuefCapitalDegradationResponse.Weight(m.Item,1UL)));
            var lossStep=SuefCapitalDegradationResponse.Advance(unit.IntegrityMicro,response,militaryPolicy.LossInertia!);
            var damaged=Assert.Single(continued.State.Warfare.Units);
            Assert.Equal(lossStep.SurvivingCapitalMicro,damaged.IntegrityMicro);
            Assert.True(damaged.IntegrityMicro<unit.IntegrityMicro);
            Assert.Equal(lossStep.Residual.Numerator,damaged.IntegrityResidual);
            Assert.Equal(unit.AcquisitionMoneyMicro,damaged.AcquisitionMoneyMicro);
            Assert.Equal(CanonicalWorldStateHasher.SuefMilitaryIntegrityFormatVersion,continued.Hash.FormatVersion);
            Assert.Equal(acquired.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled,
                continued.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
            Assert.Throws<InvalidOperationException>(()=>continued.State.PublishVerifiedSuefMilitaryLoss(new[]{unit}));
            var gridShare=Assert.Single(continued.Maintenance.IndustrialElectricityShares,s=>s.Asset.MilitaryUnit==unit.Id);
            Assert.Equal(50UL,gridShare.Asset.DemandMicro);
            var totalBurden=continued.Maintenance.Buckets.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled)+
                continued.Witness.Electrical!.Close.Finances.Single().BurdenScaled;
            Assert.Equal(totalBurden,continued.State.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled-
                acquired.State.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled);
            using var militaryArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(militaryArchive,militarySession);militaryArchive.Position=0;
            var replay=SuefEconomicReplayArchive.Read(militaryArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(continued.Hash,replay.LatestAccepted!.Hash);
            Assert.Equal(needs.ToArray(),militaryPolicy.Project(replay.Current).ToArray());
            var restoredUnit=Assert.Single(replay.Current.Warfare.Units);
            Assert.Equal(damaged.IntegrityMicro,restoredUnit.IntegrityMicro);
            Assert.Equal(damaged.IntegrityResidual,restoredUnit.IntegrityResidual);
            Assert.Equal(militaryPlayer.AdvanceWithReceipt().Publication.Hash,replay.Advance(moves).Hash);
            var crossing=militarySession.KnownGroundCrossings(owner).First(c=>c.A==node || c.B==node);
            var target=crossing.A==node?crossing.B:crossing.A;
            var beforeMove=militarySession.Current;
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMilitaryMove(unit.Id,target,node));
            Assert.Same(beforeMove,militarySession.Current);
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMilitaryEngagement(unit.Id,unit.Id));
            Assert.Same(beforeMove,militarySession.Current);
            var moved=militaryPlayer.AdvanceWithMilitaryMove(unit.Id,node,target).Publication;
            var arrived=Assert.Single(militaryPlayer.OwnMilitaryUnits());
            Assert.Equal(unit.Id,arrived.Id);
            Assert.Equal(target,arrived.TacticalTile!.Value);
            Assert.Equal(game.Geography.Boards[founder.CellId].Contains(target.FineStrategicCellId)?founder.CellId:
                game.Geography.Boards.Where(b=>b.Value.Contains(target.FineStrategicCellId)).OrderBy(b=>b.Key.Value).First().Key,arrived.StrategicCellId);
            Assert.Equal(unit.AcquisitionMoneyMicro,arrived.AcquisitionMoneyMicro);
            Assert.Equal(beforeMove.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled,moved.State.Treasury.Get(owner).TotalSuefMilitaryPurchaseDebitsScaled);
            Assert.Single(moved.Witness.MilitaryMoves);
            foreach(var need in needs)
            {
                var portions=moved.Witness.MilitaryDemand.Where(d=>d.Item==need.Item).ToArray();
                Assert.Equal(need.DemandMicro,portions.Aggregate(0UL,(sum,d)=>checked(sum+d.DemandMicro)));
                Assert.Equal(2,portions.Length);
                Assert.Contains(portions,d=>d.Node==node && d.Province==founder.CellId);
                Assert.Contains(portions,d=>d.Node==target && d.Province==arrived.StrategicCellId);
            }
            Assert.Equal(moved.Hash,replay.Advance(moves,militaryMoves:new[]{new SuefMilitaryMoveOrder(owner,unit.Id,node,target)}).Hash);
            using var movementArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(movementArchive,militarySession);movementArchive.Position=0;
            var movementReplay=SuefEconomicReplayArchive.Read(movementArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(moved.Hash,movementReplay.LatestAccepted!.Hash);
            Assert.All(militaryPolicy.Project(movementReplay.Current),d=>Assert.Equal(target,d.Node));
        }
        Assert.True(Assert.Single(commissioned.State.Treasury.SuefIndustrialProjects).Activated);
        Assert.Equal(pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled,
            commissioned.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var slices=commissioned.Witness.Timeline.Where(s=>s.Worker==second.Id).ToArray();
        Assert.Equal(2,slices.Length);
        Assert.Equal(500_000U,slices[0].DurationMicro);
        Assert.Equal(1UL,slices[0].IndustrialProjectId);
        Assert.Equal(500_000U,slices[1].DurationMicro);
        Assert.Equal(PhysicalWorkerActivity.Producing,slices[1].Activity);
        Assert.Equal(1500UL,Assert.Single(commissioned.Witness.Electrical!.Close.Receipts).Demand.Demand.RequestedMicro);
        Assert.Equal(CanonicalWorldStateHasher.SuefIndustrialCapitalFormatVersion,commissioned.Hash.FormatVersion);
        Assert.DoesNotContain(commissioned.Sustainability!.Materials,m=>m.Asset.Industry.HasValue);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,industrialWork:new[]{work}));
        Assert.Same(commissioned.State,session.Current);
        // Commission a real solar plant and reassign one worker to a
        // naturally available maintenance good. Industry consumes its fixed
        // basket even when neither worker is engaged in industrial work.
        var suppliedCargo=session.Advance(moves,
            occupationOrders:new[]{new SuefLocalOccupationOrder(owner,founder.Id,node,occupation,cargo)},
            electricalFunding:new[]{new SuefElectricalFundingOrder(owner,node,null,FoundationGeneratorFamily.Solar,1UL)},
            electricalWork:new[]{new SuefElectricalWorkOrder(second.Id,1UL,null)});
        var share=Assert.Single(suppliedCargo.Maintenance!.Buckets.SelectMany(b=>b.Shares),
            s=>s.Asset.Industry==family);
        Assert.Equal(3UL,share.Asset.DemandMicro);
        Assert.True(share.MaintainedNumerator>BigInteger.Zero);
        Assert.True(share.BurdenNumerator>BigInteger.Zero);
        var power=Assert.Single(suppliedCargo.Maintenance.IndustrialElectricityShares);
        Assert.Equal(300UL,power.Asset.DemandMicro);
        Assert.Equal(BigInteger.Zero,power.MaintainedNumerator);
        Assert.Equal(1800UL,Assert.Single(suppliedCargo.Witness.Electrical!.Close.Receipts).Demand.Demand.RequestedMicro);
        var prior=Assert.Single(suppliedCargo.State.Treasury.SuefIndustrialProjects);
        ulong expectedPower=prior.SurvivingMoneyMicro*100UL;
        Assert.True(expectedPower>0UL);
        if(effectsEnabled)
        {
            Assert.True(prior.LostMoneyMicro>0UL || prior.LossResidual>BigInteger.Zero);
            Assert.Equal(CanonicalWorldStateHasher.SuefIndustrialLossFormatVersion,suppliedCargo.Hash.FormatVersion);
        }
        else Assert.Equal(3UL,prior.SurvivingMoneyMicro);
        var paths=session.CaptureMultiOwnerTerritorialPaths(16,1024L,10_000_000L);
        var forecast=SuefMultiOwnerTerritorialBaseline.Compare(session,paths,1024,100_000L);
        Assert.Same(suppliedCargo.State,session.Current);
        var active=session.Advance(moves);
        Assert.Equal(active.Witness.Supply.ToArray(),forecast.Inputs.SupplyLots.ToArray());
        Assert.Equal(active.Witness.Demand.ToArray(),forecast.Inputs.DemandByCivilization.ToArray());
        power=Assert.Single(active.Maintenance!.IndustrialElectricityShares);
        Assert.Equal(expectedPower,power.Asset.DemandMicro);
        Assert.Equal(2000UL+expectedPower,power.Denominator);
        if(effectsEnabled)
        {
            var baseline=FoundationTemporalEconomicTurnProjector.ProjectPersistent(suppliedCargo.State,
                active.Witness.Timeline,rules.Settlement.Demand,suefProduction:primary,territorial:territorial);
            var ordinary=Assert.Single(baseline.Production,p=>p.Worker==second.Id);
            var enhanced=Assert.Single(active.Witness.Supply,p=>p.Commodity==second.Commodity);
            if(military)Assert.Equal(ordinary.ProducedMicro,enhanced.CapacityMicroPerTurn);
            else Assert.True(enhanced.CapacityMicroPerTurn>ordinary.ProducedMicro);
            var after=Assert.Single(active.State.Treasury.SuefIndustrialProjects);
            Assert.True(after.LostMoneyMicro>=prior.LostMoneyMicro);
            Assert.True(after.SurvivingMoneyMicro<=prior.SurvivingMoneyMicro);
            Assert.Equal(prior.FundedMoneyMicro,after.FundedMoneyMicro);
        }
        Assert.True(power.MaintainedNumerator>BigInteger.Zero);
        Assert.True(power.UnmetNumerator>BigInteger.Zero);
        var materials=active.Sustainability!.Materials.Where(m=>m.Asset.Industry==family).ToArray();
        Assert.Equal(2,materials.Length);
        Assert.Equal(new BigInteger(expectedPower),materials.Single(m=>m.Item==FoundationElectricityCommodity.Item).DemandMicro);
        var actualBurden=active.Maintenance.Buckets.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.Market.BurdenScaled)+
            active.Witness.Electrical!.Close.Finances.Single().BurdenScaled;
        Assert.Equal(actualBurden,active.State.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled-
            suppliedCargo.State.Treasury.Get(owner).TotalSuefMaintenanceDebitsScaled);
        if(military)
        {
            var remaining=Assert.Single(SuefMilitaryIndustry.Read(active.State.Treasury,owner));
            Assert.Equal(new BigInteger(Assert.Single(active.State.Treasury.SuefIndustrialProjects).SurvivingMoneyMicro),remaining.SurvivingMoneyMicro);
            Assert.Empty(SuefMilitaryIndustry.Read(active.State.Treasury,new CivilizationId(999UL)));
        }
        var report=SuefPlayerEconomicReport.Read(owner,session.Accepted);
        Assert.Equal(new BigInteger(4),report.History[^1].CommissionedCapitalMicro);
        Assert.Equal(new BigInteger(2000UL+expectedPower),report.Commodities.Single(c=>c.Item==FoundationElectricityCommodity.Item).DemandMicro);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(active.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(active.State.Treasury.SuefIndustrialProjects.ToArray(),restored.Current.Treasury.SuefIndustrialProjects.ToArray());
        Assert.Equal(active.Sustainability!.Materials.ToArray(),restored.LatestAccepted!.Sustainability!.Materials.ToArray());
        Assert.Equal(order,Assert.Single(restored.Accepted[1].Witness.IndustrialFunding));
        Assert.Equal(work,Assert.Single(restored.Accepted[2].Witness.IndustrialWork));
        Assert.Equal(session.Advance(moves).Hash,restored.Advance(moves).Hash);
    }
}
