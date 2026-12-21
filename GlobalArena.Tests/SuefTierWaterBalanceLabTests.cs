using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTierWaterBalanceLabTests
{
    [Fact]
    public void PerchedBasinLossReducesVerticalOutletWithoutCreatingWater()
    {
        var v=new StrategicVertexId(1);var w=new StrategicVertexId(2);var coast=new StrategicVertexId(3);
        var nodes=new[]{new SuefSparseHydraulicJunctionLab.Node(0,v,0,false),
            new SuefSparseHydraulicJunctionLab.Node(1,v,100,false),
            new SuefSparseHydraulicJunctionLab.Node(2,w,60,false),
            new SuefSparseHydraulicJunctionLab.Node(3,coast,0,true)};
        var links=new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,100,null),
            new SuefSparseHydraulicJunctionLab.Link(1,2,100,new StrategicEdgeId(1)),
            new SuefSparseHydraulicJunctionLab.Link(0,3,0,new StrategicEdgeId(2))};
        var graph=new SuefSparseHydraulicJunctionLab.Graph(nodes,links,new long[]{1,20,30,0},1,0,0,0,0);
        var solution=SuefSparseHydraulicJunctionLab.Solve(graph,0);
        var audit=SuefTierBasinContractLab.Read(graph,solution,0);
        int id=Assert.Single(audit.Basins).Id;
        IReadOnlyDictionary<int,IReadOnlyList<SuefLakeAreaBand>> Bands(long loss)=>
            new Dictionary<int,IReadOnlyList<SuefLakeAreaBand>>{{id,new[]{new SuefLakeAreaBand(60,100,1_000_000,loss)}}};
        var wet=SuefTierWaterBalanceLab.Replay(graph,solution,audit,Bands(10));
        Assert.Equal(51L,wet.InputRaw);Assert.Equal(10L,wet.LossRaw);Assert.Equal(41L,wet.CoastalRaw);
        Assert.Equal(40L,Assert.Single(wet.FreeDrops).FlowRaw);
        var dry=SuefTierWaterBalanceLab.Replay(graph,solution,audit,Bands(100));
        Assert.Equal(50L,dry.LossRaw);Assert.Equal(1L,dry.CoastalRaw);
        Assert.Empty(dry.FreeDrops);
        Assert.True(Assert.Single(dry.Basins).Balance.LevelSumRaw<100);
    }

    [Theory]
    [InlineData(104729UL,18,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(104729UL,48,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,48,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void MatchedReplayPreservesOrdinaryRoutingAndConservesResidualSupply(ulong seed,int resolution,
        SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var field=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,model);
        var sorted=field.Tiles.Select(t=>t.CenterRaw).OrderBy(h=>h).ToArray();
        long sea=sorted[(int)Math.Floor(sorted.Length*0.65)];
        var supply=field.Tiles.Select(t=>t.CenterRaw>sea?1_000_000L:0L).ToArray();
        var legacy= new Dictionary<StrategicVertexId,FoundationBoundaryHydrologyEdge>();
        for(int arm=0;arm<2;arm++)
        {
            var relief=SuefFaultBankRelief.FromProjection(topology,field,
                SuefRegionalFaultLab.Project(topology,geometry,field,seed,arm!=0));
            if(arm==0)legacy=SuefFaultHydraulicFeasibility.Run(topology,field,relief,sea,supply)
                .Edges.ToDictionary(e=>e.Flow.From,e=>e.Flow);
            var clock=System.Diagnostics.Stopwatch.StartNew();
            var graph=SuefSparseHydraulicJunctionLab.Build(topology,field,relief,sea,supply);
            var solved=SuefSparseHydraulicJunctionLab.Solve(graph,sea);
            var audit=SuefTierBasinContractLab.Read(graph,solved,sea);
            var tiles=SuefTierBasinContractLab.WholeTileWitnesses(topology,field,graph,audit,sea);
            var zero=SuefTierWaterBalanceLab.Replay(graph,solved,audit,
                SuefTierWaterBalanceLab.WholeTileBands(topology,relief,tiles,0));
            var lossy=SuefTierWaterBalanceLab.Replay(graph,solved,audit,
                SuefTierWaterBalanceLab.WholeTileBands(topology,relief,tiles,1_000_000));
            Assert.Equal(supply.Sum(),zero.CoastalRaw);Assert.Equal(0L,zero.LossRaw);
            Assert.Equal(supply.Sum(),lossy.CoastalRaw+lossy.LossRaw);
            Assert.Equal(zero.Flows.Count,lossy.Flows.Count);
            for(int i=0;i<zero.Flows.Count;i++)
            {
                var a=zero.Flows[i];var b=lossy.Flows[i];
                Assert.Equal((a.Link,a.From,a.To),(b.Link,b.From,b.To));
                Assert.InRange(b.Raw,0L,a.Raw);
                if(arm==0)
                {
                    var old=legacy[graph.Nodes[a.From].Vertex];
                    Assert.Equal<StrategicEdgeId?>(old.Edge,graph.Links[a.Link].Edge);
                    Assert.Equal(old.To,graph.Nodes[a.To].Vertex);
                }
            }
            if(arm==0)Assert.Equal(legacy.Count,zero.Flows.Count);
            Console.WriteLine(FormattableString.Invariant(
                $"GA_TIER_BALANCE seed={seed} model={model} resolution={resolution} faults={arm} basins={audit.Basins.Count} whole_tiles={tiles.Values.Sum(x=>x.Count)} supply={zero.InputRaw} loss={lossy.LossRaw} coast={lossy.CoastalRaw} drops_before={zero.FreeDrops.Count} drops_after={lossy.FreeDrops.Count} drop_flow_before={zero.FreeDrops.Sum(x=>x.FlowRaw)} drop_flow_after={lossy.FreeDrops.Sum(x=>x.FlowRaw)} elapsed_ms={clock.ElapsedMilliseconds}"));
        }
    }
}
