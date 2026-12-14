using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefAdjacentColonizationTrajectoryTests
{
    private readonly ITestOutputHelper _output;
    public SuefAdjacentColonizationTrajectoryTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void NativeFourCloseTrajectoryCarriesNutritionAndReportsErrorAgainstExactReference()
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
        Assert.Throws<ArgumentOutOfRangeException>(()=>session.EstimateAdjacentColonizationTrajectory(step,9,100_000L));
        var insufficient=session.EstimateAdjacentColonizationTrajectory(step,4,2_560L);
        Assert.Equal(SuefAdjacentEstimateEvidence.WorkBudgetExceeded,insufficient.Evidence);
        Assert.Null(insufficient.IncrementalOperatingResultScaled);
        var reading=session.EstimateAdjacentColonizationTrajectory(step,4,100_000L);
        Assert.Equal(SuefAdjacentEstimateEvidence.CompleteConditional,reading.Evidence);
        Assert.Equal(10_240L,reading.ComparisonBound);
        var stay=reading.Stay!;var expand=reading.Expand!;
        Assert.Equal(4,stay.Turns.Count);Assert.Equal(4,expand.Turns.Count);
        Assert.True(stay.SearchComparisons+expand.SearchComparisons<=reading.ComparisonBound);
        var first=expand.Turns[0].Workers.Single(w=>w.Worker==colonist.Id);
        Assert.Equal(400_000UL,first.OriginPresenceMicro);
        Assert.Equal(600_000UL,first.DestinationPresenceMicro);
        Assert.Equal(600_000UL,first.ProductiveTimeMicro);
        foreach(var arm in new[]{stay,expand})
        {
            foreach(var turn in arm.Turns)
            {
                Assert.All(turn.Workers,w=>Assert.Equal(1_000_000UL,w.OriginPresenceMicro+w.DestinationPresenceMicro));
                foreach(var row in turn.Market.Commodities)
                    Assert.Equal(row.Input.OriginSupplyMicro+row.Input.DestinationSupplyMicro,
                        row.OriginReceivedMicro+row.DestinationReceivedMicro);
            }
            for(int i=1;i<arm.Turns.Count;i++)
                foreach(var w in arm.Turns[i].Workers)
                    Assert.Equal(arm.Turns[i-1].Workers.Single(p=>p.Worker==w.Worker).ClosingEfficiencyMicro,
                        w.OpeningEfficiencyMicro);
        }
        Assert.All(expand.Turns.Skip(1),turn=>
        {
            var w=turn.Workers.Single(p=>p.Worker==colonist.Id);
            Assert.Equal(0UL,w.OriginPresenceMicro);Assert.Equal(1_000_000UL,w.DestinationPresenceMicro);
            Assert.Equal(1_000_000UL,w.ProductiveTimeMicro);Assert.Equal(0UL,turn.RemainingTravelMicro);
        });
        var single=session.EstimateAdjacentColonizationFirstClose(step,2_560L);
        Assert.Equal(single.IncrementalOperatingResultScaled,reading.FirstClose().IncrementalOperatingResultScaled);
        // Independently replay the exact reference only in the test.
        var exact=session.CompareAdjacentColonization(step,4);
        var predicted=reading.IncrementalOperatingResultScaled!.Value;
        var actual=exact.IncrementalOperatingResultScaled;
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        _output.WriteLine($"J6C4E2 RESULT seed=20261013 turns=4 estimated_scaled={predicted} actual_scaled={actual} signed_error_scaled={predicted-actual} comparisons={stay.SearchComparisons+expand.SearchComparisons} bound={reading.ComparisonBound} first_delta_scaled={single.IncrementalOperatingResultScaled} unchanged=true nutrition_feedback=true");
    }
}
