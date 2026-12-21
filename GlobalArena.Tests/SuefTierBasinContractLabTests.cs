using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTierBasinContractLabTests
{
    [Fact]
    public void PerchedBasinCanDischargeThroughVerticalLinkWithoutFabricatedEdgeId()
    {
        var v=new StrategicVertexId(1);var w=new StrategicVertexId(2);var coast=new StrategicVertexId(3);
        var nodes=new[]{new SuefSparseHydraulicJunctionLab.Node(0,v,0,false),
            new SuefSparseHydraulicJunctionLab.Node(1,v,100,false),
            new SuefSparseHydraulicJunctionLab.Node(2,w,60,false),
            new SuefSparseHydraulicJunctionLab.Node(3,coast,0,true)};
        var links=new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,100,null),
            new SuefSparseHydraulicJunctionLab.Link(1,2,100,new StrategicEdgeId(1)),
            new SuefSparseHydraulicJunctionLab.Link(0,3,0,new StrategicEdgeId(2))};
        var graph=new SuefSparseHydraulicJunctionLab.Graph(nodes,links,new long[]{1,2,3,0},1,0,0,0,0);
        var solved=SuefSparseHydraulicJunctionLab.Solve(graph,0);
        var result=SuefTierBasinContractLab.Read(graph,solved,0);
        var basin=Assert.Single(result.Basins);
        Assert.Equal(new[]{1,2},basin.Nodes.ToArray());
        Assert.Equal(100L,basin.LevelSumRaw);
        Assert.Equal(1,result.VerticalOutlets);
        Assert.Null(graph.Links[basin.OutletLink].Edge);
        Assert.Equal(1,basin.OutletFrom);Assert.Equal(0,basin.OutletTo);
        Assert.Equal(6L,solved.CoastalRaw);
    }

    [Theory]
    [InlineData(104729UL,18,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,18,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(104729UL,48,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,48,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void UnsplitBasinContractMatchesExistingMembershipOutletAndWholeTiles(ulong seed,int resolution,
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
        var plain=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,false));
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,true));
        var legacy=SuefFaultHydraulicFeasibility.Run(topology,field,plain,sea,supply);
        var quotient=SuefFaultHydraulicFeasibility.Run(topology,field,faulted,sea,supply);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var normal=SuefSparseHydraulicJunctionLab.Build(topology,field,plain,sea,supply);
        var expanded=SuefSparseHydraulicJunctionLab.Build(topology,field,faulted,sea,supply);
        var normalSolution=SuefSparseHydraulicJunctionLab.Solve(normal,sea);
        var expandedSolution=SuefSparseHydraulicJunctionLab.Solve(expanded,sea);
        clock.Restart();
        var before=SuefTierBasinContractLab.Read(normal,normalSolution,sea);
        var beforeTiles=SuefTierBasinContractLab.WholeTileWitnesses(topology,field,normal,before,sea);
        long normalMs=clock.ElapsedMilliseconds;clock.Restart();
        var after=SuefTierBasinContractLab.Read(expanded,expandedSolution,sea);
        var afterTiles=SuefTierBasinContractLab.WholeTileWitnesses(topology,field,expanded,after,sea);
        long expandedMs=clock.ElapsedMilliseconds;
        Assert.Equal(legacy.Basins.Count,before.Basins.Count);
        Assert.Equal(0,before.VerticalOutlets);Assert.Equal(0,before.MultipleBasinVertices);
        var by=legacy.Basins.ToDictionary(b=>b.Id);
        foreach(var b in before.Basins)
        {
            var old=by[normal.Nodes[b.Id].Vertex];
            Assert.Equal(old.SpillLevelSumRaw,b.LevelSumRaw);
            Assert.Equal(old.Vertices.ToArray(),b.Nodes.Select(i=>normal.Nodes[i].Vertex).ToArray());
            Assert.Equal<StrategicEdgeId?>(old.OutletEdge,normal.Links[b.OutletLink].Edge);
            Assert.Equal(old.OutletFrom,normal.Nodes[b.OutletFrom].Vertex);
            Assert.Equal(old.OutletTo,normal.Nodes[b.OutletTo].Vertex);
            Assert.Equal(old.PotentialWholeTiles.ToArray(),beforeTiles[b.Id].ToArray());
        }
        var assigned=afterTiles.Values.SelectMany(x=>x).ToArray();
        Assert.Equal(assigned.Length,assigned.Distinct().Count());
        Assert.Equal(supply.Sum(),expandedSolution.CoastalRaw);
        int projected=after.Basins.Sum(b=>b.Nodes.Select(i=>expanded.Nodes[i].Vertex).Distinct().Count());
        int tierMembers=after.Basins.Sum(b=>b.Nodes.Count);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_TIER_BASIN seed={seed} resolution={resolution} model={model} baseline={before.Basins.Count} quotient={quotient.Basins.Count} expanded={after.Basins.Count} vertical_outlets={after.VerticalOutlets} multi_basin_vertices={after.MultipleBasinVertices} repeated_outlet_edges={after.RepeatedPhysicalOutletEdges} tier_members={tierMembers} projected_members={projected} whole_tiles_before={beforeTiles.Values.Sum(x=>x.Count)} whole_tiles_after={assigned.Length} quotient_whole_tiles={quotient.Basins.Sum(b=>b.PotentialWholeTiles.Count)} audit_ms_before={normalMs} audit_ms_after={expandedMs}"));
    }
}
