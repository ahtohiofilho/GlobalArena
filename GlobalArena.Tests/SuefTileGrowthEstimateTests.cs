using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTileGrowthEstimateTests
{
    [Fact]
    public void PurchaseGateRequiresCompletePositiveGrowthValueStrictlyAboveMargin()
    {
        var quote=new FoundationEconomicOpportunityQuote(FoundationEconomicOpportunityKind.DemographicGrowth,
            1UL,1_000_000UL,10,0,20);
        var score=FoundationEconomicOpportunityComparison.Evaluate(quote,2_000_000UL);
        Assert.True(SuefTileGrowthAutomation.Approves(score,9));
        Assert.False(SuefTileGrowthAutomation.Approves(score,10));
        Assert.False(SuefTileGrowthAutomation.Approves(null,0));
        Assert.False(SuefTileGrowthAutomation.Approves(
            FoundationEconomicOpportunityComparison.Evaluate(quote,1_000_000UL),0));
        Assert.False(SuefTileGrowthAutomation.Approves(
            FoundationEconomicOpportunityComparison.Evaluate(quote with {Kind=FoundationEconomicOpportunityKind.ProductiveCapital},2_000_000UL),0));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefTileGrowthAutomation.Approves(score,-1));
    }

    [Fact]
    public void CompleteLotteryWeightAndNativePurchaseUseOrdinaryTerritorialEntry()
    {
        const ulong U=1_000_000UL;
        var template=SuefExperimentalStartup.Candidate(20261013UL,48,2,1U);
        var config=SuefExperimentalStartup.Compose(new SuefExperimentalStartProfile(false,true,true,true),
            template.World,1);
        config=config with {Rules=config.Rules with {
            Production=config.Rules.Production with {CropYieldMicro=6_250_000UL},
            FounderMinimumCropOutputMicro=2_000_000UL}};
        var game=config.Start();var rules=config.Rules;var geography=game.Geography;
        var primary=game.Session.CurrentProvider.PrimaryProduction!;
        var founder=Assert.Single(game.Session.Current.Workers.Workers);
        var owner=founder.Owner;var node=founder.TacticalTileId!.Value;
        var second=new PhysicalWorkerRuntimeRecord(new PhysicalWorkerId(founder.Id.Value+1UL),
            owner,founder.CellId,founder.Commodity,founder.OutputMicroPerTurn,
            PhysicalWorkerActivity.Producing,founder.DemandMultiplierMicro,node,founder.Occupation);
        var genesis=WorldState.SuefGenesisExploration.Create(geography,config.Roster,
            new PhysicalWorkerRuntimeState(new[]{founder,second},true,true),rules.Nutrition);
        // Test-only tiny initial purchase price; earned native cash,
        // ordinary lottery, no subsidy or forced birthplace.
        var price=new SuefPurchasedGrowthPricePolicy(1UL);
        var loss=rules.CapitalLossPolicy!;
        var provider=new SuefBoundNaturalLogistics(geography,rules.Logistics,primaryProduction:primary,
            purchasedGrowth:price,inventoryDemand:rules.InventoryDemand!,
            capitalTrackingInertiaDenominator:loss.Inertia.Denominator,
            capitalLossPreviewPolicy:loss,settleExperimentalMaintenance:true);
        var session=new SuefConsecutiveEconomicSession(genesis,rules.Time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        var commands=Array.Empty<SuefFounderStep>();
        Assert.Equal(SuefAiGrowthEvidence.NoAcceptedClose,session.AssessTileGrowth(owner,8*U,0,2).Evidence);
        session.Advance(commands);
        var opening=session.Current;
        var estimate=session.AssessTileGrowth(owner,8*U,0,2);
        Assert.Equal(SuefAiGrowthEvidence.CompleteConditional,estimate.Evidence);
        Assert.Equal(2,estimate.ParentCount);
        Assert.Equal(2,estimate.Cohorts.Sum(c=>c.ParentCount));
        Assert.Equal((BigInteger?)GlobalArenaMoneyScale.FromMoneyMicro(1UL),estimate.PurchaseCostScaled);
        Assert.Same(opening,session.Current);
        Assert.Empty(session.LatestAccepted!.Witness.GrowthReservations);
        Assert.All(estimate.Cohorts,c=>{Assert.Equal(node,c.Node);Assert.Equal(founder.Commodity,c.Item);});
        var control=session.ForkForDiagnostics().Advance(commands);
        ulong supply=control.Witness.Supply.Where(s=>s.Tile==node&&s.Commodity==founder.Commodity)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.CapacityMicroPerTurn));
        Assert.All(estimate.Cohorts,c=>Assert.Equal(supply,c.BaselineOutputMicro));
        var buckets=session.LatestAccepted!.Maintenance!.Buckets.ToDictionary(b=>(b.Owner,b.Node,b.Item),b=>b.Market);
        Assert.All(estimate.Cohorts,c=>
        {
            Assert.NotEmpty(c.Maintenance);
            foreach(var change in c.Maintenance)
            {
                var observed=buckets.GetValueOrDefault((owner,node,change.Item));
                Assert.Equal(observed,change.Observation);
                BigInteger? expectedCost=observed is null?null:
                    change.DemandChangeMicro*observed.BurdenScaled/observed.DemandMicro;
                Assert.Equal(expectedCost,change.CostScaled);
            }
            Assert.Equal(c.Maintenance.All(m=>m.CostScaled.HasValue),c.AdditionalMaintenanceScaled.HasValue);
        });
        // This occupied single-sector economy has real demand even for
        // unsupplied goods: absence of a price no longer blocks the score.
        Assert.Contains(estimate.Cohorts[0].Maintenance,m=>m.Observation is {MaintainedMicro:0UL,DemandMicro:>0UL});
        Assert.NotNull(estimate.Score);
        if(estimate.ExpectedIncrementalScaled is { } expected)
        {
            Assert.Equal(SuefLocalGrowthSurplus.ExpectedIncrementalSurplus(estimate.Cohorts.Select(
                c=>(c.ParentCount,c.IncrementalResultScaled!.Value))),expected);
            Assert.Equal(expected,estimate.Score!.Quote.IncrementalNetIncomePerTurnScaled);
        }
        else Assert.Null(estimate.Score);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,
            session.AssessTileGrowth(owner,8*U,opening.Treasury.Get(owner).CashScaled,2).Evidence);
        Assert.Throws<InvalidOperationException>(()=>estimate.RequireMatches(session.ForkForDiagnostics()));
        var request=new SuefTileGrowthAutomationRequest(owner,8*U,0,0,2);
        var automatic=session.ForkForDiagnostics();
        var automated=automatic.AdvanceWithTileGrowthAutomation(request,commands);
        Assert.Equal(SuefTerritorialAutomationStatus.Planned,automated.Status);
        Assert.Equal(estimate.Evidence,automated.Evidence);
        Assert.Equal(estimate.ParentCount,automated.ParentCount);
        Assert.Equal(estimate.Cohorts.Count,automated.EvaluatedCohorts);
        Assert.Equal(estimate.Score,automated.Score);
        Assert.Equal(estimate.Improving,automated.SubmittedPurchase);
        var reference=session.ForkForDiagnostics();
        var direct=automated.SubmittedPurchase?reference.AdvanceWithGrowthDrafts(
            new[]{reference.PrepareGrowthDraft(owner).WithQuantity(1UL)},commands):reference.Advance(commands);
        Assert.Equal(direct.Hash,automated.Publication.Hash);
        var disabled=session.ForkForDiagnostics().AdvanceWithTileGrowthAutomation(request with {Enabled=false},commands);
        Assert.Equal(SuefTerritorialAutomationStatus.DisabledScope,disabled.Status);
        Assert.False(disabled.SubmittedPurchase);
        Assert.Equal(control.Hash,disabled.Publication.Hash);
        var reserve=session.ForkForDiagnostics().AdvanceWithTileGrowthAutomation(
            request with {MinimumCashScaled=opening.Treasury.Get(owner).CashScaled},commands);
        Assert.Equal(SuefAiGrowthEvidence.InsufficientCash,reserve.Evidence);
        Assert.False(reserve.SubmittedPurchase);
        Assert.Equal(control.Hash,reserve.Publication.Hash);
        var highMargin=session.ForkForDiagnostics().AdvanceWithTileGrowthAutomation(
            request with {MarginScaled=BigInteger.Pow(10,100)},commands);
        Assert.False(highMargin.SubmittedPurchase);
        Assert.Equal(control.Hash,highMargin.Publication.Hash);
        var manual=session.ForkForDiagnostics().AdvanceWithTileGrowthAutomation(request,commands,
            growthOrders:new[]{new SuefGrowthPurchaseOrder(owner,1UL)});
        Assert.Equal(SuefTerritorialAutomationStatus.ExplicitOrders,manual.Status);
        Assert.False(manual.SubmittedPurchase);
        Assert.Single(manual.Publication.Witness.GrowthReservations);
        Assert.Same(opening,session.Current);
        var birth=session.AdvanceWithGrowthDrafts(new[]{session.PrepareGrowthDraft(owner).WithQuantity(1UL)},commands);
        Assert.Equal(birth.Hash,manual.Publication.Hash);
        Assert.False(estimate.IsCurrent);
        Assert.Throws<InvalidOperationException>(()=>estimate.RequireMatches(session));
        var reservation=Assert.Single(birth.Witness.GrowthReservations);
        Assert.Single(reservation.Parents);
        var child=Assert.Single(birth.State.Workers.Workers,w=>w.Id!=founder.Id&&w.Id!=second.Id);
        Assert.Equal(node,child.TacticalTileId!.Value);
        Assert.DoesNotContain(birth.Witness.Timeline,s=>s.Worker==child.Id);
        var next=session.Advance(commands);
        Assert.Contains(next.Witness.Timeline,s=>s.Worker==child.Id&&s.Activity==PhysicalWorkerActivity.Producing);
        Assert.Equal(founder.Commodity,next.State.Workers.Workers.Single(w=>w.Id==child.Id).Commodity);
        var secondQuote=session.PreviewGrowthBudget(owner).Quote(1UL);
        Assert.Equal(new BigInteger(2),secondQuote.PendingMoneyMicro);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var restored=SuefEconomicReplayArchive.Read(archive,geography,rules.Time,provider,rules.Settlement,rules.Cycle,
            specializeTiles:true,tileProductivity:true);
        Assert.Equal(next.Hash,restored.LatestAccepted!.Hash);
    }
}
