using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCivilPhysicalMovementTests
{
    [Theory]
    [InlineData(5U,false)]
    [InlineData(1U,false)]
    [InlineData(1U,true)]
    public void WorkerUsesSharedPhysicalEffortAndKeepsOriginalDurationAcrossTurns(uint speed,bool flowDependent)
    {
        var candidate=SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,7,continuousGeography:true,
            geographyComparison:flowDependent?SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief,
            differentiatedCargo:flowDependent);
        var config=candidate with {Rules=candidate.Rules with {Time=candidate.Rules.Time with {EffortUnitsPerTurn=speed}}};
        var game=config.Start();
        var session=game.Session;
        session.Advance(Array.Empty<SuefFounderStep>());
        var provider=session.CurrentProvider;
        var time=config.Rules.Time;
        Assert.True(time.PhysicalGroundEffort);
        Assert.Equal(flowDependent,provider.Policy.FlowDependentCrossingEffort);
        var worker=session.Current.Workers.Workers.OrderBy(w=>w.Id.Value)
            .First(w=>session.KnownGroundCrossings(w.Owner).Any(c=>c.A==w.TacticalTileId||c.B==w.TacticalTileId));
        var at=worker.TacticalTileId!.Value;
        var crossing=session.KnownGroundCrossings(worker.Owner)
            .Where(c=>c.A==at||c.B==at)
            .OrderByDescending(c=>provider.PhysicalGroundEffortMicro(c.Edge)).ThenBy(c=>c.Edge.FineStrategicEdgeId.Value).First();
        var next=crossing.A==at?crossing.B:crossing.A;
        var step=new SuefFounderStep(worker.Owner,worker.Id,at,next);
        ulong effort=provider.PhysicalGroundEffortMicro(crossing.Edge);
        Assert.True(effort>1_000_000UL);
        ulong expected=effort/speed+(effort%speed==0UL?0UL:1UL);
        Assert.Equal(expected,time.DurationMicro((99,crossing.Edge),provider));
        Assert.Equal(provider.MilitaryPhysicalEffortMicro(crossing.Edge),effort);
        Assert.Equal(provider.MilitaryUnits!.Environment!.PhysicalDurationMicro(effort,speed,0UL),expected);
        Assert.Equal(new SuefPhysicalCalendarPolicy(speed).DurationMicro(2),
            (time with {PhysicalGroundEffort=false}).DurationMicro((2,crossing.Edge),provider));
        Assert.Throws<InvalidOperationException>(()=>time.DurationMicro((1,crossing.Edge),null));
        var rules=config.Rules;
        Assert.NotEqual(Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(time,provider,rules.Settlement,rules.Cycle)),
            Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(time with {PhysicalGroundEffort=false},provider,rules.Settlement,rules.Cycle)));
        Assert.False(SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,7).Rules.Time.PhysicalGroundEffort);
        using var archive=new MemoryStream();
        SuefEconomicReplayArchive.Write(archive,session);archive.Position=0;
        var replay=config.RestoreAcceptedPrepared(archive,game.Geography).Session;
        var close=session.Advance(new[]{step});
        Assert.Equal(close.Hash,replay.Advance(new[]{step}).Hash);
        ulong remaining=expected;
        int turns=0;
        while(true)
        {
            turns++;
            uint elapsed=checked((uint)Math.Min(remaining,1_000_000UL));
            var events=close.Witness.MotionEvents.Where(e=>e.Step.Worker==worker.Id).ToArray();
            Assert.Equal(2,events.Length);
            Assert.Equal(0U,events[0].AtMicro);
            Assert.Equal(elapsed,events[1].AtMicro);
            remaining-=elapsed;
            var person=close.State.Workers.Workers.Single(w=>w.Id==worker.Id);
            if(remaining==0UL)
            {
                Assert.Equal(SuefCalendarMotionKind.Arrive,events[1].Kind);
                Assert.Equal(next,person.TacticalTileId!.Value);
                Assert.DoesNotContain(close.State.EdgeTravels.Pending,p=>p.Worker==worker.Id);
                break;
            }
            Assert.Equal(SuefCalendarMotionKind.Carry,events[1].Kind);
            Assert.Equal(at,person.TacticalTileId!.Value);
            var pending=Assert.Single(close.State.EdgeTravels.Pending,p=>p.Worker==worker.Id);
            Assert.Equal(expected,pending.OriginalDurationMicro);
            Assert.Equal(remaining,pending.RemainingMicro);
            close=session.Advance(Array.Empty<SuefFounderStep>());
            Assert.Equal(close.Hash,replay.Advance(Array.Empty<SuefFounderStep>()).Hash);
        }
        Assert.Equal((int)((expected+999_999UL)/1_000_000UL),turns);
        if(speed==1U)Assert.True(turns>1);
        Console.WriteLine(FormattableString.Invariant($"GA_CIVGEO01 flow_dependent={flowDependent} speed={speed} effort={effort} duration={expected} turns={turns}"));
    }
}
