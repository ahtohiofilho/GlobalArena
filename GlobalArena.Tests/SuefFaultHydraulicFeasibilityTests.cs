using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultHydraulicFeasibilityTests
{
    [Fact]
    public void LowerEnvelopeIncludesBetweenSampleCrestWithoutAveragingBanks()
    {
        var a=new SuefFaultBankRelief.Profile(0,100,100,100,100);
        var b=new SuefFaultBankRelief.Profile(100,0,0,0,0);
        Assert.Equal(100L,SuefFaultHydraulicFeasibility.LowerEnvelopeSillSumRaw(a,b));
        Assert.Equal(200L,SuefFaultHydraulicFeasibility.LowerEnvelopeSillSumRaw(a,a));
        var upper=new SuefFaultBankRelief.Profile(500,500,500,500,500);
        var lower=new SuefFaultBankRelief.Profile(-10,-20,-30,-40,-50);
        Assert.Equal(-20L,SuefFaultHydraulicFeasibility.LowerEnvelopeSillSumRaw(upper,lower));
        Assert.Equal(-20L,SuefFaultHydraulicFeasibility.LowerEnvelopeSillSumRaw(lower,upper));
        // Fractional crossing crest: ceil in doubled units is conservative.
        var c=new SuefFaultBankRelief.Profile(0,3,3,3,3);
        var d=new SuefFaultBankRelief.Profile(2,0,0,0,0);
        Assert.Equal(3L,SuefFaultHydraulicFeasibility.LowerEnvelopeSillSumRaw(c,d));
    }

    [Theory]
    [InlineData(104729UL,18,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,18,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(314159265UL,48,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    [InlineData(987654321UL,48,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void SameGraphAndSourcesRetainMassAndDisabledPhysicalReadings(ulong seed,int resolution,
        SuefPlanetMorphologyLab.Model model)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution,0));
        IWorldGenerator generator=new DeterministicWorldGenerator();
        var geometry=generator.Generate(new WorldGenerationRequest(new WorldSeed(seed),
            WorldGenerationVersion.Initial,topology.Parameters)).StrategicSphericalGeometry;
        var field=SuefRegionalFaultLab.SampleParent(topology,geometry,seed,model);
        var centers=field.Tiles.Select(t=>t.CenterRaw).OrderBy(h=>h).ToArray();
        long sea=centers[(int)Math.Floor(centers.Length*0.65)];
        var runoff=field.Tiles.Select(t=>t.CenterRaw>sea?1_000_000L:0L).ToArray();
        var plain=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,false));
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,true));
        var before=SuefFaultHydraulicFeasibility.Run(topology,field,plain,sea,runoff);
        var after=SuefFaultHydraulicFeasibility.Run(topology,field,faulted,sea,runoff);
        Assert.Equal(field.VertexElevationRaw.Select(h=>2*h).ToArray(),before.FloorsSumRaw.ToArray());
        Assert.Equal(field.Boundaries.Select(e=>2*e.MaximumSampleRaw).ToArray(),before.SillsSumRaw.ToArray());
        Assert.Equal(0,before.BankSwitchEdges);
        Assert.Equal(0,before.JunctionCollapseVertices);
        Assert.Equal(0,before.ElevatedCoastalBankCorners);
        Assert.Equal(before.LandCells,after.LandCells);
        Assert.Equal(before.CoastVertices,after.CoastVertices);
        Assert.Equal(runoff.Sum(),before.CoastalRaw);
        Assert.Equal(before.CoastalRaw,after.CoastalRaw);
        Assert.Equal(before.SpillLevelsSumRaw.Keys.OrderBy(x=>x.Value),after.SpillLevelsSumRaw.Keys.OrderBy(x=>x.Value));
        foreach(var result in new[]{before,after})
        {
            var from=result.Edges.ToDictionary(e=>e.Flow.From,e=>e.Flow.To);
            // No cycle and no uphill hydraulic head in the actual spill
            // result. Cached completion keeps this linear in graph size.
            var settled=new HashSet<StrategicVertexId>();
            foreach(var edge in result.Edges)
            {
                Assert.True(result.SpillLevelsSumRaw[edge.Flow.From]>=result.SpillLevelsSumRaw[edge.Flow.To]);
                Assert.True(result.SpillLevelsSumRaw[edge.Flow.From]>=edge.BankSillSumRaw);
                var visiting=new HashSet<StrategicVertexId>();var at=edge.Flow.From;
                while(!settled.Contains(at)&&from.TryGetValue(at,out var next))
                {Assert.True(visiting.Add(at));at=next;}
                settled.UnionWith(visiting);
            }
        }
        int changedFloors=before.FloorsSumRaw.Zip(after.FloorsSumRaw,(a,b)=>a!=b).Count(v=>v);
        int changedSills=before.SillsSumRaw.Zip(after.SillsSumRaw,(a,b)=>a!=b).Count(v=>v);
        int changedLevels=before.SpillLevelsSumRaw.Count(p=>p.Value!=after.SpillLevelsSumRaw[p.Key]);
        var old=before.Edges.ToDictionary(e=>e.Flow.Edge,e=>e.Flow);
        int changedFlows=after.Edges.Count(e=>!old.TryGetValue(e.Flow.Edge,out var row)||row!=e.Flow);
        int removed=old.Keys.Except(after.Edges.Select(e=>e.Flow.Edge)).Count();
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_HYDRO seed={seed} model={model} resolution={resolution} vertices={topology.Vertices.Count} edges={topology.Edges.Count} split_edges={faulted.SplitEdgeCount} land={after.LandCells} coast_vertices={after.CoastVertices} changed_floors={changedFloors} changed_sills={changedSills} changed_levels={changedLevels} changed_flows={changedFlows} removed_flows={removed} basins_before={before.Basins.Count} basins_after={after.Basins.Count} switch_edges={after.BankSwitchEdges} collapsed_junctions={after.JunctionCollapseVertices} elevated_coastal_corners={after.ElevatedCoastalBankCorners} runoff={after.CoastalRaw} projection_ms_before={before.ProjectionMilliseconds} projection_ms_after={after.ProjectionMilliseconds} solve_ms_before={before.SolveMilliseconds} solve_ms_after={after.SolveMilliseconds}"));
    }
}
