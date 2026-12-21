using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefTierCoastalContactLabTests
{
    [Fact]
    public void SplitCoastCannotDrainThroughAnUnconnectedLowerLandTier()
    {
        var v=new StrategicVertexId(1);
        var graph=new SuefSparseHydraulicJunctionLab.Graph(
            new[]{new SuefSparseHydraulicJunctionLab.Node(0,v,-20,true),
                new SuefSparseHydraulicJunctionLab.Node(1,v,100,false)},
            new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,100,null)},
            new long[]{7,3},1,0,1,0,0);
        var fixedGraph=SuefTierCoastalContactLab.Attach(graph,new Dictionary<StrategicVertexId,int>{{v,1}},0);
        var solved=SuefSparseHydraulicJunctionLab.Solve(fixedGraph,0);
        Assert.Equal(new long[]{100,100,0},solved.EscapeLevels.ToArray());
        Assert.Equal(10L,solved.CoastalRaw);
        var sea=Assert.Single(fixedGraph.Links.Where(l=>l.SeaContact));
        Assert.False(sea.Vertical);Assert.Null(sea.Edge);
        var audit=SuefTierBasinContractLab.Read(fixedGraph,solved,0);
        var basin=Assert.Single(audit.Basins);
        Assert.Equal(1,basin.OutletFrom);Assert.Equal(2,basin.OutletTo);
        var replay=SuefTierWaterBalanceLab.Replay(fixedGraph,solved,audit,
            new Dictionary<int,IReadOnlyList<SuefLakeAreaBand>>());
        Assert.Empty(replay.FreeDrops);
        Assert.Equal(10L,replay.CoastalRaw);
    }

    [Fact]
    public void BelowDatumLandBasinCanUseSameLevelOceanTerminal()
    {
        var nodes=new[]{new SuefSparseHydraulicJunctionLab.Node(0,new StrategicVertexId(1),-50,false),
            new SuefSparseHydraulicJunctionLab.Node(1,new StrategicVertexId(2),0,true)};
        var graph=new SuefSparseHydraulicJunctionLab.Graph(nodes,
            new[]{new SuefSparseHydraulicJunctionLab.Link(0,1,0,new StrategicEdgeId(1))},
            new long[]{20,0},0,0,0,0,0);
        var solved=SuefSparseHydraulicJunctionLab.Solve(graph,0);
        Assert.Empty(SuefTierBasinContractLab.Read(graph,solved,0).Basins);
        var audit=SuefTierBasinContractLab.Read(graph,solved,0,new HashSet<int>{0});
        var basin=Assert.Single(audit.Basins);
        Assert.Equal(0L,basin.LevelSumRaw);
        var result=SuefTierWaterBalanceLab.Replay(graph,solved,audit,
            new Dictionary<int,IReadOnlyList<SuefLakeAreaBand>>{{basin.Id,new[]{new SuefLakeAreaBand(-50,0,1_000_000,5)}}});
        Assert.Equal(5L,result.LossRaw);Assert.Equal(15L,result.CoastalRaw);
    }

    [Theory]
    [InlineData(104729UL,SuefPlanetMorphologyLab.Model.CurrentParent)]
    [InlineData(271828UL,SuefPlanetMorphologyLab.Model.ArcBelts)]
    [InlineData(987654321UL,SuefPlanetMorphologyLab.Model.IslandChains)]
    public void PreparedConnectedOceanRetainsOrdinaryBasinsAndConservesTierReplay(ulong seed,
        SuefPlanetMorphologyLab.Model model)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var prepared=SuefNewGame.PrepareMorphologyAudit(config.World with {LandTargetPercent=35},model);
        var source=prepared.Surface.Source;var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief!;var geometry=prepared.PhysicalGeometry;long sea=world.SeaLevelRaw;
        var ocean=topology.Cells.Where(c=>world.Tiles[checked((int)c.Id.Value-1)].SurfaceCandidate!=
            FoundationFineSurfaceKind.Land).Select(c=>c.Id).ToHashSet();
        var supply=source.TileLiquidRunoffRaw;
        var original=source.Basins.ToDictionary(b=>b.Id);
        var originalFlows=source.Edges.ToDictionary(e=>e.Flow.From,e=>e.Flow);
        for(int arm=0;arm<2;arm++)
        {
            var relief=SuefFaultBankRelief.FromProjection(topology,field,
                SuefRegionalFaultLab.Project(topology,geometry,field,seed,arm!=0));
            var raw=SuefSparseHydraulicJunctionLab.Build(topology,field,relief,sea,supply,ocean,true);
            var graph=SuefTierCoastalContactLab.Attach(topology,raw,ocean,sea);
            var solution=SuefSparseHydraulicJunctionLab.Solve(graph,sea);
            var below=SuefTierCoastalContactLab.BelowDatumLandCorners(topology,graph,relief,ocean,sea);
            var audit=SuefTierBasinContractLab.Read(graph,solution,sea,below);
            var tiles=SuefTierBasinContractLab.WholeTileWitnesses(topology,field,graph,audit,sea,ocean,relief);
            var zero=SuefTierWaterBalanceLab.Replay(graph,solution,audit,
                SuefTierWaterBalanceLab.WholeTileBands(topology,relief,tiles,0L));
            long Demand(StrategicCellId id)
            {
                long temp=world.Tiles[checked((int)id.Value-1)].TemperatureRaw;
                var terrain=temp<=FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw?
                    SuefTerrainKind.FrozenWater:SuefTerrainKind.OpenWater;
                return SuefLakeLossCandidate.TileDemand(terrain,temp,prepared.Surface.Loss.CoefficientRaw);
            }
            var actual=SuefTierWaterBalanceLab.Replay(graph,solution,audit,
                SuefTierWaterBalanceLab.WholeTileBands(topology,relief,tiles,Demand));
            Assert.Equal(supply.Sum(),zero.CoastalRaw);Assert.Equal(supply.Sum(),actual.CoastalRaw+actual.LossRaw);
            Assert.Equal(zero.Flows.Count,actual.Flows.Count);
            for(int i=0;i<zero.Flows.Count;i++)Assert.InRange(actual.Flows[i].Raw,0L,zero.Flows[i].Raw);
            Assert.Equal(raw.SplitCoastalJunctions,graph.Links.Count(l=>l.SeaContact));
            if(arm==0)
            {
                Assert.Same(raw,graph);Assert.Equal(original.Count,audit.Basins.Count);
                foreach(var b in audit.Basins)
                {
                    var old=original[graph.Nodes[b.Id].Vertex];
                    Assert.Equal(old.SpillLevelSumRaw,b.LevelSumRaw);
                    Assert.Equal(old.Vertices.ToArray(),b.Nodes.Select(i=>graph.Nodes[i].Vertex).ToArray());
                    Assert.Equal<StrategicEdgeId?>(old.OutletEdge,graph.Links[b.OutletLink].Edge);
                    Assert.Equal(old.OutletFrom,graph.Nodes[b.OutletFrom].Vertex);
                    Assert.Equal(old.OutletTo,graph.Nodes[b.OutletTo].Vertex);
                    Assert.Equal(old.PotentialWholeTiles.ToArray(),tiles[b.Id].ToArray());
                }
                Assert.Equal(originalFlows.Count,zero.Flows.Count);
                foreach(var f in zero.Flows)
                {
                    var old=originalFlows[graph.Nodes[f.From].Vertex];
                    Assert.Equal<StrategicEdgeId?>(old.Edge,graph.Links[f.Link].Edge);
                    Assert.Equal(old.To,graph.Nodes[f.To].Vertex);Assert.Equal(old.FlowRaw,f.Raw);
                }
            }
            Console.WriteLine(FormattableString.Invariant(
                $"GA_TIER_COAST seed={seed} model={model} faults={arm} nodes={graph.Nodes.Count} sea_links={graph.Links.Count(l=>l.SeaContact)} basins={audit.Basins.Count} sea_level_basins={audit.Basins.Count(b=>b.LevelSumRaw==2*sea)} sea_link_outlets={audit.Basins.Count(b=>graph.Links[b.OutletLink].SeaContact)} whole_tiles={tiles.Values.Sum(t=>t.Count)} input={actual.InputRaw} loss={actual.LossRaw} coast={actual.CoastalRaw} drops_before={zero.FreeDrops.Count} drops_after={actual.FreeDrops.Count} drop_flow_after={actual.FreeDrops.Sum(d=>d.FlowRaw)}"));
        }
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,prepared.Surface);
    }
}
