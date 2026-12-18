using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSharedElevationFieldTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void SharedFieldPreservesCentersAndSamplesRealBoundaries(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        var field=SuefSharedElevationField.GenerateForAudit(topology,seed,1.5);
        var control=SuefFineTerrainCandidate.GenerateForAudit(topology,seed,1.5,2,3,smoothRange:true,broadMacro:true);
        Assert.Equal(control.Tiles.Select(t=>t.ElevationRaw),field.Cells.Select(t=>t.CenterRaw));
        Assert.Equal(topology.Vertices.Count,field.VertexElevationRaw.Count);
        Assert.Equal(topology.Edges.Count,field.Edges.Count);
        int Index(ulong id)=>checked((int)id-1);
        int landEdges=0,belowBoth=0,aboveBoth=0,midOutside=0;
        foreach(var edge in topology.Edges)
        {
            var e=field.Edges[Index(edge.Id.Value)];
            Assert.Equal(edge.Id,e.Id);
            var a=field.Cells[Index(edge.IncidentCellIds[0].Value)];
            var b=field.Cells[Index(edge.IncidentCellIds[1].Value)];
            Assert.Equal(a.CenterRaw,e.FirstCellRaw);
            Assert.Equal(b.CenterRaw,e.SecondCellRaw);
            var v0=field.VertexElevationRaw[Index(edge.IncidentVertexIds[0].Value)];
            var v1=field.VertexElevationRaw[Index(edge.IncidentVertexIds[1].Value)];
            Assert.Equal(Math.Min(e.MidpointRaw,Math.Min(v0,v1)),e.MinimumSampleRaw);
            Assert.Equal(Math.Max(e.MidpointRaw,Math.Max(v0,v1)),e.MaximumSampleRaw);
            Assert.InRange(e.MinimumSampleRaw,a.MinimumSampleRaw,a.MaximumSampleRaw);
            Assert.InRange(e.MaximumSampleRaw,b.MinimumSampleRaw,b.MaximumSampleRaw);
            if(a.CenterRaw<=control.SeaLevelRaw||b.CenterRaw<=control.SeaLevelRaw)continue;
            landEdges++;
            if(e.SampledSaddleDepthRaw>0)belowBoth++;
            if(e.SampledBarrierAboveBothRaw>0)aboveBoth++;
            if(e.MidpointRaw<Math.Min(a.CenterRaw,b.CenterRaw)||e.MidpointRaw>Math.Max(a.CenterRaw,b.CenterRaw))midOutside++;
        }
        Assert.True(landEdges>0);
        Assert.All(field.Cells,c=>Assert.InRange(c.CenterRaw,c.MinimumSampleRaw,c.MaximumSampleRaw));
        Assert.All(field.VertexElevationRaw,h=>Assert.InRange(h,-999999L,999999L));
        Assert.True(midOutside>0);
        Console.WriteLine($"GA_WG09B2 seed={seed} macro=1.5 land_edges={landEdges} boundary_min_below_both={belowBoth} boundary_all_above_both={aboveBoth} midpoint_outside_center_interval={midOutside} nonflat_sampled_tiles={field.Cells.Count(c=>c.ReliefRaw>0)}");
    }

    [Fact]
    public void SharedFieldReplaysIdenticalSamples()
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12,0));
        var a=SuefSharedElevationField.GenerateForAudit(topology,20261013UL,1.5);
        var b=SuefSharedElevationField.GenerateForAudit(topology,20261013UL,1.5);
        Assert.True(a.Cells.SequenceEqual(b.Cells));
        Assert.True(a.Edges.SequenceEqual(b.Edges));
        Assert.True(a.VertexElevationRaw.SequenceEqual(b.VertexElevationRaw));
    }
}
