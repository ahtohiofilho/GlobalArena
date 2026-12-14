using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAdjacentLogisticsEstimatorTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentLogisticsEstimatorTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void FundedTrajectoryUsesNativeWorkMaintenanceAndCapitalLossAndReportsError()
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
        int count=session.Accepted.Count;
        const ulong money=100_000UL;
        var builder=workers[0];
        var cost=GlobalArenaMoneyScale.FromMoneyMicro(money);
        var refused=session.EstimateAdjacentColonizationWithLogistics(step,builder.Id,money,4,100_000L,
            opening.Treasury.Get(owner).CashScaled);
        Assert.Equal(SuefAdjacentEstimateEvidence.InsufficientCash,refused.Evidence);
        Assert.Null(refused.LogisticsCashDeltaAgainstStayScaled);
        Assert.Throws<ArgumentException>(()=>session.EstimateAdjacentColonizationWithLogistics(
            step,colonist.Id,money,4,100_000L,BigInteger.Zero));
        var exhausted=session.EstimateAdjacentColonizationWithLogistics(step,builder.Id,money,4,10_240L,BigInteger.Zero);
        Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,exhausted.Evidence);
        var reading=session.EstimateAdjacentColonizationWithLogistics(step,builder.Id,money,4,100_000L,BigInteger.Zero);
        Assert.Equal(SuefAdjacentEstimateEvidence.CompleteConditional,reading.Evidence);
        Assert.Equal(15_360L,reading.ComparisonBound);
        var invested=reading.Logistics!;
        Assert.Equal(4,invested.Turns.Count);
        Assert.Equal(cost,reading.InvestmentScaled);
        var first=invested.Turns[0];
        Assert.True(first.Activated);
        Assert.Equal(100_000UL,first.ConstructionCompletedMicro);
        Assert.Equal(0UL,first.OpeningCapitalMicro);
        Assert.Equal(money,first.ClosingCapitalMicro);
        Assert.Equal(900_000UL,first.Workers.Single(w=>w.Worker==builder.Id).ProductiveTimeMicro);
        Assert.Equal(600_000UL,first.Workers.Single(w=>w.Worker==colonist.Id).ProductiveTimeMicro);
        Assert.True(first.DirectRateHalfMicro<reading.DirectRateHalfMicro);
        for(int i=1;i<4;i++)
        {
            var turn=invested.Turns[i];
            Assert.Equal(invested.Turns[i-1].ClosingCapitalMicro,turn.OpeningCapitalMicro);
            Assert.True(turn.ClosingCapitalMicro<=turn.OpeningCapitalMicro);
            Assert.Equal(1_000_000UL,turn.Workers.Single(w=>w.Worker==builder.Id).ProductiveTimeMicro);
            Assert.True(turn.Market.Commodities.Any(row=>
                row.Input.OriginDemandMicro>reading.Expand!.Turns[i].Market.Commodities.Single(r=>r.Input.Item==row.Input.Item).Input.OriginDemandMicro));
        }
        Assert.Equal(invested.OperatingResultScaled-reading.Stay!.OperatingResultScaled-cost,
            reading.LogisticsCashDeltaAgainstStayScaled!.Value);
        Assert.True(reading.Stay.SearchComparisons+reading.Expand!.SearchComparisons+invested.SearchComparisons<=reading.ComparisonBound);
        var exact=session.CompareAdjacentColonizationWithLogistics(step,builder.Id,money,4,BigInteger.Zero);
        var predicted=reading.LogisticsCashDeltaAgainstStayScaled!.Value;
        var actual=exact.IncrementalCashAgainstStayScaled;
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        _output.WriteLine($"J6C4E3A RESULT seed=20261013 turns=4 estimated_scaled={predicted} actual_scaled={actual} signed_error_scaled={predicted-actual} estimate_stock_micro={invested.Turns[^1].ClosingCapitalMicro} actual_stock_micro={exact.Invested[^1].SurvivingMoneyMicro} comparisons={reading.Stay.SearchComparisons+reading.Expand.SearchComparisons+invested.SearchComparisons} bound={reading.ComparisonBound} unchanged=true");
    }
}
