using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefThermalCalibrationTests
{
    [Fact]
    public void ContinuousProfilesReduceColdRunoffWithoutProhibitingIt()
    {
        var historical=FoundationThermalRunoffProfile.R243Q;
        var transition=FoundationThermalRunoffProfile.SnowTransitionAudit;
        var onset=FoundationThermalRunoffProfile.SnowOnsetAudit;
        long freeze=FoundationLandClimateResponse.SnowStartsRaw;
        Assert.Equal(0.5,FoundationThermalRunoff.LiquidFraction(freeze,transition));
        Assert.InRange(FoundationThermalRunoff.LiquidFraction(freeze,onset),0.04,0.06);
        foreach(var p in new[]{historical,transition,onset})
        {
            double prior=0;
            for(long t=-1_000_000;t<=1_000_000;t+=1_000)
            {
                double f=FoundationThermalRunoff.LiquidFraction(t,p);
                Assert.InRange(f,prior,1.0);
                Assert.True(f>0);
                Assert.InRange(FoundationThermalRunoff.LiquidRaw(500_000,t,p),0L,500_000L);
                prior=f;
            }
            Assert.InRange(FoundationThermalRunoff.LiquidFraction(0,p),0.999999,1.0);
        }
        for(long t=-1_000_000;t<=1_000_000;t+=1_000)
        {
            var old=FoundationThermalRunoff.LiquidFraction(t,historical);
            var mid=FoundationThermalRunoff.LiquidFraction(t,transition);
            var low=FoundationThermalRunoff.LiquidFraction(t,onset);
            Assert.InRange(low,0,mid);
            Assert.InRange(mid,0,old);
        }
    }

    [Fact]
    public void ExactSourceLedgerIsReplayedForEveryExperimentalProfile()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var world=SuefFineTerrainCandidate.GenerateForAudit(topology,20261013UL,1.5,2,3,smoothRange:true,broadMacro:true);
        foreach(var p in new[]{FoundationThermalRunoffProfile.R243Q,
            FoundationThermalRunoffProfile.SnowTransitionAudit,FoundationThermalRunoffProfile.SnowOnsetAudit})
        {
            var a=SuefEdgeDrainageCandidate.GenerateFromSharedFieldForAudit(world,p);
            Assert.Equal(a.TotalLiquidRunoffRaw,a.TileLiquidRunoffRaw.Sum());
            for(int i=0;i<world.Tiles.Count;i++)
            {
                var tile=world.Tiles[i];
                long expected=tile.SurfaceCandidate==FoundationFineSurfaceKind.Land?
                    FoundationThermalRunoff.LiquidRaw(tile.MoistureRaw,tile.TemperatureRaw,p):0L;
                Assert.Equal(expected,a.TileLiquidRunoffRaw[i]);
            }
            var replay=SuefConservativeFlowCandidate.Generate(a,new Dictionary<StrategicVertexId,long>());
            Assert.Equal(a.TotalLiquidRunoffRaw,replay.CoastalRunoffRaw);
            Assert.Equal(0L,replay.TotalAppliedLossRaw);
            Assert.True(a.Edges.Select(e=>e.Flow).SequenceEqual(replay.Edges));
        }
    }
}
