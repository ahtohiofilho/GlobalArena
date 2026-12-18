using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefOverflowLakeTests
{
    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void OverflowingLakesUsePhysicalSpillLevelAndOneConservativeBasinExit(ulong seed)
    {
        var topology=GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48,0));
        var source=SuefHistoricalTerrainAudit.Generate(topology,seed,SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var profile=new SuefRetentionProjectionProfile(500_000,50_000);
        var old=SuefRetentionIntegratedCandidate.Generate(source,profile,500_000);
        var surface=SuefRetentionIntegratedCandidate.Generate(source,profile,500_000,overflowAtSpill:true);
        Assert.False(old.OverflowAtSpill);
        Assert.True(surface.OverflowAtSpill);
        Assert.Same(source,surface.Source);
        Assert.Equal(source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(0L,surface.UnmetLossRaw);
        Assert.Equal(old.Edges.Select(e=>(e.Residual.Edge,e.Residual.From,e.Residual.To)),
            surface.Edges.Select(e=>(e.Residual.Edge,e.Residual.From,e.Residual.To)));
        var basins=source.Basins.ToDictionary(b=>b.Id);
        var spill=surface.OverflowLakes.ToDictionary(b=>b.Basin);
        var lakeTiles=surface.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain)).ToArray();
        Assert.True(spill.Keys.ToHashSet().SetEquals(lakeTiles.Select(g=>g.Previous.Basin)));
        int I(ulong id)=>checked((int)id-1);
        foreach(var g in lakeTiles)
        {
            var b=spill[g.Previous.Basin];
            Assert.Equal(b.LevelSumRaw,2L*source.World.Tiles[I(g.Previous.Tile.FineStrategicCellId.Value)].ElevationRaw+
                g.Previous.CandidateDepthSumRaw);
            Assert.True(b.LevelSumRaw>2L*source.World.SeaLevelRaw);
        }
        var basinByVertex=source.Basins.SelectMany(b=>b.Vertices.Select(v=>(Vertex:v,Basin:b.Id)))
            .ToDictionary(x=>x.Vertex,x=>x.Basin);
        var exits=surface.Edges.Where(e=>basinByVertex.TryGetValue(e.Residual.From,out var b)&&
            (!basinByVertex.TryGetValue(e.Residual.To,out var t)||t!=b))
            .ToLookup(e=>basinByVertex[e.Residual.From]);
        foreach(var lake in surface.OverflowLakes)
        {
            var basin=basins[lake.Basin];
            Assert.Equal(basin.SpillLevelSumRaw,lake.LevelSumRaw);
            Assert.Equal(source.SillSumRaw(lake.OutletEdge),lake.LevelSumRaw);
            var edge=Assert.Single(exits[lake.Basin]).Residual;
            Assert.Equal(lake.OutletEdge,edge.Edge);
            Assert.Equal(lake.OutletFrom,edge.From);
            Assert.Equal(lake.OutletTo,edge.To);
            Assert.Equal(lake.OutletFlowRaw,edge.FlowRaw);
            Assert.True(edge.FlowRaw>0);
            long demand=lakeTiles.Where(g=>g.Previous.Basin==lake.Basin)
                .Sum(g=>SuefLakeLossCandidate.TileDemand(g.RefinedTerrain,
                    source.World.Tiles[I(g.Previous.Tile.FineStrategicCellId.Value)].TemperatureRaw,500_000));
            Assert.Equal(demand,surface.Loss.Requests.GetValueOrDefault(lake.OutletFrom));
        }
        Assert.All(surface.Loss.Requests.Keys,v=>Assert.Contains(surface.OverflowLakes,b=>b.OutletFrom==v));
        var noLoss=SuefRetentionIntegratedCandidate.Generate(source,profile,0,overflowAtSpill:true);
        Assert.NotEmpty(noLoss.OverflowLakes);
        Assert.Equal(source.TotalLiquidRunoffRaw,noLoss.Loss.Flow.CoastalRunoffRaw);
        Console.WriteLine(FormattableString.Invariant($"GA_WG12E seed={seed} old_lakes={old.Geometry.Lakes.Count} spill_lakes={surface.Geometry.Lakes.Count} spilling_basins={surface.OverflowLakes.Count} zero_loss_basins={noLoss.OverflowLakes.Count} lake_tiles={lakeTiles.Length} old_loss={old.Loss.Flow.TotalAppliedLossRaw} spill_loss={surface.Loss.Flow.TotalAppliedLossRaw} geometric_outlet_edges={surface.Edges.Count(e=>e.Role==SuefRetentionEdgeRole.LakeOutlet&&e.Residual.FlowRaw>0)}"));
    }
}
