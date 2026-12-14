using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAdjacentProductiveEstimatorTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentProductiveEstimatorTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ProductiveTrajectoryRespectsArrivalAndOpeningCapitalAndReportsNativeError()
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
        int count=session.Accepted.Count;
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(money);
        var refused=session.EstimateAdjacentColonizationWithProductive(step,target,money,4,100_000L,
            opening.Treasury.Get(owner).CashScaled);
        Assert.Equal(SuefAdjacentEstimateEvidence.InsufficientCash,refused.Evidence);
        Assert.Null(refused.ProductiveCashDeltaAgainstStayScaled);
        Assert.Throws<ArgumentException>(()=>session.EstimateAdjacentColonizationWithProductive(
            step,new FoundationProductiveTarget(origin,target.Activity),money,4,100_000L,BigInteger.Zero));
        var exhausted=session.EstimateAdjacentColonizationWithProductive(step,target,money,4,10_240L,BigInteger.Zero);
        Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,exhausted.Evidence);
        var reading=session.EstimateAdjacentColonizationWithProductive(step,target,money,4,100_000L,BigInteger.Zero);
        Assert.Equal(SuefAdjacentEstimateEvidence.CompleteConditional,reading.Evidence);
        Assert.Equal(15_360L,reading.ComparisonBound);
        Assert.Equal(cost,reading.ProductiveInvestmentScaled);
        Assert.Null(reading.Logistics);
        var invested=reading.Productive!;
        Assert.Equal(4,invested.Turns.Count);
        var first=invested.Turns[0];
        Assert.True(first.Activated);
        Assert.Equal(100_000UL,first.ConstructionCompletedMicro);
        Assert.Equal(0UL,first.OpeningCapitalMicro);
        Assert.Equal(money,first.ClosingCapitalMicro);
        var colonistFirst=first.Workers.Single(w=>w.Worker==colonist.Id);
        Assert.Equal(400_000UL,colonistFirst.OriginPresenceMicro);
        Assert.Equal(600_000UL,colonistFirst.DestinationPresenceMicro);
        Assert.Equal(500_000UL,colonistFirst.ProductiveTimeMicro);
        Assert.Equal(1_000_000UL,first.Workers.Single(w=>w.Worker==workers[0].Id).ProductiveTimeMicro);
        Assert.Equal(reading.DirectRateHalfMicro,first.DirectRateHalfMicro);
        var natural=primary.QuoteWithCapital(opening,owner,step.Target,colonist.Occupation!.Value,colonist.Commodity).WholeTurnOutput;
        var firstGoods=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(natural,
            colonistFirst.ProductiveTimeMicro,colonistFirst.OpeningEfficiencyMicro));
        Assert.Equal(firstGoods,first.Market.Commodities.Single(r=>r.Input.Item==colonist.Commodity).Input.DestinationSupplyMicro);
        for(int i=1;i<4;i++)
        {
            var turn=invested.Turns[i];
            Assert.Equal(invested.Turns[i-1].ClosingCapitalMicro,turn.OpeningCapitalMicro);
            Assert.True(turn.ClosingCapitalMicro<=turn.OpeningCapitalMicro);
            var person=turn.Workers.Single(w=>w.Worker==colonist.Id);
            Assert.Equal(1_000_000UL,person.ProductiveTimeMicro);
            Assert.Contains(turn.Market.Commodities,row=>
                row.Input.DestinationDemandMicro>reading.Expand!.Turns[i].Market.Commodities.Single(r=>r.Input.Item==row.Input.Item).Input.DestinationDemandMicro);
            Assert.All(turn.Market.Commodities,row=>Assert.Equal(
                reading.Expand!.Turns[i].Market.Commodities.Single(r=>r.Input.Item==row.Input.Item).Input.OriginDemandMicro,
                row.Input.OriginDemandMicro));
            var activityMatches=target.Activity switch
            {
                FoundationProductiveActivity.Agriculture=>colonist.Occupation==PhysicalWorkerOccupation.Agriculture,
                FoundationProductiveActivity.Forestry=>colonist.Occupation==PhysicalWorkerOccupation.Forestry,
                _=>colonist.Occupation==PhysicalWorkerOccupation.Mining
            };
            ulong reference=primary.CapitalReferences().Single(r=>r.Activity==target.Activity && !r.Mineral.HasValue).ConstructionMoneyMicro;
            ulong output=activityMatches?FoundationInfrastructureCapitalResponse.ProjectProductiveOutput(natural,turn.OpeningCapitalMicro,reference):natural;
            var expected=checked((ulong)FoundationRootNutritionFixedPoint.ProjectGoods(output,person.ProductiveTimeMicro,person.OpeningEfficiencyMicro));
            Assert.Equal(expected,turn.Market.Commodities.Single(r=>r.Input.Item==colonist.Commodity).Input.DestinationSupplyMicro);
        }
        Assert.Equal(invested.OperatingResultScaled-reading.Stay!.OperatingResultScaled-cost,reading.ProductiveCashDeltaAgainstStayScaled!.Value);
        Assert.True(reading.Stay.SearchComparisons+reading.Expand!.SearchComparisons+invested.SearchComparisons<=reading.ComparisonBound);
        var exact=session.CompareAdjacentColonizationWithProductive(step,target,money,4,BigInteger.Zero);
        var predicted=reading.ProductiveCashDeltaAgainstStayScaled!.Value;
        var actual=exact.IncrementalCashAgainstStayScaled;
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        _output.WriteLine($"J6C4E3B RESULT seed=20261013 turns=4 activity={target.Activity} estimated_scaled={predicted} actual_scaled={actual} signed_error_scaled={predicted-actual} estimate_stock_micro={invested.Turns[^1].ClosingCapitalMicro} actual_stock_micro={exact.Invested[^1].SurvivingMoneyMicro} comparisons={reading.Stay.SearchComparisons+reading.Expand.SearchComparisons+invested.SearchComparisons} bound={reading.ComparisonBound} unchanged=true");
    }
}
