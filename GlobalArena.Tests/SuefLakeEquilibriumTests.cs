using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLakeEquilibriumTests
{
    [Theory]
    [InlineData(0L,100L,0L,0L,0L,0L)]
    [InlineData(25L,125L,25L,0L,250_000L,3L)]
    [InlineData(50L,150L,50L,0L,500_000L,12L)]
    [InlineData(100L,200L,100L,0L,1_000_000L,50L)]
    [InlineData(175L,250L,100L,75L,1_000_000L,100L)]
    public void BalanceSeparatesStorageFromThroughput(long supply,long level,long loss,long outlet,long area,long storage)
    {
        var result=SuefLakeEquilibrium.Solve(supply,250L,new[]{new SuefLakeAreaBand(100L,200L,1_000_000L,100L)});
        Assert.Equal(level,result.LevelSumRaw);
        Assert.Equal(loss,result.LossRaw);Assert.Equal(outlet,result.OutletRaw);
        Assert.Equal(area,result.AreaMicro);Assert.Equal(storage,result.StorageSumRaw);
        Assert.Equal(supply,result.LossRaw+result.OutletRaw);
    }

    [Fact]
    public void LowerSpillLimitCanReduceStorageAndIncreaseExportWithoutCreatingWater()
    {
        var bands=new[]{new SuefLakeAreaBand(100L,300L,1_000_000L,100L)};
        var young=SuefLakeEquilibrium.Solve(150L,300L,bands);
        var incised=SuefLakeEquilibrium.Solve(150L,180L,bands);
        Assert.True(incised.AreaMicro<young.AreaMicro);
        Assert.True(incised.StorageSumRaw<young.StorageSumRaw);
        Assert.True(incised.OutletRaw>young.OutletRaw);
        Assert.Equal(150L,incised.LossRaw+incised.OutletRaw);
        var downstream=SuefLakeEquilibrium.Solve(incised.OutletRaw+40L,300L,bands);
        Assert.Equal(190L,incised.LossRaw+downstream.LossRaw+downstream.OutletRaw);
    }

    [Fact]
    public void FrozenAndQuantizedPartialAreaRemainConservative()
    {
        var frozen=SuefLakeEquilibrium.Solve(1L,250L,new[]{new SuefLakeAreaBand(100,200,1_000_000,0)});
        Assert.Equal(250L,frozen.LevelSumRaw);Assert.Equal(1L,frozen.OutletRaw);
        var stepped=SuefLakeEquilibrium.Solve(1L,250L,new[]{new SuefLakeAreaBand(100,102,1_000_000,100)});
        Assert.Equal(101L,stepped.LevelSumRaw);Assert.Equal(50L,stepped.PotentialLossRaw);
        Assert.Equal(1L,stepped.LossRaw);Assert.Equal(0L,stepped.OutletRaw);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    [InlineData(123456789UL)]
    public void NativeEquilibriumUsesResidualImportsOnceAndBindsCanonicalSurface(ulong seed)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium);
        var old=SuefNewGame.Prepare(config.World with {GeographyComparison=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefCalibrated});
        long beforeMs=clock.ElapsedMilliseconds;
        var prepared=SuefNewGame.Prepare(config.World);
        long afterMs=clock.ElapsedMilliseconds-beforeMs;
        var s=prepared.Surface;var a=old.Surface;
        var eq=Assert.IsType<SuefLakeEquilibrium>(s.Equilibrium);
        Assert.Null(a.Equilibrium);
        Assert.Same(s.Geometry,eq.Geometry);Assert.Same(s.Loss,eq.Loss);
        Assert.Equal(a.Source.World.SeaLevelRaw,s.Source.World.SeaLevelRaw);
        Assert.Equal(a.Source.World.Tiles.Select(t=>(t.ElevationRaw,t.TemperatureRaw,t.MoistureRaw)),
            s.Source.World.Tiles.Select(t=>(t.ElevationRaw,t.TemperatureRaw,t.MoistureRaw)));
        Assert.Equal(a.Source.Edges.ToArray(),s.Source.Edges.ToArray());
        Assert.Equal(a.Source.TotalLiquidRunoffRaw,s.Source.TotalLiquidRunoffRaw);
        Assert.Equal(s.Source.TotalLiquidRunoffRaw,s.Loss.Flow.CoastalRunoffRaw+s.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(s.Loss.TotalRequestedLossRaw,s.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(eq.Basins.Sum(r=>r.Balance.LossRaw),s.Loss.Flow.TotalAppliedLossRaw);
        Assert.Equal(eq.Basins.Count,eq.Basins.Select(r=>r.Basin).Distinct().Count());
        var byBasin=s.Source.Basins.ToDictionary(b=>b.Id);
        var byVertex=s.Loss.Flow.Vertices.ToDictionary(v=>v.Vertex);
        var byEdge=s.Loss.Flow.Edges.ToDictionary(e=>e.Edge);
        var incoming=s.Loss.Flow.Edges.ToLookup(e=>e.To);
        var balances=eq.Basins.ToDictionary(r=>r.Basin);
        foreach(var r in eq.Basins)
        {
            var b=r.Balance;var basin=byBasin[r.Basin];var members=basin.Vertices.ToHashSet();
            long local=members.Sum(v=>s.Source.VertexLocalRunoffRaw[checked((int)v.Value-1)]);
            long imported=members.Sum(v=>incoming[v].Where(e=>!members.Contains(e.From)).Sum(e=>e.FlowRaw));
            var vertex=byVertex[basin.OutletFrom];
            Assert.Equal(local+imported,b.SupplyRaw);
            Assert.Equal(vertex.LocalRaw+vertex.IncomingRaw,b.SupplyRaw);
            Assert.Equal(vertex.AppliedLossRaw,b.LossRaw);
            Assert.Equal(byEdge[r.OutletEdge].FlowRaw,b.OutletRaw);
            Assert.Equal(b.SupplyRaw,b.LossRaw+b.OutletRaw);
            Assert.True(b.LevelSumRaw<=r.SpillLevelSumRaw);
            Assert.True(b.AreaMicro>=0&&b.StorageSumRaw>=0&&b.LossRaw<=b.PotentialLossRaw);
            if(b.OutletRaw>0)Assert.Equal(r.SpillLevelSumRaw,b.LevelSumRaw);
            if(b.LevelSumRaw<r.SpillLevelSumRaw)Assert.Equal(0L,b.OutletRaw);
        }
        foreach(var row in s.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain)))
        {
            var id=row.Previous.Tile.FineStrategicCellId;
            long elevation=s.Source.World.Tiles[checked((int)id.Value-1)].ElevationRaw;
            Assert.Equal(balances[row.Previous.Basin].Balance.LevelSumRaw,2*elevation+row.Previous.CandidateDepthSumRaw);
        }
        Assert.All(s.OverflowLakes,r=>Assert.True(balances[r.Basin].Balance.OutletRaw>0));
        Assert.NotEqual(old.PhysicalIdentity,prepared.PhysicalIdentity);
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,s);
        Assert.Equal(4_000_000L,s.GameplayRiverCutoffRaw);Assert.Equal(8_000_000L,s.GameplayTributaryCutoffRaw);
        Assert.Equal(16_000_000L,s.GameplayMouthCutoffRaw);
        Assert.All(prepared.NaturalEnergy.Rivers,r=>Assert.True(s.HasGameplayRiver(r.Edge)));
        int oldWater=a.Geometry.Geometry.Count(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain));
        int newWater=s.Geometry.Geometry.Count(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain));
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_LAKE_EQ seed={seed} basins={eq.Basins.Count} closed={eq.Basins.Count(r=>r.Balance.SupplyRaw>0&&r.Balance.OutletRaw==0)} overflow={eq.Basins.Count(r=>r.Balance.OutletRaw>0)} lake_tiles={oldWater}/{newWater} lakes={a.Geometry.Lakes.Count}/{s.Geometry.Lakes.Count} rivers={a.GameplayRivers.Count}/{s.GameplayRivers.Count} loss={a.Loss.Flow.TotalAppliedLossRaw}/{s.Loss.Flow.TotalAppliedLossRaw} coast={a.Loss.Flow.CoastalRunoffRaw}/{s.Loss.Flow.CoastalRunoffRaw} area_micro={eq.Basins.Sum(r=>r.Balance.AreaMicro)} storage_sum={eq.Basins.Sum(r=>r.Balance.StorageSumRaw)} prepare_ms={beforeMs}/{afterMs}"));
        if(seed is 20261013UL or 123456789UL)
        {
            var game=config.Start();
            Assert.Equal(prepared.PhysicalIdentity,game.Geography.PhysicalIdentity);
            var normal=game.Player.Map(1_000_000L);var review=game.Player.ReviewGeography(1_000_000L,normal);
            var waterLevels=s.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
                .ToDictionary(g=>g.Previous.Tile,g=>balances[g.Previous.Basin].Balance.LevelSumRaw/2.0-s.Source.World.SeaLevelRaw);
            foreach(var tile in review.Tiles.Where(t=>waterLevels.ContainsKey(t.State.Tile)))
                Assert.Equal((double?)waterLevels[tile.State.Tile],tile.RelativeWaterLevelRaw);
            Assert.Equal(s.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
            game.Player.Advance();Assert.Equal(1UL,game.Player.Snapshot().Turn);
        }
    }
}
