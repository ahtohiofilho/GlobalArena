using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefPhysicalReliefProjectionTests
{
    [Theory]
    [InlineData(100L,100L,100L,0L,0L)]
    [InlineData(100L,150L,200L,100L,0L)]
    [InlineData(100L,250L,200L,150L,50L)]
    [InlineData(200L,50L,100L,50L,150L)]
    public void CrossingMeasuresAscentWithoutSpecialAccidentRules(long first,long boundary,long second,long forward,long reverse)
    {
        var crossing=new SuefPhysicalReliefProjection.Crossing(boundary,0.01,0.02,boundary-first,second-boundary);
        Assert.Equal(forward,crossing.ForwardAscentRaw);
        Assert.Equal(reverse,crossing.ReverseAscentRaw);
        Assert.Equal(second-first,forward-reverse);
        Assert.Equal(forward+reverse,crossing.VerticalVariationRaw);
        Assert.Equal(Math.Max(Math.Abs(boundary-first)/0.01,Math.Abs(second-boundary)/0.02),crossing.MaximumGradientRaw);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void PhysicalProjectionUsesOneFieldAndRetainsAlternativeCrossings(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        var field=SuefPhysicalReliefProjection.GenerateForAudit(topology,seed);
        var control=SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,smoothRange:true,broadMacro:true);
        int I(ulong id)=>checked((int)id-1);
        Assert.Equal(control.Tiles.Select(t=>t.ElevationRaw),field.Tiles.Select(t=>t.CenterRaw));
        Assert.Equal(topology.Edges.Count,field.Boundaries.Count);
        Assert.Equal(topology.Vertices.Count,field.VertexElevationRaw.Count);
        Assert.All(field.Tiles,t=>
        {
            Assert.InRange(t.CenterRaw,t.MinimumSampleRaw,t.MaximumSampleRaw);
            Assert.True(double.IsFinite(t.MeanRadialGradientRaw)&&double.IsFinite(t.MaximumRadialGradientRaw));
            Assert.InRange(t.MeanRadialGradientRaw,0,t.MaximumRadialGradientRaw);
        });
        int landEdges=0,lowerAscent=0,barrier=0,detour=0;
        var savings=new List<long>();
        foreach(var edge in topology.Edges)
        {
            var row=field.Boundaries[I(edge.Id.Value)];
            Assert.Equal(edge.Id,row.Id);
            Assert.Equal(edge.IncidentCellIds[0],row.First);
            Assert.Equal(edge.IncidentCellIds[1],row.Second);
            var a=field.Tiles[I(row.First.Value)];var b=field.Tiles[I(row.Second.Value)];
            Assert.Equal(a.CenterRaw,row.FirstCenterRaw);Assert.Equal(b.CenterRaw,row.SecondCenterRaw);
            Assert.InRange(row.MinimumSampleRaw,a.MinimumSampleRaw,a.MaximumSampleRaw);
            Assert.InRange(row.MaximumSampleRaw,a.MinimumSampleRaw,a.MaximumSampleRaw);
            Assert.InRange(row.MinimumSampleRaw,b.MinimumSampleRaw,b.MaximumSampleRaw);
            Assert.InRange(row.MaximumSampleRaw,b.MinimumSampleRaw,b.MaximumSampleRaw);
            var crossings=new[]{row.Quarter,row.Midpoint,row.ThreeQuarter};
            foreach(var c in crossings)
            {
                Assert.Equal(c.HeightRaw-a.CenterRaw,c.FirstLegDeltaRaw);
                Assert.Equal(b.CenterRaw-c.HeightRaw,c.SecondLegDeltaRaw);
                Assert.Equal(row.CenterDeltaRaw,c.ForwardAscentRaw-c.ReverseAscentRaw);
                Assert.True(double.IsFinite(c.MaximumGradientRaw)&&c.PathRadians>0);
                Assert.InRange(c.HeightRaw,row.MinimumSampleRaw,row.MaximumSampleRaw);
            }
            Assert.Equal(row.CenterDeltaRaw,row.MinimumSampledForwardAscentRaw-row.MinimumSampledReverseAscentRaw);
            if(a.CenterRaw<=control.SeaLevelRaw||b.CenterRaw<=control.SeaLevelRaw)continue;
            landEdges++;
            long saving=row.Midpoint.ForwardAscentRaw-row.MinimumSampledForwardAscentRaw;
            Assert.True(saving>=0);
            if(saving>0){lowerAscent++;savings.Add(saving);}
            if(crossings.All(c=>c.HeightRaw>Math.Max(a.CenterRaw,b.CenterRaw)))barrier++;
            if(crossings.Any(c=>c.HeightRaw<Math.Min(a.CenterRaw,b.CenterRaw)))detour++;
        }
        Assert.True(landEdges>0&&lowerAscent>0);
        savings.Sort();
        Console.WriteLine(FormattableString.Invariant($"GA_WG09C seed={seed} land_edges={landEdges} lower_ascent_alternative={lowerAscent} median_ascent_saving_raw={savings[savings.Count/2]} three_interior_samples_above_both={barrier} interior_sample_below_both={detour} mean_land_radial_gradient_raw={field.Tiles.Where(t=>t.CenterRaw>control.SeaLevelRaw).Average(t=>t.MeanRadialGradientRaw):F2}"));
    }

    [Fact]
    public void ProjectionReplayIsDeterministic()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var a=SuefPhysicalReliefProjection.GenerateForAudit(topology,20261013UL);
        var b=SuefPhysicalReliefProjection.GenerateForAudit(topology,20261013UL);
        Assert.True(a.Tiles.SequenceEqual(b.Tiles));
        Assert.True(a.Boundaries.SequenceEqual(b.Boundaries));
        Assert.True(a.VertexElevationRaw.SequenceEqual(b.VertexElevationRaw));
    }
}
