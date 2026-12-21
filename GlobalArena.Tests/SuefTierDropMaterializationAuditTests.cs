using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTierDropMaterializationAuditTests
{
    [Fact]
    public void ExistingLocalCutoffRejectsSmallDropWithoutSelectingAWholeCourse()
    {
        var v=new StrategicVertexId(1);var w=new StrategicVertexId(2);var coast=new StrategicVertexId(3);
        var edge=new StrategicEdgeId(1);
        var nodes=new[]{new SuefSparseHydraulicJunctionLab.Node(0,v,0,false),
            new SuefSparseHydraulicJunctionLab.Node(1,v,100,false),
            new SuefSparseHydraulicJunctionLab.Node(2,w,110,false),
            new SuefSparseHydraulicJunctionLab.Node(3,coast,0,true)};
        var graph=new SuefSparseHydraulicJunctionLab.Graph(nodes,
            new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,100,null),
                new SuefSparseHydraulicJunctionLab.Link(1,2,110,edge),
                new SuefSparseHydraulicJunctionLab.Link(0,3,0,new StrategicEdgeId(2))},
            new long[]{1,0,4_000_000,0},1,0,0,0,0);
        var solved=SuefSparseHydraulicJunctionLab.Solve(graph,0);
        var audit=SuefTierBasinContractLab.Read(graph,solved,0);
        var result=SuefTierWaterBalanceLab.Replay(graph,solved,audit,
            new Dictionary<int,IReadOnlyList<SuefLakeAreaBand>>());
        var strict=SuefTierDropMaterializationAudit.Read(graph,result,8_000_000,new HashSet<StrategicEdgeId>{edge});
        var relaxed=SuefTierDropMaterializationAudit.Read(graph,result,4_000_000,new HashSet<StrategicEdgeId>{edge});
        Assert.Equal(4_000_000L,strict.MaximumDropRaw);
        Assert.Equal(0,strict.LocalEligible);Assert.Equal(1,relaxed.LocalEligible);
        Assert.Equal(1,relaxed.LocalEligibleWithIncomingReach);
        Assert.Equal(1,relaxed.DistinctSplitEdgesAboveLocal);
        Assert.Equal(100L,Assert.Single(relaxed.Drops).ExposedHeadSumRaw);
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    [InlineData(20261013UL,SuefPlanetMorphologyLab.Model.BalancedMultiscale)]
    [InlineData(20261014UL,SuefPlanetMorphologyLab.Model.RiftedMultiscale)]
    [InlineData(314159265UL,SuefPlanetMorphologyLab.Model.EllipticalMultiscale)]
    public void PreparedCatalogReportsExistingCutoffEligibilityWithoutChangingRiverPolicy(ulong seed,
        SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var surface=prepared.Surface;var source=surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;long sea=world.SeaLevelRaw;
        long local=surface.GameplayRiverCutoffRaw!.Value,tributary=surface.GameplayTributaryCutoffRaw!.Value,
            principal=surface.GameplayMouthCutoffRaw!.Value;
        Assert.True(local>0&&local<=tributary&&tributary<=principal);
        long reference= SuefRetentionIntegratedCandidate.ScaleCutoff(4_000_000,23_042,topology.Cells.Count);
        var ocean=topology.Cells.Where(c=>world.Tiles[checked((int)c.Id.Value-1)].SurfaceCandidate!=
            FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToHashSet();
        var relief=SuefFaultBankRelief.FromProjection(topology,field,
            SuefRegionalFaultLab.Project(topology,prepared.PhysicalGeometry,field,seed,true));
        var raw=SuefSparseHydraulicJunctionLab.Build(topology,field,relief,sea,source.TileLiquidRunoffRaw,ocean,true);
        var graph=SuefTierCoastalContactLab.Attach(topology,raw,ocean,sea);
        var solution=SuefSparseHydraulicJunctionLab.Solve(graph,sea);
        var below=SuefTierCoastalContactLab.BelowDatumLandCorners(topology,graph,relief,ocean,sea);
        var basins=SuefTierBasinContractLab.Read(graph,solution,sea,below);
        var tiles=SuefTierBasinContractLab.WholeTileWitnesses(topology,field,graph,basins,sea,ocean,relief);
        long Demand(StrategicCellId id)
        {
            long temp=world.Tiles[checked((int)id.Value-1)].TemperatureRaw;
            var terrain=temp<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
            return SuefLakeLossCandidate.TileDemand(terrain,temp,surface.Loss.CoefficientRaw);
        }
        var balance=SuefTierWaterBalanceLab.Replay(graph,solution,basins,
            SuefTierWaterBalanceLab.WholeTileBands(topology,relief,tiles,Demand));
        var split=relief.SplitEdges.ToHashSet();
        var actual=SuefTierDropMaterializationAudit.Read(graph,balance,local,split);
        var earlier=SuefTierDropMaterializationAudit.Read(graph,balance,reference,split);
        Assert.Equal(balance.InputRaw,balance.CoastalRaw+balance.LossRaw);
        Assert.Equal(balance.FreeDrops.Count,actual.Drops.Count);
        Assert.All(actual.Drops,d=>Assert.Equal(d.FlowRaw>=local,d.PassesLocalCutoff));
        Assert.Equal(actual.Drops.Count(d=>d.FlowRaw>=local),actual.LocalEligible);
        if(reference<=local)Assert.True(earlier.LocalEligible>=actual.LocalEligible);
        var largest=actual.Drops.FirstOrDefault();
        Console.WriteLine(FormattableString.Invariant(
            $"GA_DROP_GATE seed={seed} model={model} local={local} tributary={tributary} principal={principal} reference_local={reference} canonical_rivers={surface.GameplayRivers.Count} potential_drops={actual.Drops.Count} max_drop_raw={actual.MaximumDropRaw} max_drop_head={largest?.ExposedHeadSumRaw??0} local_eligible={actual.LocalEligible} eligible_incoming={actual.LocalEligibleWithIncomingReach} reference_eligible={earlier.LocalEligible} split_reaches_eligible={actual.SplitPhysicalReachesAboveLocal} split_edges_eligible={actual.DistinctSplitEdgesAboveLocal} split_edges={split.Count} runoff={balance.InputRaw} loss={balance.LossRaw}"));
        var refinement=SuefInteriorFaultTransferLab.Refine(topology,relief,graph);
        var refined=refinement.Graph;
        var refinedSolution=SuefSparseHydraulicJunctionLab.Solve(refined,sea);
        // Added paths cannot raise the minimax head of existing nodes.
        for(int i=0;i<graph.Nodes.Count;i++)
            Assert.True(refinedSolution.EscapeLevels[i]<=solution.EscapeLevels[i]);
        var refinedBasins=SuefTierBasinContractLab.Read(refined,refinedSolution,sea,below);
        var refinedTiles=SuefTierBasinContractLab.WholeTileWitnesses(topology,field,refined,refinedBasins,sea,ocean,relief);
        var refinedBalance=SuefTierWaterBalanceLab.Replay(refined,refinedSolution,refinedBasins,
            SuefTierWaterBalanceLab.WholeTileBands(topology,relief,refinedTiles,Demand));
        Assert.Equal(balance.InputRaw,refinedBalance.CoastalRaw+refinedBalance.LossRaw);
        Assert.Equal(graph.Sources.Sum(),refined.Sources.Sum());
        var refinedGate=SuefTierDropMaterializationAudit.Read(refined,refinedBalance,local,split);
        var refinedEarlier=SuefTierDropMaterializationAudit.Read(refined,refinedBalance,reference,split);
        int interiorDrops=refinedBalance.FreeDrops.Count(d=>refined.Nodes[refined.Links[d.Link].A].InteriorEdge.HasValue);
        int changedHeads=Enumerable.Range(0,graph.Nodes.Count).Count(i=>solution.EscapeLevels[i]!=refinedSolution.EscapeLevels[i]);
        Console.WriteLine(FormattableString.Invariant(
            $"GA_INTERIOR_GATE seed={seed} model={model} refined_edges={refinement.RefinedEdges} added_nodes={refinement.InteriorNodes} interior_vertical_links={refinement.InteriorVerticalLinks} unresolved_crossings={refinement.BetweenSampleCrossings} changed_old_heads={changedHeads} old_drops={actual.Drops.Count} new_drops={refinedGate.Drops.Count} interior_drops={interiorDrops} old_max_flow={actual.MaximumDropRaw} new_max_flow={refinedGate.MaximumDropRaw} local_eligible={refinedGate.LocalEligible} reference_eligible={refinedEarlier.LocalEligible} loss_before={balance.LossRaw} loss_after={refinedBalance.LossRaw}"));
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,surface);
    }
}
