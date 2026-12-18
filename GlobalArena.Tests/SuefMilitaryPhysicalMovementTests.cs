using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMilitaryPhysicalMovementTests
{
    [Fact]
    public void PhysicalEffortIsFractionalAndRoadCapitalActsOnlyOnce()
    {
        var policy=new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),
            1_000_000UL,0U,continuousGroundCapital:true,physicalGroundEffort:true);
        ulong Effort(ulong rate,int snowA=0,int snowB=0,bool river=false)
            =>SuefMilitaryEnvironmentPolicy.NaturalPhysicalEffortMicro(rate,250_000UL,snowA,snowB,river);
        Assert.Equal(1_000_000UL,Effort(250_000UL));
        Assert.Equal(1_125_000UL,Effort(281_250UL));
        Assert.Equal(1_500_000UL,Effort(375_000UL));
        Assert.Equal(2_000_000UL,Effort(250_000UL,river:true));
        Assert.Equal(1_500_000UL,Effort(250_000UL,1_000_000,0));
        Assert.Equal(3_500_000UL,Effort(375_000UL,1_000_000,1_000_000,true));
        Assert.Equal(225_000UL,policy.PhysicalDurationMicro(1_125_000UL,5U,0UL));
        Assert.Equal(112_500UL,policy.PhysicalDurationMicro(1_125_000UL,5U,1_000_000UL));
        Assert.Equal(56_250UL,policy.PhysicalDurationMicro(1_125_000UL,5U,3_000_000UL));
        Assert.Equal(333_334UL,policy.PhysicalDurationMicro(1_000_000UL,3U,0UL));
        Assert.Equal(1UL,policy.PhysicalDurationMicro(1_000_000UL,uint.MaxValue,ulong.MaxValue));
        Assert.Throws<ArgumentException>(()=>new SuefMilitaryEnvironmentPolicy(Array.Empty<SuefTerrainProtection>(),
            1UL,0U,physicalGroundEffort:true));
        Assert.Throws<ArgumentException>(()=>policy.PhysicalDurationMicro(0UL,5U,0UL));
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void PreparedMilitaryEffortUsesExactlySharedNaturalResistanceAndCanonicalRiverMask(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var game=config.Start();
        var provider=game.Session.CurrentProvider;
        var military=provider.MilitaryUnits!;
        Assert.True(military.Environment!.PhysicalGroundEffort);
        var surface=game.Geography.Surface;
        var world=surface.Source.World;
        var operating=provider.Policy.Operating;
        var flow=surface.GameplayRivers.ToDictionary(r=>r.Residual.Edge,r=>r.Residual.FlowRaw);
        int ground=0,riverCount=0,ordinaryCount=0;
        ulong maximum=0;
        foreach(var edge in world.PhysicalTopology.Edges)
        {
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            if(surface.SurfaceAt(a)!=FoundationFineSurfaceKind.Land||
                surface.SurfaceAt(b)!=FoundationFineSurfaceKind.Land)continue;
            ground++;
            var ta=world.Tiles[checked((int)a.Value-1)];var tb=world.Tiles[checked((int)b.Value-1)];
            var id=new PhysicalTacticalEdgeId(world.PhysicalTopology.Parameters,edge.Id);
            var boundary=surface.Source.SharedRelief!.Boundaries[checked((int)edge.Id.Value-1)];
            long runoff=flow.GetValueOrDefault(edge.Id);
            ulong nonChannel=provider.NaturalStock(id).FreePhysicalCostMicroPerWholeCargoUnit-operating.Transverse(runoff);
            Assert.Equal(operating.Ground(ta.TemperatureRaw,ta.MoistureRaw,tb.TemperatureRaw,tb.MoistureRaw,
                boundary.MinimumSampledVariationRaw,0L),nonChannel);
            ulong expected=checked((ulong)((UInt128)nonChannel*1_000_000UL/operating.LandBaseMicro)
                +(ulong)(FoundationLandClimateResponse.SnowCoverageMicro(ta.TemperatureRaw)+
                    FoundationLandClimateResponse.SnowCoverageMicro(tb.TemperatureRaw))/2
                +(surface.HasGameplayRiver(edge.Id)?1_000_000UL:0UL));
            Assert.Equal(expected,provider.MilitaryPhysicalEffortMicro(id));
            Assert.Equal(military.Environment.PhysicalDurationMicro(expected,5U,0UL),
                military.GroundDurationMicro(id,99,5U,0UL,provider));
            if(surface.HasGameplayRiver(edge.Id))riverCount++;
            else ordinaryCount++;
            maximum=Math.Max(maximum,expected);
        }
        Assert.True(ground>0&&riverCount>0&&ordinaryCount>0&&maximum>1_000_000UL);
        Assert.False(SuefMilitaryCandidateCatalogue.Create().Environment!.PhysicalGroundEffort);
        Assert.False(SuefExperimentalStartup.MilitaryCandidate(seed,48,7).Rules.MilitaryUnits!.Environment!.PhysicalGroundEffort);
        Console.WriteLine(FormattableString.Invariant($"GA_MILGEO01 seed={seed} ground={ground} river={riverCount} ordinary={ordinaryCount} maximum_effort={maximum}"));
    }
}
