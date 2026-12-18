using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefCrossingResistanceTests
{
    [Theory]
    [InlineData(0L,0L,300_000L,600_000L)]
    [InlineData(0L,0L,-300_000L,600_000L)]
    [InlineData(0L,300_000L,150_000L,300_000L)]
    [InlineData(0L,0L,1L,2L)]
    public void CrossingMeasuresRidgesAndValleysEvenWithEqualCenters(long a,long b,long h,long expected)
    {
        var cross=new SuefPhysicalReliefProjection.Crossing(h,0.1,0.1,h-a,b-h);
        var first=new StrategicCellId(1);var second=new StrategicCellId(2);
        var boundary=new SuefPhysicalReliefProjection.Boundary(new StrategicEdgeId(1),first,second,a,b,h,h,cross,cross,cross);
        Assert.Equal(expected,boundary.MinimumSampledVariationRaw);
        Assert.Equal(Math.Abs(h-a),boundary.MinimumSampledApproachRaw(first));
        Assert.Equal(Math.Abs(b-h),boundary.MinimumSampledApproachRaw(second));
        Assert.Equal(expected,cross.ForwardAscentRaw+cross.ReverseAscentRaw);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void NativeStockUsesEasiestMeasuredCrossingAndIndependentBankApproach(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var geography=SuefNewGame.Prepare(config.World);
        var surface=geography.Surface;
        var policy=config.Rules.Logistics;
        Assert.True(policy.Operating.SampledCrossingRelief);
        Assert.Equal(250_000UL,policy.Operating.ReliefMicro);
        var baseline=policy with {Operating=policy.Operating with {ReliefMicro=0UL,SampledCrossingRelief=false}};
        var control=new SuefBoundNaturalLogistics(geography,baseline);
        var actual=new SuefBoundNaturalLogistics(geography,policy);
        var world=surface.Source.World;
        int I(ulong id)=>checked((int)id-1);
        int ground=0,barriers=0,coasts=0;
        ulong max=0;
        long totalDelta=0,totalVariation=0;
        foreach(var edge in world.PhysicalTopology.Edges)
        {
            var a=edge.IncidentCellIds[0];var b=edge.IncidentCellIds[1];
            var sa=surface.SurfaceAt(a);var sb=surface.SurfaceAt(b);
            bool landA=sa==FoundationFineSurfaceKind.Land,landB=sb==FoundationFineSurfaceKind.Land;
            var boundary=surface.Source.SharedRelief!.Boundaries[I(edge.Id.Value)];
            long delta=Math.Abs(boundary.CenterDeltaRaw);
            long variation;
            if(landA&&landB)
            {
                ground++;
                variation=new[]{boundary.Quarter,boundary.Midpoint,boundary.ThreeQuarter}
                    .Min(c=>Math.Abs(c.FirstLegDeltaRaw)+Math.Abs(c.SecondLegDeltaRaw));
                Assert.Equal(variation,boundary.MinimumSampledVariationRaw);
                Assert.True(variation>=delta);
                if(variation>delta)barriers++;
                totalDelta+=delta;totalVariation+=variation;
            }
            else if((landA&&sb==FoundationFineSurfaceKind.OpenWater)||(landB&&sa==FoundationFineSurfaceKind.OpenWater))
            {
                coasts++;
                var bank=landA?a:b;
                variation=new[]{boundary.Quarter,boundary.Midpoint,boundary.ThreeQuarter}
                    .Min(c=>Math.Abs(bank==boundary.First?c.FirstLegDeltaRaw:c.SecondLegDeltaRaw));
                Assert.Equal(variation,boundary.MinimumSampledApproachRaw(bank));
            }
            else continue;
            ulong extra=(ulong)variation*250_000UL/1_000_000UL;
            var id=new PhysicalTacticalEdgeId(world.PhysicalTopology.Parameters,edge.Id);
            var old=control.NaturalStock(id);var row=actual.NaturalStock(id);
            Assert.Equal(old.FreePhysicalCostMicroPerWholeCargoUnit+extra,row.FreePhysicalCostMicroPerWholeCargoUnit);
            Assert.Equal(old.NaturalConstructionCostMoneyMicro,row.NaturalConstructionCostMoneyMicro);
            max=Math.Max(max,extra);
        }
        Assert.True(ground>0&&coasts>0&&barriers>0&&max>0);
        Assert.Equal(seed==20261013UL?2948:1839,surface.GameplayRivers.Count);
        var historical=SuefExperimentalStartup.MilitaryCandidate(seed,48,7).Rules.Logistics.Operating;
        Assert.False(historical.SampledCrossingRelief);
        Assert.Equal(0UL,historical.ReliefMicro);
        // Hold the numeric coefficients constant to isolate identity of
        // the sampled versus center-only crossing interpretation.
        var center=new SuefBoundNaturalLogistics(geography,policy with {Operating=policy.Operating with {SampledCrossingRelief=false}});
        var rules=config.Rules;
        Assert.NotEqual(Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,center,rules.Settlement,rules.Cycle)),
            Convert.ToHexString(SuefEconomicReplayArchive.PolicyDigest(rules.Time,actual,rules.Settlement,rules.Cycle)));
        Console.WriteLine(FormattableString.Invariant($"GA_ECONGEO02 seed={seed} ground={ground} boundary_extra={barriers} coast={coasts} mean_center_delta={totalDelta/(double)ground:F3} mean_sampled_variation={totalVariation/(double)ground:F3} max_cost_extra={max}"));
    }
}
