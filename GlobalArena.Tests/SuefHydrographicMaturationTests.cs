using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefHydrographicMaturationTests
{
    [Fact]
    public void IncisionIsBoundedByAvailableHeadAndRespondsToFlowAndMaturity()
    {
        long D(long h,long q,long m)=>SuefHydrographicMaturation.IncisionDepth(h,q,m,0.012,23_042);
        Assert.Equal(0L,D(100_000,16_000_000,0));
        Assert.Equal(0L,D(100_000,0,1_000_000));
        Assert.Equal(0L,D(0,16_000_000,1_000_000));
        long young=D(100_000,1_000_000,250_000);
        Assert.True(young>0);
        Assert.True(D(100_000,1_000_000,750_000)>young);
        Assert.True(D(100_000,4_000_000,250_000)>young);
        Assert.Equal(100_000L,D(100_000,long.MaxValue,1_000_000));
        var ages=Enumerable.Range(1,32).Select(i=>SuefHydrographicMaturation.MaturityMicro(123UL,new StrategicVertexId((ulong)i))).ToArray();
        Assert.All(ages,m=>Assert.InRange(m,0L,1_000_000L));
        Assert.True(ages.Distinct().Count()>1);
        Assert.Equal(ages,Enumerable.Range(1,32).Select(i=>SuefHydrographicMaturation.MaturityMicro(123UL,new StrategicVertexId((ulong)i))).ToArray());
    }

    [Theory]
    [InlineData(123456789UL)]
    [InlineData(20261013UL)]
    [InlineData(104729UL)]
    [InlineData(4294967291UL)]
    public void NativeMaturationChangesSharedOutletGeometryAndConservesWater(ulong seed)
    {
        var clock=System.Diagnostics.Stopwatch.StartNew();
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefMatured);
        var prior=SuefNewGame.Prepare(config.World with {GeographyComparison=SuefHistoricalTerrainAudit.Mode.DenseMicroReliefEquilibrium});
        long oldMs=clock.ElapsedMilliseconds;
        var prepared=SuefNewGame.Prepare(config.World);
        long newMs=clock.ElapsedMilliseconds-oldMs;
        var a=prior.Surface;var b=prepared.Surface;
        var p=a.Source.SharedRelief!;var q=b.Source.SharedRelief!;
        Assert.Null(p.OutletIncisions);
        var cuts=Assert.IsAssignableFrom<IReadOnlyList<SuefOutletIncision>>(q.OutletIncisions);
        var oldEq=Assert.IsType<SuefLakeEquilibrium>(a.Equilibrium);
        var eq=Assert.IsType<SuefLakeEquilibrium>(b.Equilibrium);
        long sea=a.Source.World.SeaLevelRaw;
        Assert.Equal(sea,b.Source.World.SeaLevelRaw);
        int I(ulong id)=>checked((int)id-1);
        var oldBalances=oldEq.Basins.ToDictionary(r=>r.Basin);
        var oldBasins=a.Source.Basins.ToDictionary(r=>r.Id);
        var byFrom=a.Source.Edges.ToDictionary(r=>r.Flow.From,r=>r.Flow.To);
        foreach(var c in cuts)
        {
            var original=oldBalances[c.Basin];
            var basin=oldBasins[c.Basin];
            Assert.Equal(original.Balance.OutletRaw,c.OutletFlowRaw);
            Assert.Equal(basin.OutletEdge,c.Edge);
            var terminal=basin.OutletFrom;
            while(byFrom.TryGetValue(terminal,out var next))terminal=next;
            Assert.Equal(terminal,c.System);
            Assert.Equal(SuefHydrographicMaturation.MaturityMicro(seed,terminal),c.MaturityMicro);
            Assert.InRange(c.DepthRaw,1L,c.CrestRaw-c.BaseRaw);
            Assert.True(c.BaseRaw>sea);
            Assert.Equal(p.Boundaries[I(c.Edge.Value)].MaximumSampleRaw,c.CrestRaw);
            Assert.True(q.Boundaries[I(c.Edge.Value)].MaximumSampleRaw<=c.CrestRaw-c.DepthRaw);
        }
        long maxCut=cuts.Select(c=>c.DepthRaw).DefaultIfEmpty(0L).Max();
        void Sample(long before,long after)
        {
            Assert.InRange(before-after,0L,maxCut);
            Assert.Equal(before>sea,after>sea);
            if(before<=sea)Assert.Equal(before,after);
        }
        int changedCenters=0,changedVertices=0,changedBoundaries=0;
        for(int i=0;i<p.Tiles.Count;i++)
        {
            Sample(p.Tiles[i].CenterRaw,q.Tiles[i].CenterRaw);
            Assert.Equal(q.Tiles[i].CenterRaw,b.Source.World.Tiles[i].ElevationRaw);
            Assert.Equal(a.Source.World.Tiles[i].MoistureRaw,b.Source.World.Tiles[i].MoistureRaw);
            if(p.Tiles[i].CenterRaw!=q.Tiles[i].CenterRaw)changedCenters++;
        }
        for(int i=0;i<p.VertexElevationRaw.Count;i++)
        {
            Sample(p.VertexElevationRaw[i],q.VertexElevationRaw[i]);
            if(p.VertexElevationRaw[i]!=q.VertexElevationRaw[i])changedVertices++;
        }
        for(int i=0;i<p.Boundaries.Count;i++)
        {
            var x=p.Boundaries[i];var y=q.Boundaries[i];
            Sample(x.Quarter.HeightRaw,y.Quarter.HeightRaw);
            Sample(x.Midpoint.HeightRaw,y.Midpoint.HeightRaw);
            Sample(x.ThreeQuarter.HeightRaw,y.ThreeQuarter.HeightRaw);
            if(x.MaximumSampleRaw!=y.MaximumSampleRaw)changedBoundaries++;
        }
        if(cuts.Count>0)Assert.True(changedBoundaries>0);
        var oldVolcanic=Assert.IsType<FoundationVolcanicProjection>(a.Source.World.Volcanism);
        var newVolcanic=Assert.IsType<FoundationVolcanicProjection>(b.Source.World.Volcanism);
        Assert.Equal(oldVolcanic.Field.Foci.ToArray(),newVolcanic.Field.Foci.ToArray());
        Assert.Equal(oldVolcanic.GeothermalMicro.ToArray(),newVolcanic.GeothermalMicro.ToArray());
        Assert.Equal(b.Source.TotalLiquidRunoffRaw,b.Loss.Flow.TotalAppliedLossRaw+b.Loss.Flow.CoastalRunoffRaw);
        Assert.All(eq.Basins,r=>Assert.Equal(r.Balance.SupplyRaw,r.Balance.LossRaw+r.Balance.OutletRaw));
        Assert.NotEqual(prior.PhysicalIdentity,prepared.PhysicalIdentity);
        SuefPhysicalGeographySignature.RequireExact(prepared.PhysicalIdentity,b);
        Assert.Equal(4_000_000L,b.GameplayRiverCutoffRaw);Assert.Equal(8_000_000L,b.GameplayTributaryCutoffRaw);
        Assert.Equal(16_000_000L,b.GameplayMouthCutoffRaw);
        Assert.All(prepared.NaturalEnergy.Rivers,r=>Assert.True(b.HasGameplayRiver(r.Edge)));
        var oldWater=a.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain)).Select(g=>g.Previous.Tile).ToHashSet();
        var newWater=b.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain)).Select(g=>g.Previous.Tile).ToHashSet();
        Console.WriteLine(FormattableString.Invariant($"GA_WORLDGEN_EROSION seed={seed} cuts={cuts.Count} systems={cuts.Select(c=>c.System).Distinct().Count()} max_cut={maxCut} changed_centers={changedCenters} changed_vertices={changedVertices} changed_boundaries={changedBoundaries} lake_tiles={oldWater.Count}/{newWater.Count} lake_tiles_removed={oldWater.Except(newWater).Count()} lake_tiles_added={newWater.Except(oldWater).Count()} lakes={a.Geometry.Lakes.Count}/{b.Geometry.Lakes.Count} rivers={a.GameplayRivers.Count}/{b.GameplayRivers.Count} coast={a.Loss.Flow.CoastalRunoffRaw}/{b.Loss.Flow.CoastalRunoffRaw} runoff={a.Source.TotalLiquidRunoffRaw}/{b.Source.TotalLiquidRunoffRaw} storage={oldEq.Basins.Sum(r=>r.Balance.StorageSumRaw)}/{eq.Basins.Sum(r=>r.Balance.StorageSumRaw)} prepare_ms={oldMs}/{newMs}"));
        if(seed is 123456789UL or 20261013UL)
        {
            var game=config.Start();
            Assert.Equal(prepared.PhysicalIdentity,game.Geography.PhysicalIdentity);
            var normal=game.Player.Map(1_000_000L);var review=game.Player.ReviewGeography(1_000_000L,normal);
            Assert.True(review.CalibratedRelief);
            Assert.All(review.PhysicalVertices,v=>Assert.Equal((long?)(q.VertexElevationRaw[I(v.Id.Value)]-sea),v.RelativeElevationRaw));
            Assert.Equal(b.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
            game.Player.Advance();Assert.Equal(1UL,game.Player.Snapshot().Turn);
        }
    }
}
