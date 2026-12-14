using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefColonizationProductiveTests
{
    private readonly ITestOutputHelper _output;
    public SuefColonizationProductiveTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void ProductiveAlternativeFundsOnceBuildsAfterArrivalAndMatchesManualNativeCloses()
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
        Assert.Throws<ArgumentException>(()=>session.CompareAdjacentColonizationWithProductive(step,
            new FoundationProductiveTarget(origin,target.Activity),money,4,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>session.CompareAdjacentColonizationWithProductive(step,target,money,4,
            opening.Treasury.Get(owner).CashScaled));
        int count=session.Accepted.Count;
        var reading=session.CompareAdjacentColonizationWithProductive(step,target,money,4,BigInteger.Zero);
        Assert.Equal(accepted.Hash,reading.Bare.OpeningHash);
        Assert.Equal(4,reading.Invested.Count);
        Assert.True(reading.Arrived);
        Assert.True(reading.Activated);
        Assert.Equal(400_000UL,reading.Bare.CrossingDurationMicro);
        Assert.Equal(reading.RequiredWorkMicro,reading.Invested[0].CompletedWorkMicro);
        Assert.True(reading.Invested[0].Activated);
        Assert.Equal(money,reading.Invested[0].SurvivingMoneyMicro);
        Assert.Equal(reading.InvestedOperatingResultScaled-reading.Bare.Stay.OperatingResultScaled-reading.InvestmentScaled,
            reading.IncrementalCashAgainstStayScaled);
        Assert.Equal(reading.InvestedOperatingResultScaled-reading.Bare.Expand.OperatingResultScaled-reading.InvestmentScaled,
            reading.IncrementalCashAgainstBareScaled);
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        ulong id=opening.ProductiveInfrastructure.Projects.Count==0?1UL:
            checked(opening.ProductiveInfrastructure.Projects[^1].Id+1UL);
        for(int i=0;i<4;i++)
        {
            var actual=session.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>(),
                productiveFunding:i==0?new[]{reading.Funding}:Array.Empty<SuefProductiveFundingOrder>(),
                productiveConstruction:i==0?new[]{new FoundationProductiveWorkerAssignment(colonist.Id,id)}:
                    Array.Empty<FoundationProductiveWorkerAssignment>());
            Assert.Equal(reading.Invested[i].Close.Hash,actual.Hash);
            if(i==0)
            {
                var work=Assert.Single(actual.Witness.Timeline,s=>s.Worker==colonist.Id && s.ProductiveProjectId==id);
                Assert.Equal(step.Target,work.Node);
                Assert.Equal(reading.Bare.CrossingDurationMicro,(ulong)work.StartMicro);
                Assert.Equal(reading.RequiredWorkMicro,(ulong)work.DurationMicro);
            }
        }
        Assert.Equal(reading.InvestedClosingCashScaled,session.Current.Treasury.Get(owner).CashScaled);
        _output.WriteLine($"J6C4D2 RESULT seed=20261013 turns=4 activity={target.Activity} investment_scaled={reading.InvestmentScaled} work_micro={reading.RequiredWorkMicro} stay_scaled={reading.Bare.Stay.OperatingResultScaled} bare_scaled={reading.Bare.Expand.OperatingResultScaled} invested_scaled={reading.InvestedOperatingResultScaled} cash_delta_stay_scaled={reading.IncrementalCashAgainstStayScaled} cash_delta_bare_scaled={reading.IncrementalCashAgainstBareScaled} surviving_micro={reading.Invested[^1].SurvivingMoneyMicro} arrived={reading.Arrived} activated={reading.Activated} unchanged=true exact_manual=true");
    }
}
