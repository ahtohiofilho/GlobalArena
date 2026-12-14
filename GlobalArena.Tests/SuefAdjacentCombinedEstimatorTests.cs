using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAdjacentCombinedEstimatorTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentCombinedEstimatorTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void CombinedTrajectoryUsesSharedReserveIndependentStocksAndAggregateDemand()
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
        int count=session.Accepted.Count;
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(money);
        var cash=opening.Treasury.Get(owner).CashScaled;
        Assert.True(cash>=2*cost);
        var refused=session.EstimateAdjacentColonizationWithCombined(step,builder.Id,target,money,money,
            4,100_000L,cash-cost);
        Assert.Equal(SuefAdjacentEstimateEvidence.InsufficientCash,refused.Evidence);
        Assert.Null(refused.CombinedCashDeltaAgainstStayScaled);
        Assert.Throws<ArgumentException>(()=>session.EstimateAdjacentColonizationWithCombined(
            step,colonist.Id,target,money,money,4,100_000L,BigInteger.Zero));
        var exhausted=session.EstimateAdjacentColonizationWithCombined(step,builder.Id,target,money,money,
            4,15_360L,BigInteger.Zero);
        Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,exhausted.Evidence);
        var reading=session.EstimateAdjacentColonizationWithCombined(step,builder.Id,target,money,money,
            4,100_000L,BigInteger.Zero);
        Assert.Equal(SuefAdjacentEstimateEvidence.CompleteConditional,reading.Evidence);
        Assert.Equal(25_600L,reading.ComparisonBound);
        Assert.True(reading.TotalSearchComparisons<=reading.ComparisonBound);
        Assert.Equal(cost,reading.InvestmentScaled);
        Assert.Equal(cost,reading.ProductiveInvestmentScaled);
        var combined=reading.Combined!;
        Assert.Equal(4,combined.Turns.Count);
        var first=combined.Turns[0];
        Assert.True(first.Activated);Assert.True(first.ProductiveActivated);
        Assert.Equal(100_000UL,first.ConstructionCompletedMicro);
        Assert.Equal(100_000UL,first.ProductiveConstructionCompletedMicro);
        Assert.Equal(0UL,first.OpeningCapitalMicro);Assert.Equal(0UL,first.ProductiveOpeningCapitalMicro);
        Assert.Equal(money,first.ClosingCapitalMicro);Assert.Equal(money,first.ProductiveClosingCapitalMicro);
        Assert.Equal(900_000UL,first.Workers.Single(w=>w.Worker==builder.Id).ProductiveTimeMicro);
        Assert.Equal(500_000UL,first.Workers.Single(w=>w.Worker==colonist.Id).ProductiveTimeMicro);
        Assert.True(first.DirectRateHalfMicro<reading.DirectRateHalfMicro);
        var inventory=session.CurrentProvider.InventoryDemand!;
        var source=FoundationInventoryDemandProjector.Source(target);
        var denominator=2_000_000UL*inventory.IntegrationDenominator;
        for(int i=0;i<4;i++)
        {
            var turn=combined.Turns[i];
            if(i>0)
            {
                Assert.Equal(combined.Turns[i-1].ClosingCapitalMicro,turn.OpeningCapitalMicro);
                Assert.Equal(combined.Turns[i-1].ProductiveClosingCapitalMicro,turn.ProductiveOpeningCapitalMicro);
                Assert.True(turn.ClosingCapitalMicro<=turn.OpeningCapitalMicro);
                Assert.True(turn.ProductiveClosingCapitalMicro<=turn.ProductiveOpeningCapitalMicro);
            }
            var ground=inventory.Integrate(FoundationInventoryDemandSource.GroundLogistics,turn.OpeningCapitalMicro)
                .ToDictionary(r=>r.Commodity,r=>r.Numerator);
            var productive=inventory.Integrate(source,turn.ProductiveOpeningCapitalMicro)
                .ToDictionary(r=>r.Commodity,r=>2*r.Numerator);
            var attributed=turn.InstalledDemand!;
            foreach(var row in turn.Market.Commodities)
            {
                var item=row.Input.Item;
                var bare=reading.Expand!.Turns[i].Market.Commodities.Single(r=>r.Input.Item==item);
                ulong a=checked((ulong)(ground.GetValueOrDefault(item)/denominator));
                ulong b=checked((ulong)((ground.GetValueOrDefault(item)+productive.GetValueOrDefault(item))/denominator));
                Assert.Equal(a,attributed.GroundOrigin.GetValueOrDefault(item));
                Assert.Equal(b,attributed.GroundDestination.GetValueOrDefault(item)+attributed.ProductiveDestination.GetValueOrDefault(item));
                Assert.Equal(a+bare.Input.OriginDemandMicro,row.Input.OriginDemandMicro);
                Assert.Equal(b+bare.Input.DestinationDemandMicro,row.Input.DestinationDemandMicro);
            }
        }
        Assert.Equal(combined.OperatingResultScaled-reading.Stay!.OperatingResultScaled-2*cost,
            reading.CombinedCashDeltaAgainstStayScaled!.Value);
        Assert.Equal(reading.CombinedCashDeltaAgainstBareScaled-reading.LogisticsCashDeltaAgainstBareScaled-
            reading.ProductiveCashDeltaAgainstBareScaled,reading.InteractionScaled);
        var exact=session.CompareAdjacentColonizationWithCombined(step,builder.Id,target,money,money,4,BigInteger.Zero);
        var predicted=reading.CombinedCashDeltaAgainstStayScaled!.Value;
        var actual=exact.IncrementalCashAgainstStayScaled;
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        _output.WriteLine($"J6C4E3C RESULT seed=20261013 turns=4 estimated_scaled={predicted} actual_scaled={actual} signed_error_scaled={predicted-actual} estimate_interaction_scaled={reading.InteractionScaled} actual_interaction_scaled={exact.InteractionScaled} estimate_ground_stock_micro={combined.Turns[^1].ClosingCapitalMicro} actual_ground_stock_micro={exact.Combined[^1].GroundSurvivingMoneyMicro} estimate_productive_stock_micro={combined.Turns[^1].ProductiveClosingCapitalMicro} actual_productive_stock_micro={exact.Combined[^1].ProductiveSurvivingMoneyMicro} comparisons={reading.TotalSearchComparisons} bound={reading.ComparisonBound} unchanged=true");
    }
}
