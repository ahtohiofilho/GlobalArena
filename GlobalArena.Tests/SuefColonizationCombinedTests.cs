using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefColonizationCombinedTests
{
    private readonly ITestOutputHelper _output;
    public SuefColonizationCombinedTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void CombinedAlternativeSharesBudgetAndMatchesNativeManualCloses()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();var session=game.Session;var owner=config.Human;
        for(int i=0;i<5;i++) game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();game.Player.Advance();
        var opening=session.Current;var accepted=session.LatestAccepted!;
        var workers=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,workers.Length);
        var colonist=workers[1];var origin=colonist.TacticalTileId!.Value;
        Assert.Equal(origin,workers[0].TacticalTileId!.Value);
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId? destination=null;
        foreach(var n in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
        {
            var candidate=new PhysicalTacticalTileId(topology.Parameters,n);
            try { game.Player.QueueMove(colonist.Id,candidate); destination=candidate; break; }
            catch(ArgumentException) { }
        }
        Assert.NotNull(destination);
        Assert.True(game.Player.CancelMove(colonist.Id));
        var step=new SuefFounderStep(owner,colonist.Id,origin,destination!.Value);
        var primary=session.CurrentProvider.PrimaryProduction!;
        var target=Enum.GetValues<FoundationProductiveActivity>()
            .Select(a=>new FoundationProductiveTarget(step.Target,a))
            .First(t=>primary.SupportsTarget(t));
        const ulong money=100_000UL;
        var builder=workers[0];
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(money);
        var cash=opening.Treasury.Get(owner).CashScaled;
        Assert.True(cash>=2*cost);
        // Each standalone amount fits, but the pair does not fit this reserve.
        Assert.Throws<InvalidOperationException>(()=>session.CompareAdjacentColonizationWithCombined(
            step,builder.Id,target,money,money,4,cash-cost));
        Assert.Throws<ArgumentException>(()=>session.CompareAdjacentColonizationWithCombined(
            step,colonist.Id,target,money,money,4,BigInteger.Zero));
        int count=session.Accepted.Count;
        var reading=session.CompareAdjacentColonizationWithCombined(step,builder.Id,target,money,money,4,BigInteger.Zero);
        Assert.Same(reading.Logistics.Bare,reading.Productive.Bare);
        Assert.Equal(accepted.Hash,reading.Bare.OpeningHash);
        Assert.Equal(4,reading.Combined.Count);
        Assert.True(reading.Arrived);
        Assert.Equal(2*cost,reading.InvestmentScaled);
        var first=reading.Combined[0];
        Assert.True(first.GroundActivated);Assert.True(first.ProductiveActivated);
        Assert.Equal(reading.Logistics.RequiredWorkMicro,first.GroundCompletedWorkMicro);
        Assert.Equal(reading.Productive.RequiredWorkMicro,first.ProductiveCompletedWorkMicro);
        Assert.Equal(money,first.GroundSurvivingMoneyMicro);
        Assert.Equal(money,first.ProductiveSurvivingMoneyMicro);
        Assert.Equal(reading.OperatingResultScaled-reading.Bare.Stay.OperatingResultScaled-2*cost,
            reading.IncrementalCashAgainstStayScaled);
        Assert.Equal(reading.OperatingResultScaled-reading.Bare.Expand.OperatingResultScaled-2*cost,
            reading.IncrementalCashAgainstBareScaled);
        Assert.Equal(reading.IncrementalCashAgainstBareScaled-reading.Logistics.IncrementalCashAgainstBareScaled-
            reading.Productive.IncrementalCashAgainstBareScaled,reading.InteractionScaled);
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        ulong groundId=opening.Constructions.Projects.Count==0?1UL:
            checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL);
        ulong productiveId=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(opening.ProductiveInfrastructure.Projects[^1].Id+1UL);
        // Exercise actual funded but deliberately unfinished native projects.
        // This fixture supplies a strategy receipt to isolate continuation;
        // it does not assert that the profitability selector chose Combined.
        var carried=session.ForkForDiagnostics();
        var funded=carried.Advance(new[]{step},funding:new[]{reading.Logistics.Funding},
            productiveFunding:new[]{reading.Productive.Funding});
        var execution=new SuefProvincialExpansionInvestmentExecution(
            new SuefProvincialExpansionCombinedReview(SuefProvincialExpansionInvestmentStatus.Promising,reading,20),
            SuefProvincialExpansionStrategy.Combined,funded);
        Assert.False(funded.State.Constructions.Projects.Single(p=>p.Id==groundId).IsActivated);
        Assert.False(funded.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId).IsActivated);
        var paused=carried.PrepareProvincialExpansionContinuation(execution,funded,true);
        Assert.Equal(SuefProvincialExpansionContinuationPlanStatus.Deferred,paused.Status);
        Assert.Empty(paused.Ground);Assert.Empty(paused.Productive);
        var plan=carried.PrepareProvincialExpansionContinuation(execution,funded);
        Assert.Equal(SuefProvincialExpansionContinuationPlanStatus.Ready,plan.Status);
        Assert.Equal(builder.Id,Assert.Single(plan.Ground).Worker);
        Assert.Equal(colonist.Id,Assert.Single(plan.Productive).Worker);
        Assert.Same(funded,carried.LatestAccepted);
        Assert.Equal(count+1,carried.Accepted.Count);
        var resumed=carried.ContinueProvincialExpansionInvestment(execution,funded);
        Assert.Equal(SuefProvincialExpansionContinuationStatus.Advanced,resumed.Status);
        var completed=resumed.Publication!;
        Assert.True(completed.State.Constructions.Projects.Single(p=>p.Id==groundId).IsActivated);
        Assert.True(completed.State.ProductiveInfrastructure.Projects.Single(p=>p.Id==productiveId).IsActivated);
        Assert.Equal(funded.State.Constructions.Projects.Count,completed.State.Constructions.Projects.Count);
        Assert.Equal(funded.State.ProductiveInfrastructure.Projects.Count,completed.State.ProductiveInfrastructure.Projects.Count);
        Assert.Equal(SuefProvincialExpansionContinuationPlanStatus.Complete,
            carried.PrepareProvincialExpansionContinuation(execution,completed).Status);
        Assert.Equal(count+2,carried.Accepted.Count);
        Assert.Same(accepted,session.LatestAccepted);
        for(int i=0;i<4;i++)
        {
            var actual=session.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>(),
                funding:i==0?new[]{reading.Logistics.Funding}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:i==0?new[]{new FoundationConstructionWorkerAssignment(builder.Id,groundId)}:
                    Array.Empty<FoundationConstructionWorkerAssignment>(),
                productiveFunding:i==0?new[]{reading.Productive.Funding}:Array.Empty<SuefProductiveFundingOrder>(),
                productiveConstruction:i==0?new[]{new FoundationProductiveWorkerAssignment(colonist.Id,productiveId)}:
                    Array.Empty<FoundationProductiveWorkerAssignment>());
            Assert.Equal(reading.Combined[i].Close.Hash,actual.Hash);
            if(i==0)
            {
                var work=Assert.Single(actual.Witness.Timeline,s=>s.Worker==colonist.Id && s.ProductiveProjectId==productiveId);
                Assert.Equal(step.Target,work.Node);
                Assert.Equal(reading.Bare.CrossingDurationMicro,(ulong)work.StartMicro);
                Assert.Equal(reading.Productive.RequiredWorkMicro,(ulong)work.DurationMicro);
            }
        }
        Assert.Equal(reading.ClosingCashScaled,session.Current.Treasury.Get(owner).CashScaled);
        _output.WriteLine($"J6C4D3 RESULT seed=20261013 turns=4 investment_scaled={reading.InvestmentScaled} stay_scaled={reading.Bare.Stay.OperatingResultScaled} bare_delta_scaled={reading.Bare.IncrementalClosingCashScaled} logistics_delta_scaled={reading.Logistics.IncrementalCashAgainstStayScaled} productive_delta_scaled={reading.Productive.IncrementalCashAgainstStayScaled} combined_delta_scaled={reading.IncrementalCashAgainstStayScaled} interaction_scaled={reading.InteractionScaled} ground_surviving_micro={reading.Combined[^1].GroundSurvivingMoneyMicro} productive_surviving_micro={reading.Combined[^1].ProductiveSurvivingMoneyMicro} arrived={reading.Arrived} unchanged=true exact_manual=true");
    }
}
