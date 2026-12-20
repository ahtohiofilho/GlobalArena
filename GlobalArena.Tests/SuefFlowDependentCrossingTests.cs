using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFlowDependentCrossingTests
{
    [Fact]
    public void RiverResistanceReusesExistingCurveWithoutAddingFixedRiverPenalty()
    {
        var operating=new FoundationNaturalLogisticsCostPreview(250_000UL,0UL,0UL,100_000UL,125_000UL);
        ulong Channel(long q)=>SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(operating.Transverse(q),operating.LandBaseMicro);
        Assert.Equal(0UL,Channel(0L));
        Assert.Equal(800_000UL,Channel(8_000_000L));
        Assert.Equal(1_249_240UL,Channel(16_000_000L));
        Assert.Equal(1_897_824UL,Channel(32_000_000L));
        Assert.True(Channel(100_000_000L)>Channel(32_000_000L));
        ulong Effort(long q)=>SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(250_000UL,250_000UL,0,0,Channel(q));
        Assert.Equal(1_800_000UL,Effort(8_000_000L));
        Assert.Equal(2_000_000UL,SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(250_000UL,250_000UL,0,0,true));
        var environment=new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),1_000_000UL,0U,
            continuousGroundCapital:true,physicalGroundEffort:true);
        Assert.Equal(360_000UL,environment.PhysicalDurationMicro(Effort(8_000_000L),5U,0UL));
        Assert.Equal(180_000UL,environment.PhysicalDurationMicro(Effort(8_000_000L),5U,1_000_000UL));
        Assert.Throws<ArgumentOutOfRangeException>(()=>SuefMilitaryEnvironmentPolicy.ChannelEffortMicro(1UL,0UL));
    }

    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    public void MatchedNativeWorldChangesOnlyCanonicalChannelEffort(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,2,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var game=config.Start();
        var trial=game.Session.CurrentProvider;
        Assert.True(trial.Policy.FlowDependentCrossingEffort);
        var neutral=new SuefBoundNaturalLogistics(game.Geography,trial.Policy with {FlowDependentCrossingEffort=false,RiverLoadCongestion=false});
        var surface=game.Geography.Surface;
        var topology=surface.Source.World.PhysicalTopology;
        var flows=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        var raw=surface.Edges.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        int changed=0,river=0,excluded=0,ordinary=0;
        ulong min=ulong.MaxValue,max=0;
        long minFlow=long.MaxValue,maxFlow=0;
        var types=trial.MilitaryUnits!.Definitions.Where(d=>d.TacticalProfile!.Domain==SuefMilitaryDomain.Land).ToArray();
        var withinTurn=types.ToDictionary(d=>d.Id,d=>0);
        var maximumDuration=types.ToDictionary(d=>d.Id,d=>0UL);
        foreach(var edge in topology.Edges)
        {
            if(!edge.IncidentCellIds.All(c=>surface.SurfaceAt(c)==FoundationFineSurfaceKind.Land))continue;
            var id=new PhysicalTacticalEdgeId(topology.Parameters,edge.Id);
            long q=flows.GetValueOrDefault(edge.Id);
            ulong old=neutral.PhysicalGroundEffortMicro(id),next=trial.PhysicalGroundEffortMicro(id);
            Assert.Equal(neutral.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit,trial.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(neutral.NaturalStock(id).NaturalConstructionCostMoneyMicro,trial.NaturalStock(id).NaturalConstructionCostMoneyMicro);
            if(!flows.ContainsKey(edge.Id))
            {
                ordinary++;
                if(raw.GetValueOrDefault(edge.Id)>0L)excluded++;
                Assert.Equal(old,next);
                foreach(var type in types)
                    Assert.Equal(next,trial.MilitaryLoadedGroundEffortMicro(id,type.TransportLoadMicro,0UL));
                continue;
            }
            river++;
            ulong channel=checked((ulong)((UInt128)trial.Policy.Operating.Transverse(q)*1_000_000UL/trial.Policy.Operating.LandBaseMicro));
            Assert.Equal(checked(old-1_000_000UL+channel),next);
            Assert.Equal(next,trial.MilitaryPhysicalEffortMicro(id));
            var time=config.Rules.Time;
            Assert.Equal(time.DurationMicro((99,id),trial),trial.MilitaryUnits!.GroundDurationMicro(id,99,time.EffortUnitsPerTurn,0UL,trial));
            foreach(var type in types)
            {
                ulong loaded=trial.MilitaryLoadedGroundEffortMicro(id,type.TransportLoadMicro,0UL);
                Assert.True(loaded>=next);
                ulong duration=trial.MilitaryUnits.Environment!.PhysicalDurationMicro(loaded,type.TacticalProfile!.Mobility,0UL);
                if(duration<=1_000_000UL)withinTurn[type.Id]++;
                maximumDuration[type.Id]=Math.Max(maximumDuration[type.Id],duration);
            }
            if(old!=next)changed++;
            min=Math.Min(min,channel);max=Math.Max(max,channel);
            minFlow=Math.Min(minFlow,q);maxFlow=Math.Max(maxFlow,q);
        }
        Assert.True(river>0&&ordinary>0&&excluded>0&&changed>0&&max>min);
        Assert.False(SuefExperimentalStartup.MilitaryCandidate(seed,48,2,continuousGeography:true).Rules.Logistics.FlowDependentCrossingEffort);
        // Same accepted policy apart from the new effort switch: legacy
        // archives must not silently accept changed travel durations.
        var legacy=config with {Rules=config.Rules with {Logistics=config.Rules.Logistics with {FlowDependentCrossingEffort=false,RiverLoadCongestion=false}}};
        using var archive=new MemoryStream();
        game.Session.Advance(Array.Empty<SuefFounderStep>());
        SuefEconomicReplayArchive.Write(archive,game.Session);
        archive.Position=0;
        var mismatch=Assert.Throws<InvalidDataException>(()=>legacy.RestoreAcceptedPrepared(archive,game.Geography));
        Assert.Contains("fixed policy mismatch",mismatch.Message);
        foreach(var type in types)
            Console.WriteLine($"GA_LOGISTICS_CROSSING_CATALOGUE seed={seed} type={(SuefMilitaryCandidateType)type.Id} load={type.TransportLoadMicro} within_turn={withinTurn[type.Id]}/{river} max_duration={maximumDuration[type.Id]}");
        Console.WriteLine($"GA_LOGISTICS_RIVER_CROSSING seed={seed} canonical_ground={river} changed={changed} ordinary={ordinary} excluded_raw={excluded} min_flow={minFlow} max_flow={maxFlow} min_channel_effort={min} max_channel_effort={max}");
    }
}
