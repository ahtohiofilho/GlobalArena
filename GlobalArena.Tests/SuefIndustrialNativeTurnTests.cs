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
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:game.Session.CurrentProvider.PrimaryProduction,purchasedGrowth:rules.Growth,
            inventoryDemand:rules.InventoryDemand,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:territorial,
            electrical:energy,industrialWorkMoneyMicro:2UL,industrialMaintenance:maintenance,industrialEffects:effectsEnabled?effects:null,mobilizationCapitalMicro:military?2UL:null);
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
            Assert.Throws<ArgumentException>(()=>player.AdvanceWithMilitaryIndustryOrders(
                new[]{order with {Family=SuefIndustrialFamily.Metallurgy}},new[]{work}));
            Assert.Same(first.State,session.Current);
        }
        var pending=player is null?session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work}):
            player.AdvanceWithMilitaryIndustryOrders(new[]{order},new[]{work}).Publication;
        if(player is not null)
        {
            Assert.Empty(player.MilitaryIndustryCapacity());
            Assert.Throws<InvalidOperationException>(()=>player.AdvanceWithMobilization(second.Id,family));
            Assert.Same(pending.State,session.Current);
        }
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
        if(player is not null)
        {
            var capacity=Assert.Single(player.MilitaryIndustryCapacity());
            Assert.Equal(family,capacity.Family);Assert.Equal(new BigInteger(3),capacity.SurvivingMoneyMicro);
            // Independent continuation of the actual commissioned opening,
            // leaving the existing construction/maintenance fixture intact.
            using var beforeMobilization=new MemoryStream();
            SuefEconomicReplayArchive.Write(beforeMobilization,session);beforeMobilization.Position=0;
            var militarySession=SuefEconomicReplayArchive.Read(beforeMobilization,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            var militaryPlayer=new SuefPlayerSession(militarySession,owner,Array.Empty<SuefAiGrowthRequest>());
            var opening=militarySession.Current;
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMobilization(second.Id,SuefIndustrialFamily.HeavyLand));
            Assert.Same(opening,militarySession.Current);
            var mobilized=militaryPlayer.AdvanceWithMobilization(second.Id,family).Publication;
            var unit=Assert.Single(militaryPlayer.OwnMilitaryUnits());
            Assert.Equal(second.Id,unit.Personnel!.Value);
            Assert.Equal(family,unit.Family!.Value);
            Assert.Equal(node,unit.TacticalTile!.Value);
            Assert.Equal(opening.Workers.Workers.Count,mobilized.State.Workers.Workers.Count);
            Assert.Equal(PhysicalWorkerActivity.Military,mobilized.State.Workers.Workers.Single(w=>w.Id==second.Id).Activity);
            Assert.Equal(PhysicalWorkerActivity.Military,Assert.Single(mobilized.Witness.Timeline,s=>s.Worker==second.Id).Activity);
            Assert.Equal(1300UL,Assert.Single(mobilized.Witness.Electrical!.Close.Receipts).Demand.Demand.RequestedMicro);
            Assert.Equal(CanonicalWorldStateHasher.SuefMobilizationFormatVersion,mobilized.Hash.FormatVersion);
            Assert.Throws<InvalidOperationException>(()=>militaryPlayer.AdvanceWithMobilization(founder.Id,family));
            Assert.Same(mobilized.State,militarySession.Current);
            var sustained=militaryPlayer.AdvanceWithReceipt().Publication;
            Assert.Single(sustained.State.Warfare.Units);
            using var militaryArchive=new MemoryStream();
            SuefEconomicReplayArchive.Write(militaryArchive,militarySession);militaryArchive.Position=0;
            var replay=SuefEconomicReplayArchive.Read(militaryArchive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
            Assert.Equal(sustained.Hash,replay.LatestAccepted!.Hash);
            var replayUnit=Assert.Single(replay.Current.Warfare.Units);
            Assert.Equal(unit.Personnel,replayUnit.Personnel);Assert.Equal(unit.Family,replayUnit.Family);
            Assert.Equal(unit.TacticalTile,replayUnit.TacticalTile);
            Assert.Equal(militaryPlayer.AdvanceWithReceipt().Publication.Hash,replay.Advance(moves).Hash);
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
