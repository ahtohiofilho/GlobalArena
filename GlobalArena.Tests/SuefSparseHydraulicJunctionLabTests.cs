using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefSparseHydraulicJunctionLabTests
{
    [Fact]
    public void ExplicitHighToLowTransferPreservesMassAndDistinguishesDrownedStep()
    {
        var v=new StrategicVertexId(1);var coast=new StrategicVertexId(2);
        var nodes=new[]{new SuefSparseHydraulicJunctionLab.Node(0,v,0,false),
            new SuefSparseHydraulicJunctionLab.Node(1,v,100,false),
            new SuefSparseHydraulicJunctionLab.Node(2,coast,0,true)};
        SuefSparseHydraulicJunctionLab.Graph Graph(long downstreamSill)=>new(nodes,
            new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,100,null),
                new SuefSparseHydraulicJunctionLab.Link(0,2,downstreamSill,new StrategicEdgeId(1))},
            new long[]{3,7,0},1,0,0,0,0);
        var free=SuefSparseHydraulicJunctionLab.Solve(Graph(0),0);
        Assert.Equal(new long[]{0,100,0},free.EscapeLevels.ToArray());
        Assert.Equal(10L,free.CoastalRaw);
        var drop=Assert.Single(free.FreeDropCandidates);
        Assert.Equal(v,drop.Vertex);Assert.Equal(7L,drop.FlowRaw);
        Assert.Equal(100L,drop.UpperFloorSumRaw-drop.LowerFloorSumRaw);
        var drowned=SuefSparseHydraulicJunctionLab.Solve(Graph(120),0);
        Assert.Equal(new long[]{120,120,0},drowned.EscapeLevels.ToArray());
        Assert.Empty(drowned.FreeDropCandidates);
        Assert.Equal(10L,drowned.CoastalRaw);
    }

    [Theory]
    [InlineData(104729UL,18,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,18,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(104729UL,48,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,48,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void SparseExpansionRetainsNormalEscapeLevelsAndQuantifiesLandFaultTransfers(ulong seed,int resolution,
        SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var field=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,model);
        var heights=field.Tiles.Select(t=>t.CenterRaw).OrderBy(h=>h).ToArray();
        long sea=heights[(int)Math.Floor(heights.Length*0.65)];
        var supply=field.Tiles.Select(t=>t.CenterRaw>sea?1_000_000L:0L).ToArray();
        var plain=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,false));
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,true));
        var lower0=SuefFaultHydraulicFeasibility.Run(topology,field,plain,sea,supply);
        var lower1=SuefFaultHydraulicFeasibility.Run(topology,field,faulted,sea,supply);
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var normal=SuefSparseHydraulicJunctionLab.Build(topology,field,plain,sea,supply);
        var normalResult=SuefSparseHydraulicJunctionLab.Solve(normal,sea);
        long normalMs=clock.ElapsedMilliseconds;clock.Restart();
        var expanded=SuefSparseHydraulicJunctionLab.Build(topology,field,faulted,sea,supply);
        var result=SuefSparseHydraulicJunctionLab.Solve(expanded,sea);
        long expandedMs=clock.ElapsedMilliseconds;
        Assert.Equal(0,normal.ExtraNodes);Assert.Equal(0,normal.ExtraLongitudinalLinks);
        Assert.Equal(lower0.SpillLevelsSumRaw.Count,normal.Nodes.Count);
        foreach(var node in normal.Nodes)
            Assert.Equal(lower0.SpillLevelsSumRaw[node.Vertex],normalResult.EscapeLevels[node.Index]);
        Assert.Equal(normal.Nodes.Count+expanded.ExtraNodes,expanded.Nodes.Count);
        Assert.Equal(supply.Sum(),normalResult.CoastalRaw);
        Assert.Equal(normalResult.CoastalRaw,result.CoastalRaw);
        Assert.Equal(expanded.Nodes.Count,result.ReachedNodes);
        Assert.All(result.FreeDropCandidates,d=>
        {
            Assert.True(d.FlowRaw>0);
            Assert.True(d.UpperFloorSumRaw>d.LowerFloorSumRaw);
            Assert.True(d.UpperFloorSumRaw>d.LowerSpillSumRaw);
        });
        int different=expanded.Nodes.GroupBy(n=>n.Vertex).Count(g=>
            g.Min(n=>result.EscapeLevels[n.Index])!=lower1.SpillLevelsSumRaw[g.Key]);
        int distinct=expanded.Nodes.GroupBy(n=>n.Vertex).Count(g=>
            g.Select(n=>result.EscapeLevels[n.Index]).Distinct().Count()>1);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_JUNCTION seed={seed} resolution={resolution} model={model} normal_nodes={normal.Nodes.Count} expanded_nodes={expanded.Nodes.Count} extra_nodes={expanded.ExtraNodes} normal_links={normal.Links.Count} expanded_links={expanded.Links.Count} parallel_links={expanded.ExtraLongitudinalLinks} split_coast={expanded.SplitCoastalJunctions} crossing_profiles={expanded.CrossingProfiles} elevated_coast_before={normal.ElevatedCoastalRoots} elevated_coast_after={expanded.ElevatedCoastalRoots} lower_envelope_different={different} distinct_escape_tiers={distinct} vertical_routes={result.VerticalRoutes} upward_spills={result.UpwardSpillRoutes} free_drop_candidates={result.FreeDropCandidates.Count} free_drop_flow={result.FreeDropCandidates.Sum(d=>d.FlowRaw)} runoff={result.CoastalRaw} normal_ms={normalMs} expanded_ms={expandedMs}"));
    }
}
