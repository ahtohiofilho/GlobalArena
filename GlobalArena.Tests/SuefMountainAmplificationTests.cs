using GlobalArena.Simulation.Foundation;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefMountainAmplificationTests
{
    [Theory]
    [InlineData(20261013UL,false)]
    [InlineData(20261014UL,false)]
    [InlineData(20261013UL,true)]
    [InlineData(20261014UL,true)]
    public void SharedMountainFieldPreservesCoastAndRecomputesNativeGeography(ulong seed,bool high)
    {
        var baseline=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefTighterRivers);
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:high?SuefHistoricalTerrainAudit.Mode.DenseMicroReliefHighMountains:
                SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMountains);
        var old=SuefNewGame.Prepare(baseline.World).Surface;
        var game=config.Start();
        var surface=game.Geography.Surface;
        var a=old.Source.World;
        var b=surface.Source.World;
        var sea=a.SeaLevelRaw;
        long F(long h)=>SuefHistoricalTerrainAudit.AmplifyMountainHeight(h,sea,high);
        Assert.Equal(sea,b.SeaLevelRaw);
        Assert.Equal(high?4_000_000L:3_000_000L,surface.GameplayRiverCutoffRaw);
        Assert.Equal(high?16_000_000L:12_000_000L,surface.GameplayMouthCutoffRaw);
        Assert.Equal(high?8_000_000L:6_000_000L,surface.GameplayTributaryCutoffRaw);
        var p=old.Source.SharedRelief!;
        var q=surface.Source.SharedRelief!;
        var land=new List<int>();
        for(int i=0;i<a.Tiles.Count;i++)
        {
            var x=a.Tiles[i];var y=b.Tiles[i];
            Assert.Equal(F(x.ElevationRaw),y.ElevationRaw);
            Assert.Equal(y.ElevationRaw,q.Tiles[i].CenterRaw);
            Assert.Equal(F(p.Tiles[i].MinimumSampleRaw),q.Tiles[i].MinimumSampleRaw);
            Assert.Equal(F(p.Tiles[i].MaximumSampleRaw),q.Tiles[i].MaximumSampleRaw);
            Assert.Equal(x.MoistureRaw,y.MoistureRaw);
            Assert.True(y.TemperatureRaw<=x.TemperatureRaw);
            Assert.Equal(x.ElevationRaw>sea,y.ElevationRaw>sea);
            if(x.ElevationRaw>sea)land.Add(i);
        }
        Assert.Equal(p.VertexElevationRaw.Select(F),q.VertexElevationRaw);
        for(int i=0;i<p.Boundaries.Count;i++)
        {
            var x=p.Boundaries[i];var y=q.Boundaries[i];
            Assert.Equal(F(x.Quarter.HeightRaw),y.Quarter.HeightRaw);
            Assert.Equal(F(x.Midpoint.HeightRaw),y.Midpoint.HeightRaw);
            Assert.Equal(F(x.ThreeQuarter.HeightRaw),y.ThreeQuarter.HeightRaw);
            Assert.Equal(F(x.MinimumSampleRaw),y.MinimumSampleRaw);
            Assert.Equal(F(x.MaximumSampleRaw),y.MaximumSampleRaw);
            Assert.True(y.MinimumSampledVariationRaw>=x.MinimumSampledVariationRaw);
        }
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,surface.Source.CoastalRunoffRaw);
        Assert.Equal(surface.Source.TotalLiquidRunoffRaw,
            surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.NotEmpty(surface.GameplayRivers);
        if(high)
        {
            var local=surface.MaterializedRivers(4_000_000L);
            var primary=local.Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]>=16_000_000L).ToArray();
            var final=primary.Where(r=>surface.BranchMouthDischargeByEdge[r.Residual.Edge]>=8_000_000L).ToArray();
            Assert.Equal(final,surface.GameplayRivers.ToArray());
            var previousMask=surface.MaterializedRivers(3_000_000L)
                .Where(r=>surface.TerminalDischargeByEdge[r.Residual.Edge]>=12_000_000L&&
                    surface.BranchMouthDischargeByEdge[r.Residual.Edge]>=6_000_000L).ToArray();
            var removed=previousMask.Where(r=>!surface.HasGameplayRiver(r.Residual.Edge)).ToArray();
            Assert.Equal(previousMask.Length-final.Length,removed.Length);
            var freight=new SuefPreparedAquaticFreight(surface,config.Rules.Logistics.SeaRate);
            Assert.All(removed,r=>Assert.Null(freight.QuoteReach(r.Residual.Edge)));
            Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN13C_CUT seed={seed} old_mask_same_field={previousMask.Length} local={local.Count} primary={primary.Length} final={final.Length} removed={removed.Length}"));
        }
        var normal=game.Player.Map(1_000_000L);
        var review=game.Player.ReviewGeography(1_000_000L,normal);
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Assert.All(game.Geography.NaturalEnergy.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge)));
        game.Player.Advance();
        Assert.Equal(1UL,game.Player.Snapshot().Turn);
        long Quantile(IEnumerable<long> values,double fraction)
        {
            var sorted=values.OrderBy(x=>x).ToArray();
            return sorted[(int)Math.Floor((sorted.Length-1)*fraction)];
        }
        long H(SuefFineTerrainCandidate w,double fraction)=>Quantile(land.Select(i=>w.Tiles[i].ElevationRaw-sea),fraction);
        long R(SuefPhysicalReliefProjection w,double fraction)=>Quantile(land.Select(i=>w.Tiles[i].ReliefRaw),fraction);
        Assert.True(H(b,0.99)>H(a,0.99));
        Assert.True(R(q,0.99)>R(p,0.99));
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN13B seed={seed} high={high} sea={sea} land={land.Count} h50={H(a,0.5)}/{H(b,0.5)} h90={H(a,0.9)}/{H(b,0.9)} h99={H(a,0.99)}/{H(b,0.99)} hmax={H(a,1)}/{H(b,1)} relief50={R(p,0.5)}/{R(q,0.5)} relief99={R(p,0.99)}/{R(q,0.99)} rivers={old.GameplayRivers.Count}/{surface.GameplayRivers.Count} runoff={old.Source.TotalLiquidRunoffRaw}/{surface.Source.TotalLiquidRunoffRaw}"));
    }

    [Fact]
    public void ExtendedAgriculturalGeographyRetainsPhysicalAltitudeAndNormalizedSlope()
    {
        var nodes=new AgriculturalGeographicNode[]
        {
            new(1,1_800_000,0,500_000,true),
            new(2,300_000,0,500_000,true)
        };
        int[] offsets=[0,1,2], neighbors=[1,0];
        Assert.Throws<ArgumentOutOfRangeException>(()=>new AgriculturalLogicalGeography(nodes,offsets,neighbors));
        var geography=new AgriculturalLogicalGeography(nodes,offsets,neighbors,extendedElevation:true);
        Assert.Equal(1_800_000,geography.GetNode(0).ElevationRaw);
        var projection=AgriculturalGeographyProjection.Build(geography);
        Assert.Equal(AgriculturalSuitability.Scale,projection.GetSlope(0));
        Assert.Equal(AgriculturalSuitability.Scale,projection.GetSlope(1));
    }

    [Fact]
    public void CubicCurveHasNoClippingAndLeavesLowlandsAlmostUnchanged()
    {
        const long sea=100_000;
        long F(long h)=>SuefHistoricalTerrainAudit.AmplifyMountainHeight(sea+h,sea)-sea;
        Assert.Equal(-200_000L,F(-200_000));
        Assert.Equal(0L,F(0));
        Assert.Equal(101_500L,F(100_000));
        Assert.Equal(687_500L,F(500_000));
        Assert.Equal(2_500_000L,F(1_000_000));
        Assert.True(F(800_000)-F(700_000)>F(300_000)-F(200_000));
        long High(long h)=>SuefHistoricalTerrainAudit.AmplifyMountainHeight(sea+h,sea,true)-sea;
        Assert.Equal(100_500L,High(100_000));
        Assert.Equal(812_500L,High(500_000));
        Assert.Equal(6_000_000L,High(1_000_000));
        Assert.True(High(200_000)<F(200_000));
        Assert.True(High(700_000)>F(700_000));
        Assert.Equal(ExperimentalIceTemperatureComposer.ComputeRaw(0,500_000,500_000),
            ExperimentalIceTemperatureComposer.ComputeRaw(0,500_000,500_000,true));
        Assert.True(ExperimentalIceTemperatureComposer.ComputeRaw(0,1_500_000,500_000,true)<
            ExperimentalIceTemperatureComposer.ComputeRaw(0,1_000_000,500_000));
    }
}
