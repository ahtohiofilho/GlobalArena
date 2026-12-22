using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRecomposedGrowthAutomationTests
{
    [Fact]
    public void ActualGrowthAutomationUsesCompleteLotteryAndVerifiedPublication()
    {
        const ulong horizon=128_000_000UL;
        var config=SuefExperimentalStartup.MilitaryCandidate(104729UL,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var donor=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},
            SuefPlanetMorphologyLab.Model.CurrentParent);
        var world=SuefPreparedFaultWorld.Prepare(donor,true);var rules=config.Rules;
        var consumers=new SuefPreparedFaultConsumers(world,rules,100_000);
        var founders=SuefNewGame.PlaceFaultFounders(consumers,config.Roster,true,rules.FounderMinimumCropOutputMicro);
        var source=SuefNewGame.ComposeFaultExploration(consumers,founders,config.Roster,rules.Nutrition);
        var provider=consumers.CreateCalendarProvider(enableMaintenance:true,enableGrowth:true);
        var empty=Array.Empty<SuefFounderStep>();
        var opening=SuefRecomposedFirstPublication.Publish(source,empty,rules.Time with {PhysicalGroundEffort=true},
            provider,rules.Settlement,rules.Cycle);
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(rules.Growth.InitialMoneyMicro);
        for(int turn=0;turn<16&&opening.State.Treasury.Accounts.All(a=>a.CashScaled<cost);turn++)
            opening=opening.Advance(empty);
        var owner=opening.State.Treasury.Accounts.OrderByDescending(a=>a.CashScaled).First().Civilization;
        Assert.True(opening.State.Treasury.Get(owner).CashScaled>=cost);
        var hash=opening.Hash;
        var estimate=opening.AssessTileGrowth(owner,horizon,0,16);
        Assert.Equal(SuefAiGrowthEvidence.CompleteConditional,estimate.Evidence);
        Assert.Equal((BigInteger?)cost,estimate.PurchaseCostScaled);
        Assert.Equal(opening.State.Workers.Workers.Count(w=>w.Owner==owner),estimate.ParentCount);
        Assert.Equal(estimate.ParentCount,estimate.Cohorts.Sum(c=>c.ParentCount));
        Assert.NotNull(estimate.Score);
        Assert.Equal(SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(estimate.Cohorts.Select(
            c=>(c.ParentCount,c.IncrementalResultScaled!.Value))),estimate.ExpectedIncrementalScaled!.Value);
        var buckets=opening.Maintenance!.Buckets.ToDictionary(b=>(b.Owner,b.Node,b.Item),b=>b.Market);
        Assert.All(estimate.Cohorts,c=>Assert.All(c.Maintenance,m=>
            Assert.Equal(buckets.GetValueOrDefault((owner,c.Node,m.Item)),m.Observation)));
        var request=new SuefTileGrowthAutomationRequest(owner,horizon,0,0,16);
        var automatic=opening.AdvanceWithTileGrowthAutomation(request,empty);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,automatic.Status);
        Assert.Equal(estimate.Score,automatic.Estimate!.Score);
        Assert.Equal(estimate.Improving,automatic.SubmittedPurchase);
        Assert.Equal(automatic.Publication.Hash,opening.AdvanceWithTileGrowthAutomation(request,empty).Publication.Hash);
        var control=opening.Advance(empty);
        var direct=automatic.SubmittedPurchase?
            opening.Advance(empty,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)}):control;
        Assert.Equal(direct.Hash,automatic.Publication.Hash);
        Assert.Equal(automatic.SubmittedPurchase?1:0,automatic.Publication.GrowthReservations.Count);
        var disabled=opening.AdvanceWithTileGrowthAutomation(request with {Enabled=false},empty);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,disabled.Status);
        Assert.Equal(control.Hash,disabled.Publication.Hash);
        var reserve=opening.AdvanceWithTileGrowthAutomation(
            request with {MinimumCashScaled=opening.State.Treasury.Get(owner).CashScaled},empty);
        Assert.False(reserve.SubmittedPurchase);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,reserve.Estimate!.Evidence);
        Assert.Equal(control.Hash,reserve.Publication.Hash);
        var highMargin=request with {MarginScaled=BigInteger.Pow(10,100)};
        var refused=opening.AdvanceWithTileGrowthAutomation(highMargin,empty);
        Assert.False(refused.SubmittedPurchase);
        Assert.Equal(control.Hash,refused.Publication.Hash);
        var following=refused.Publication.AdvanceWithTileGrowthAutomation(highMargin,empty);
        Assert.False(following.SubmittedPurchase);
        Assert.Equal(following.Triggers==SuefAiGrowthTrigger.None,following.Estimate is null);
        Assert.Equal(refused.Publication.Advance(empty).Hash,following.Publication.Hash);
        var changed=refused.Publication.AdvanceWithTileGrowthAutomation(
            highMargin with {PlanningInputsChanged=true},empty);
        Assert.True(changed.Triggers.HasFlag(SuefAiGrowthTrigger.PlanningInputsChanged));
        var manual=opening.AdvanceWithTileGrowthAutomation(request,empty,
            growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manual.Status);
        Assert.False(manual.SubmittedPurchase);
        Assert.Equal(opening.Advance(empty,growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)}).Hash,
            manual.Publication.Hash);
        Assert.Throws<InvalidOperationException>(()=>estimate.RequireMatches(control));
        Assert.Equal(SuefAiGrowthTrigger.None,SuefAiGrowthEventGate.DetectCore(opening.State,opening.State,
            owner,rules.Growth,0,false,Array.Empty<PhysicalTacticalTileId>()));
        Assert.Equal(hash,opening.Hash);
        Assert.Same(source.Genesis,source.Current);
        Console.WriteLine($"GA_FAULT_GROWTH_AUTO parents={estimate.ParentCount} cohorts={estimate.Cohorts.Count} expected={estimate.ExpectedIncrementalScaled} buy={automatic.SubmittedPurchase} triggers={automatic.Triggers}");
    }
}
