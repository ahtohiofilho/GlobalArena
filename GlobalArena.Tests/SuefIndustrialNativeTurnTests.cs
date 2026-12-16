using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefIndustrialNativeTurnTests
{
    [Fact]
    public void NativeCalendarFundsBuildsAndReplaysIndustrialCapitalWithActualWorkerTime()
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
        var provider=new SuefBoundNaturalLogistics(game.Geography,rules.Logistics,
            primaryProduction:game.Session.CurrentProvider.PrimaryProduction,purchasedGrowth:rules.Growth,
            inventoryDemand:rules.InventoryDemand,capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true,territorialProduction:territorial,
            electrical:energy,industrialWorkMoneyMicro:2UL);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle);
        var moves=Array.Empty<SuefFounderStep>();
        var order=new SuefIndustrialFundingOrder(owner,node,SuefIndustrialFamily.Metallurgy,3UL);
        var work=new SuefIndustrialWorkOrder(second.Id,1UL);
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,industrialFunding:new[]{order}));
        Assert.Equal(0UL,session.Current.Revision);
        var first=session.Advance(moves);
        Assert.Empty(first.State.Treasury.SuefIndustrialProjects);
        Assert.True(first.State.Treasury.Get(owner).CashScaled>=GlobalArenaMoneyScale.FromMoneyMicro(3UL));
        Assert.Throws<ArgumentException>(()=>session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work,work}));
        Assert.Throws<ArgumentException>(()=>session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work},
            electricalWork:new[]{new SuefElectricalWorkOrder(second.Id,1UL,null)}));
        Assert.Throws<ArgumentException>(()=>session.Advance(moves,industrialFunding:new[]{order with {Owner=new CivilizationId(999UL)}}));
        Assert.Same(first.State,session.Current);
        var pending=session.Advance(moves,industrialFunding:new[]{order},industrialWork:new[]{work});
        var project=Assert.Single(pending.State.Treasury.SuefIndustrialProjects);
        Assert.False(project.Activated);
        Assert.Equal(1_500_000UL,project.RequiredWorkMicro);
        Assert.Equal(1_000_000UL,project.CompletedWorkMicro);
        Assert.Equal(GlobalArenaMoneyScale.FromMoneyMicro(3UL),pending.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled-
            first.State.Treasury.Get(owner).TotalInfrastructureInvestmentScaled);
        var slice=Assert.Single(pending.Witness.Timeline.Where(s=>s.Worker==second.Id));
        Assert.Equal(1UL,slice.IndustrialProjectId);
        Assert.Equal(PhysicalWorkerActivity.Other,slice.Activity);
        Assert.Equal(1_000_000U,slice.DurationMicro);
        Assert.Equal(1000UL,Assert.Single(pending.Witness.Electrical!.Close.Receipts).Demand.Demand.RequestedMicro);
        var commissioned=session.Advance(moves,industrialWork:new[]{work});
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
        Assert.Throws<InvalidOperationException>(()=>session.Advance(moves,industrialWork:new[]{work}));
        Assert.Same(commissioned.State,session.Current);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,game.Geography,rules.Time,provider,rules.Settlement,rules.Cycle);
        Assert.Equal(commissioned.Hash,restored.LatestAccepted!.Hash);
        Assert.Equal(commissioned.State.Treasury.SuefIndustrialProjects.ToArray(),restored.Current.Treasury.SuefIndustrialProjects.ToArray());
        Assert.Equal(order,Assert.Single(restored.Accepted[1].Witness.IndustrialFunding));
        Assert.Equal(work,Assert.Single(restored.Accepted[2].Witness.IndustrialWork));
        Assert.Equal(session.Advance(moves).Hash,restored.Advance(moves).Hash);
    }
}
