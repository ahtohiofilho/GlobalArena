using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefFaultOceanSourceAuditTests
{
    [Fact]
    public void SubmergedConnectionRequiresBothBanksBelowDatumAtSamePoint()
    {
        var a=new SuefFaultBankRelief.Profile(0,100,100,100,100);
        var b=new SuefFaultBankRelief.Profile(100,0,0,0,0);
        Assert.Equal(100L,SuefFaultOceanContactLab.CrossingCrestSumRaw(a,b));
        Assert.Equal(0L,SuefFaultOceanContactLab.CrossingCrestSumRaw(a,a));
        var lower=new SuefFaultBankRelief.Profile(-100,-100,-100,-100,-100);
        var upper=new SuefFaultBankRelief.Profile(10,20,30,40,50);
        Assert.Equal(20L,SuefFaultOceanContactLab.CrossingCrestSumRaw(lower,upper));
        Assert.Equal(20L,SuefFaultOceanContactLab.CrossingCrestSumRaw(upper,lower));
        var c=new SuefFaultBankRelief.Profile(0,3,3,3,3);
        var d=new SuefFaultBankRelief.Profile(2,0,0,0,0);
        Assert.Equal(3L,SuefFaultOceanContactLab.CrossingCrestSumRaw(c,d));
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void PreparedClimateAndConnectedOceanProvideMatchedPhysicalSourceWitness(ulong seed,
        SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var source=prepared.Surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;var geometry=prepared.PhysicalGeometry;
        Assert.True(world.UsesConnectedOcean);Assert.True(source.UsesGradientRunoff);
        long sea=world.SeaLevelRaw;
        var ocean=topology.Cells.Where(c=>world.Tiles[checked((int)c.Id.Value-1)].SurfaceCandidate!=
            FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToHashSet();
        var supply=source.TileLiquidRunoffRaw;
        var plain=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,false));
        var faulted=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,geometry,field,seed,true));
        var before=SuefFaultOceanContactLab.Read(topology,plain,sea);
        var after=SuefFaultOceanContactLab.Read(topology,faulted,sea);
        Assert.True(ocean.SetEquals(before.CenterOnly.OceanTiles));
        Assert.Equal(0,before.SplitCoastalEdges);Assert.Equal(0,before.SplitBlockedEdges);
        foreach(var read in new[]{before,after})
        {
            Assert.Equal(read.CenterOnly.Components.Sum(c=>c.Tiles.Count),read.Sampled.Components.Sum(c=>c.Tiles.Count));
            Assert.Equal(read.Sampled.Components.Sum(c=>c.Tiles.Count),
                read.Sampled.Components.SelectMany(c=>c.Tiles).Distinct().Count());
            Assert.True(read.SampledSeaFacingWalls<=read.SplitCoastalEdges);
        }
        var normal=SuefSparseHydraulicJunctionLab.Build(topology,field,plain,sea,supply,ocean,true);
        var normalResult=SuefSparseHydraulicJunctionLab.Solve(normal,sea);
        Assert.Equal(source.SpillLevelsSumRaw.Count,normal.Nodes.Count);
        foreach(var n in normal.Nodes)
        {
            Assert.Equal(source.VertexLocalRunoffRaw[checked((int)n.Vertex.Value-1)],normal.Sources[n.Index]);
            Assert.Equal(source.SpillLevelsSumRaw[n.Vertex],normalResult.EscapeLevels[n.Index]);
        }
        // Fixed prepared mask and climate isolate the bank-specific source
        // change; a separate sampled-ocean mask is only a diagnostic.
        var expanded=SuefSparseHydraulicJunctionLab.Build(topology,field,faulted,sea,supply,ocean,true);
        var expandedResult=SuefSparseHydraulicJunctionLab.Solve(expanded,sea);
        Assert.Equal(source.TotalLiquidRunoffRaw,normalResult.CoastalRaw);
        Assert.Equal(normalResult.CoastalRaw,expandedResult.CoastalRaw);
        int changedSources=expanded.Nodes.GroupBy(n=>n.Vertex).Count(g=>
            g.Sum(n=>expanded.Sources[n.Index])!=source.VertexLocalRunoffRaw[checked((int)g.Key.Value-1)]);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_FAULT_OCEAN_SOURCE seed={seed} model={model} ocean_before={before.CenterOnly.OceanTiles.Count} sampled_before={before.Sampled.OceanTiles.Count} ocean_after={after.CenterOnly.OceanTiles.Count} sampled_after={after.Sampled.OceanTiles.Count} changed_mask_before={before.ChangedOceanTiles} changed_mask_after={after.ChangedOceanTiles} blocked_before={before.BlockedBelowDatumEdges} blocked_after={after.BlockedBelowDatumEdges} split_blocked={after.SplitBlockedEdges} split_coast_edges={after.SplitCoastalEdges} sea_facing_walls={after.SampledSeaFacingWalls} split_coast_vertices={after.SplitCoastalVertices} lowest_not_ocean={after.LowestTierWithoutOceanBank} elevated_ocean_vertices={after.ElevatedOceanBankVertices} fixed_mask_extra_nodes={expanded.ExtraNodes} changed_source_vertices={changedSources} runoff={expandedResult.CoastalRaw} free_drops={expandedResult.FreeDropCandidates.Count} drop_flow={expandedResult.FreeDropCandidates.Sum(d=>d.FlowRaw)}"));
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,prepared.Surface);
    }
}
