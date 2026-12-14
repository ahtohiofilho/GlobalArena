using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using Xunit.Abstractions;

namespace GlobalArena.Tests;

public sealed class SuefColonizationLogisticsTests
{
    private readonly ITestOutputHelper _output;
    public SuefColonizationLogisticsTests(ITestOutputHelper output)=>_output=output;

    [Fact]
    public void InvestedNativeAlternativeDebitsOnceAndMatchesActualFundedManualCloses()
    {
        var config=SuefExperimentalStartup.Candidate(20261013UL,48,7,1U);
        var game=config.Start();var session=game.Session;var owner=config.Human;
        for(int i=0;i<5;i++) game.Player.Advance();
        Assert.True(game.Player.TryBuyWorker());
        game.Player.Advance();game.Player.Advance();
        var opening=session.Current;var accepted=session.LatestAccepted!;
        var workers=opening.Workers.Workers.Where(w=>w.Owner==owner).OrderBy(w=>w.Id.Value).ToArray();
        Assert.Equal(2,workers.Length);
        var colonist=workers[1];var builder=workers[0];var origin=colonist.TacticalTileId!.Value;
        Assert.Equal(origin,builder.TacticalTileId!.Value);
        var surface=game.Geography.Surface;var topology=surface.Source.World.PhysicalTopology;
        PhysicalTacticalTileId? target=null;
        foreach(var n in topology.Cells[checked((int)origin.FineStrategicCellId.Value-1)].AdjacentCellIds
            .Where(n=>surface.SurfaceAt(n)==FoundationFineSurfaceKind.Land).OrderBy(n=>n.Value))
        {
            var candidate=new PhysicalTacticalTileId(topology.Parameters,n);
            try { game.Player.QueueMove(colonist.Id,candidate); target=candidate; break; }
            catch(ArgumentException) { }
        }
        Assert.NotNull(target);
        Assert.True(game.Player.CancelMove(colonist.Id));
        var step=new SuefFounderStep(owner,colonist.Id,origin,target!.Value);
        const ulong money=100_000UL;
        Assert.Throws<ArgumentException>(()=>session.CompareAdjacentColonizationWithLogistics(step,colonist.Id,money,4,BigInteger.Zero));
        Assert.Throws<InvalidOperationException>(()=>session.CompareAdjacentColonizationWithLogistics(step,builder.Id,money,4,
            opening.Treasury.Get(owner).CashScaled));
        int count=session.Accepted.Count;
        var reading=session.CompareAdjacentColonizationWithLogistics(step,builder.Id,money,4,BigInteger.Zero);
        Assert.Equal(accepted.Hash,reading.Bare.OpeningHash);
        Assert.Equal(4,reading.Invested.Count);
        Assert.True(reading.Arrived);
        Assert.True(reading.Activated);
        Assert.Equal(reading.RequiredWorkMicro,reading.Invested[0].CompletedWorkMicro);
        Assert.True(reading.Invested[0].Activated);
        Assert.Equal(money,reading.Invested[0].SurvivingMoneyMicro);
        Assert.Equal(reading.InvestedOperatingResultScaled-reading.Bare.Stay.OperatingResultScaled-reading.InvestmentScaled,
            reading.IncrementalCashAgainstStayScaled);
        Assert.Equal(reading.InvestedOperatingResultScaled-reading.Bare.Expand.OperatingResultScaled-reading.InvestmentScaled,
            reading.IncrementalCashAgainstBareScaled);
        Assert.Same(opening,session.Current);Assert.Same(accepted,session.LatestAccepted);
        Assert.Equal(count,session.Accepted.Count);
        ulong id=opening.Constructions.Projects.Count==0?1UL:checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL);
        for(int i=0;i<4;i++)
        {
            var actual=session.Advance(i==0?new[]{step}:Array.Empty<SuefFounderStep>(),
                funding:i==0?new[]{reading.Funding}:Array.Empty<SuefEdgeFundingOrder>(),
                construction:i==0?new[]{new FoundationConstructionWorkerAssignment(builder.Id,id)}:
                    Array.Empty<FoundationConstructionWorkerAssignment>());
            Assert.Equal(reading.Invested[i].Close.Hash,actual.Hash);
        }
        Assert.Equal(reading.InvestedClosingCashScaled,session.Current.Treasury.Get(owner).CashScaled);
        _output.WriteLine($"J6C4D1 RESULT seed=20261013 turns=4 investment_scaled={reading.InvestmentScaled} work_micro={reading.RequiredWorkMicro} stay_scaled={reading.Bare.Stay.OperatingResultScaled} bare_scaled={reading.Bare.Expand.OperatingResultScaled} invested_scaled={reading.InvestedOperatingResultScaled} cash_delta_stay_scaled={reading.IncrementalCashAgainstStayScaled} cash_delta_bare_scaled={reading.IncrementalCashAgainstBareScaled} surviving_micro={reading.Invested[^1].SurvivingMoneyMicro} arrived={reading.Arrived} activated={reading.Activated} unchanged=true exact_manual=true");
    }
}
