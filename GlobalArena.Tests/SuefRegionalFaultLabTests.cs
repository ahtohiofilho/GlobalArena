using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefRegionalFaultLabTests
{
    [Theory]
    [InlineData(104729UL,18)]
    [InlineData(271828UL,18)]
    [InlineData(314159265UL,48)]
    [InlineData(987654321UL,48)]
    public void RegionalFaultsPreserveOrdinaryContinuityAndBankCornerIdentity(ulong seed,int resolution)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var model=seed is 104729UL or 314159265UL?SuefPlanetMorphologyLab.Model.EllipticalMultiscale:
            SuefPlanetMorphologyLab.Model.IslandChains;
        var field=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,model);
        var normal=SuefRegionalFaultLab.Project(topology,geometry,field,seed,false);
        var faulted=SuefRegionalFaultLab.Project(topology,geometry,field,seed,true);
        var replay=SuefRegionalFaultLab.Project(topology,geometry,field,seed,true);
        Assert.Equal(field.Tiles.Select(t=>t.CenterRaw),normal.CenterElevationRaw);
        Assert.Equal(faulted.CenterElevationRaw.ToArray(),replay.CenterElevationRaw.ToArray());
        Assert.Equal(faulted.Boundaries.ToArray(),replay.Boundaries.ToArray());
        Assert.Equal(0,normal.RegionalFaultCount);
        Assert.InRange(faulted.RegionalFaultCount,1,4);
        var corners=new Dictionary<(StrategicCellId Cell,StrategicVertexId Vertex),long>();
        var split=new HashSet<StrategicEdgeId>();
        int I(ulong id)=>checked((int)id-1);
        for(int i=0;i<topology.Edges.Count;i++)
        {
            var edge=topology.Edges[i];var original=field.Boundaries[i];
            var plain=normal.Boundaries[i];var row=faulted.Boundaries[i];
            Assert.Equal(edge.Id,row.Edge);
            Assert.Equal(edge.IncidentCellIds[0],row.First.Cell);
            Assert.Equal(edge.IncidentCellIds[1],row.Second.Cell);
            Assert.False(plain.IsDiscontinuous);
            Assert.Equal(original.MinimumSampledVariationRaw,plain.MinimumSampledVariationRaw);
            foreach(var bank in new[]{plain.First,plain.Second})
            {
                Assert.Equal(original.Quarter.HeightRaw,bank.QuarterRaw);
                Assert.Equal(original.Midpoint.HeightRaw,bank.MidpointRaw);
                Assert.Equal(original.ThreeQuarter.HeightRaw,bank.ThreeQuarterRaw);
                Assert.Equal(field.VertexElevationRaw[I(edge.IncidentVertexIds[0].Value)],bank.StartRaw);
                Assert.Equal(field.VertexElevationRaw[I(edge.IncidentVertexIds[1].Value)],bank.EndRaw);
            }
            foreach(var bank in new[]{row.First,row.Second})
            {
                Assert.Equal(faulted.CenterElevationRaw[I(bank.Cell.Value)],bank.CenterRaw);
                void Observe(StrategicVertexId vertex,long height)
                {
                    var key=(bank.Cell,vertex);
                    if(corners.TryGetValue(key,out var previous))Assert.Equal(previous,height);
                    else corners.Add(key,height);
                }
                Observe(edge.IncidentVertexIds[0],bank.StartRaw);
                Observe(edge.IncidentVertexIds[1],bank.EndRaw);
            }
            if(row.IsDiscontinuous)split.Add(row.Edge);
            else
            {
                Assert.Equal(row.First.StartRaw,row.Second.StartRaw);
                Assert.Equal(row.First.QuarterRaw,row.Second.QuarterRaw);
                Assert.Equal(row.First.MidpointRaw,row.Second.MidpointRaw);
                Assert.Equal(row.First.ThreeQuarterRaw,row.Second.ThreeQuarterRaw);
                Assert.Equal(row.First.EndRaw,row.Second.EndRaw);
            }
            long Direct(long a,long b)=>Math.Abs(a-row.First.CenterRaw)+Math.Abs(b-a)+Math.Abs(row.Second.CenterRaw-b);
            Assert.Equal(new[]{Direct(row.First.QuarterRaw,row.Second.QuarterRaw),
                Direct(row.First.MidpointRaw,row.Second.MidpointRaw),
                Direct(row.First.ThreeQuarterRaw,row.Second.ThreeQuarterRaw)}.Min(),row.MinimumSampledVariationRaw);
        }
        Assert.NotEmpty(split);
        Assert.True(split.Count<topology.Edges.Count);
        int count=split.Count;
        var sizes=new List<int>();
        while(split.Count>0)
        {
            var first=split.First();split.Remove(first);
            var pending=new Queue<StrategicEdgeId>();pending.Enqueue(first);int size=0;
            while(pending.TryDequeue(out var id))
            {
                size++;
                foreach(var next in topology.Edges[I(id.Value)].IncidentVertexIds
                    .SelectMany(v=>topology.Vertices[I(v.Value)].IncidentEdgeIds))
                    if(split.Remove(next))pending.Enqueue(next);
            }
            sizes.Add(size);
        }
        // Regional continuity, not a quota on the amount of cliff.
        Assert.Contains(sizes,n=>n>1);
        var max=faulted.Boundaries.Max(b=>b.MaximumJumpRaw);
        Console.WriteLine(FormattableString.Invariant($"GA_REGIONAL_FAULT seed={seed} resolution={resolution} model={model} regions={faulted.RegionalFaultCount} edges={topology.Edges.Count} discontinuous={count} fraction={count/(double)topology.Edges.Count:F6} trace_components={sizes.Count} largest_trace={sizes.Max()} maximum_jump_raw={max}"));
    }

    [Fact]
    public void TwoSidedCrossingIncludesTheVerticalJumpEvenWhenCentersMatch()
    {
        var a=new SuefRegionalFaultLab.Bank(new StrategicCellId(1),100,100,100,100,100,100);
        var b=new SuefRegionalFaultLab.Bank(new StrategicCellId(2),100,0,0,0,0,0);
        var boundary=new SuefRegionalFaultLab.Boundary(new StrategicEdgeId(1),a,b);
        Assert.True(boundary.IsDiscontinuous);
        Assert.Equal(-100L,boundary.MidpointJumpRaw);
        Assert.Equal(100L,boundary.MaximumJumpRaw);
        Assert.Equal(200L,boundary.MinimumSampledVariationRaw);
        var reverse=new SuefRegionalFaultLab.Boundary(boundary.Edge,b,a);
        Assert.Equal(100L,reverse.MidpointJumpRaw);
        Assert.Equal(boundary.MinimumSampledVariationRaw,reverse.MinimumSampledVariationRaw);
    }
}
