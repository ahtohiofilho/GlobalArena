using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultBankReliefTests
{
    [Theory]
    [InlineData(104729UL,18,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,18,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(314159265UL,48,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    [InlineData(987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void SparseBanksReproduceEveryDenseSampleAndDirectionalCrossing(ulong seed,int resolution,
        SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var shared=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,model);
        foreach(bool enabled in new[]{false,true})
        {
            var dense=SuefRegionalFaultLab.Project(topology,geometry,shared,seed,enabled);
            var sparse=SuefFaultBankRelief.FromProjection(topology,shared,dense);
            int I(ulong id)=>checked((int)id-1);
            Assert.Equal(dense.Boundaries.Where(b=>b.IsDiscontinuous).Select(b=>b.Edge).ToArray(),
                sparse.SplitEdges.ToArray());
            Assert.Equal(dense.CenterElevationRaw.ToArray(),topology.Cells.Select(c=>sparse.Center(c.Id)).ToArray());
            var corners=new Dictionary<(StrategicCellId,StrategicVertexId),long>();
            int changed=0;
            foreach(var edge in topology.Edges)
            {
                var row=dense.Boundaries[I(edge.Id.Value)];
                var original=shared.Boundaries[I(edge.Id.Value)];
                Assert.Equal(row.IsDiscontinuous,sparse.IsSplit(edge.Id));
                foreach(var bank in new[]{row.First,row.Second})
                {
                    var p=sparse.Bank(edge.Id,bank.Cell);
                    Assert.Equal(new[]{bank.StartRaw,bank.QuarterRaw,bank.MidpointRaw,bank.ThreeQuarterRaw,bank.EndRaw},
                        Enumerable.Range(0,5).Select(p.At).ToArray());
                    for(int j=0;j<4;j++)
                        Assert.Equal(p.At(j+1)-p.At(j),sparse.AlongBankDelta(edge.Id,bank.Cell,j,j+1));
                    Assert.Equal(bank.EndRaw-bank.StartRaw,sparse.AlongBankDelta(edge.Id,bank.Cell,0,4));
                    for(int j=0;j<2;j++)
                    {
                        var key=(bank.Cell,edge.IncidentVertexIds[j]);
                        long height=p.At(j*4);
                        if(corners.TryGetValue(key,out var prior))Assert.Equal(prior,height);
                        else corners.Add(key,height);
                    }
                }
                if(row.First.StartRaw!=shared.VertexElevationRaw[I(edge.IncidentVertexIds[0].Value)]||
                    row.First.EndRaw!=shared.VertexElevationRaw[I(edge.IncidentVertexIds[1].Value)]||
                    row.First.QuarterRaw!=original.Quarter.HeightRaw||row.First.MidpointRaw!=original.Midpoint.HeightRaw||
                    row.First.ThreeQuarterRaw!=original.ThreeQuarter.HeightRaw)changed++;
                for(int j=1;j<=3;j++)
                {
                    var f=sparse.Cross(edge.Id,row.First.Cell,j);
                    var r=sparse.Cross(edge.Id,row.Second.Cell,j);
                    Assert.Equal(f.JumpRaw,-r.JumpRaw);
                    Assert.Equal(f.AscentRaw,r.DescentRaw);
                    Assert.Equal(f.VariationRaw,r.VariationRaw);
                    Assert.Equal(f.ArrivalRaw-f.DepartureRaw,f.AscentRaw-f.DescentRaw);
                    if(!row.IsDiscontinuous)Assert.Equal(0L,f.JumpRaw);
                }
                Assert.Equal(row.MinimumSampledVariationRaw,sparse.MinimumCrossingVariation(edge.Id,row.First.Cell));
                if(!enabled)Assert.Equal(original.MinimumSampledVariationRaw,row.MinimumSampledVariationRaw);
            }
            Assert.Equal(changed,sparse.CommonOverrideCount);
            if(!enabled)
            {
                Assert.Equal(0,sparse.ChangedCenterCount);
                Assert.Equal(0,sparse.CommonOverrideCount);
                Assert.Equal(0,sparse.SplitEdgeCount);
            }
            else
            {
                Assert.InRange(sparse.SplitEdgeCount,1,topology.Edges.Count-1);
                Assert.True(sparse.CommonOverrideCount<topology.Edges.Count);
                Console.WriteLine(FormattableString.Invariant(
                    $"GA_FAULT_BANKS seed={seed} model={model} resolution={resolution} edges={topology.Edges.Count} common_overrides={sparse.CommonOverrideCount} split={sparse.SplitEdgeCount} centers={sparse.ChangedCenterCount}"));
            }
        }
    }

    [Fact]
    public void EqualCentersDoNotEraseWallAndApproach()
    {
        var crossing=new SuefFaultBankRelief.Crossing(100,100,0,100);
        Assert.Equal(-100L,crossing.JumpRaw);
        Assert.Equal(100L,crossing.AscentRaw);
        Assert.Equal(100L,crossing.DescentRaw);
        Assert.Equal(200L,crossing.VariationRaw);
    }
}
