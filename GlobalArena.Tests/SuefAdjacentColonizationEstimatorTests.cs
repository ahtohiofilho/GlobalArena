using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAdjacentColonizationEstimatorTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentColonizationEstimatorTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void NativeFirstCloseConditionalEstimateIsBoundedAndComparedWithExactReference()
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
        var exhausted=session.EstimateAdjacentColonizationFirstClose(step,1L);
        Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,exhausted.Evidence);
        Assert.Null(exhausted.IncrementalOperatingResultScaled);
        var estimate=session.EstimateAdjacentColonizationFirstClose(step,10_000L);
        Assert.Equal(SuefAdjacentEstimateEvidence.CompleteConditional,estimate.Evidence);
        Assert.Equal(400_000UL,estimate.CrossingDurationMicro);
        Assert.Equal(20,estimate.Stay!.Commodities.Count);
        Assert.Equal(20,estimate.Expand!.Commodities.Count);
        Assert.True(estimate.Stay.SearchComparisons+estimate.Expand.SearchComparisons<=estimate.ComparisonBound);
        foreach(var row in estimate.Expand.Commodities)
        {
            Assert.Equal(row.Input.OriginSupplyMicro+row.Input.DestinationSupplyMicro,
                row.OriginReceivedMicro+row.DestinationReceivedMicro);
            Assert.True(row.OriginToDestinationMicro==0UL || row.DestinationToOriginMicro==0UL);
        }
        var exact=session.CompareAdjacentColonization(step,1);
        var actual=exact.IncrementalOperatingResultScaled;
        var predicted=estimate.IncrementalOperatingResultScaled!.Value;
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        _output.WriteLine($"J6C4E1 RESULT seed=20261013 estimated_scaled={predicted} actual_scaled={actual} signed_error_scaled={predicted-actual} direct_half_micro={estimate.DirectRateHalfMicro} comparisons={estimate.Stay.SearchComparisons+estimate.Expand.SearchComparisons} bound={estimate.ComparisonBound} unchanged=true");
    }

    [Fact]
    public void TwoNodeClearingPreservesGoodsMaintenanceAndHalfMicroFreight()
    {
        var item=new CommodityId(3U);
        var row=new SuefTwoNodeCommodityInput(item,1_000_000UL,1_000_000UL,2_000_000UL,0UL);
        var free=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeCommodityEstimator.Evaluate(row,0UL,100U));
        Assert.Equal(1_000_000UL,free.OriginReceivedMicro);
        Assert.Equal(1_000_000UL,free.DestinationReceivedMicro);
        Assert.Equal(BigInteger.Zero,free.OperatingResultScaled);
        var paid=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeCommodityEstimator.Evaluate(row,500_001UL,100U));
        Assert.InRange(paid.DestinationReceivedMicro,1UL,999_999UL);
        Assert.Equal(2_000_000UL,paid.OriginReceivedMicro+paid.DestinationReceivedMicro);
        Assert.Equal((BigInteger)paid.OriginToDestinationMicro*500_001UL*5_000U,paid.FreightScaled);
        Assert.Equal(row.DestinationDemandMicro-paid.DestinationReceivedMicro,paid.DestinationMaintenance.UnmetMicro);
        Assert.Equal(paid.OriginReceivedMicro-row.OriginDemandMicro,paid.OriginMaintenance.ExcessMicro);
        Assert.InRange(paid.SearchComparisons,1,64);
        var reverse=Assert.IsType<SuefTwoNodeCommodityEstimate>(SuefTwoNodeCommodityEstimator.Evaluate(
            row with {OriginSupplyMicro=0UL,DestinationSupplyMicro=2_000_000UL},500_001UL,100U));
        Assert.InRange(BigInteger.Abs((BigInteger)paid.DestinationReceivedMicro-reverse.OriginReceivedMicro),BigInteger.Zero,BigInteger.One);
        Assert.Null(SuefTwoNodeCommodityEstimator.Evaluate(row with {OriginDemandMicro=0UL,DestinationDemandMicro=0UL},0UL,100U));
        Assert.Null(SuefTwoNodeCommodityEstimator.Evaluate(row with {OriginDemandMicro=0UL},10_000_000UL,100U));
    }
}
