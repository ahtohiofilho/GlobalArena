using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefMatchedColonizationTests
{
    private readonly ITestOutputHelper _output;
    public SuefMatchedColonizationTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void MatchedNativeBranchesDoNotChangeOpeningAndExpansionMatchesActualManualCloses()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();var session=game.Session;var owner=config.Human;
        for(int i=0;i<5;i++) game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();game.Player.Advance();
        var opening=session.Current;var accepted=session.LatestAccepted!;
        var workers=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,workers.Length);
        var worker=workers[1];
        var origin=worker.TacticalTileId!.Value;
        Assert.Equal(origin,workers[0].TacticalTileId!.Value);
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId? target=null;
        foreach(var n in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
        {
            var candidate=new PhysicalTacticalTileId(topology.Parameters,n);
            try { game.Player.QueueMove(worker.Id,candidate); target=candidate; break; }
            catch(ArgumentException) { }
        }
        Assert.NotNull(target);
        Assert.True(game.Player.CancelMove(worker.Id));
        var step=new SuefFounderStep(owner,worker.Id,origin,target!.Value);
        var before=game.Player.CaptureContinuation();
        int count=session.Accepted.Count;
        Assert.Throws<ArgumentOutOfRangeException>(()=>session.CompareAdjacentColonization(step,9));
        Assert.Throws<ArgumentException>(()=>session.CompareAdjacentColonization(step with {Owner=config.Roster.Civilizations.First(c=>c!=owner)},4));
        var reading=session.CompareAdjacentColonization(step,4);
        Assert.Equal(accepted.Hash,reading.OpeningHash);
        Assert.Equal(4,reading.Stay.Turns.Count);Assert.Equal(4,reading.Expand.Turns.Count);
        Assert.All(reading.Stay.Turns,t=>{Assert.Equal(origin,t.WorkerNode!.Value);Assert.False(t.JourneyPending);});
        Assert.Equal(reading.Expand.OperatingResultScaled-reading.Stay.OperatingResultScaled,
            reading.IncrementalOperatingResultScaled);
        Assert.Equal(reading.IncrementalClosingCashScaled,reading.IncrementalOperatingResultScaled);
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        Assert.Equal(before.OpeningHash,game.Player.CaptureContinuation().OpeningHash);
        // Real manual closes use the same native collective kernel without
        // injecting any AI discretionary purchase or movement.
        for(int i=0;i<4;i++)
        {
            var actual=session.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>());
            Assert.Equal(reading.Expand.Turns[i].Hash,actual.Hash);
        }
        Assert.Equal(reading.Expand.ClosingCashScaled,session.Current.Treasury.Get(owner).CashScaled);
        _output.WriteLine($"J6C4C RESULT seed=20261013 turns=4 duration_micro={reading.CrossingDurationMicro} arrived={reading.Arrived} stay_scaled={reading.Stay.OperatingResultScaled} expand_scaled={reading.Expand.OperatingResultScaled} delta_scaled={reading.IncrementalOperatingResultScaled} unchanged=true exact_manual=true");
    }
}
