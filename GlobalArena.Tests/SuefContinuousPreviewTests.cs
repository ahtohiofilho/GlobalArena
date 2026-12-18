using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefContinuousPreviewTests
{
    [Theory]
    [InlineData(20261013UL,null)]
    [InlineData(20261014UL,null)]
    [InlineData(20261013UL,SuefHistoricalTerrainAudit.Mode.Current)]
    [InlineData(20261013UL,SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail)]
    [InlineData(20261014UL,SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail)]
    [InlineData(20261013UL,SuefHistoricalTerrainAudit.Mode.DiffuseDepressions)]
    [InlineData(20261013UL,SuefHistoricalTerrainAudit.Mode.DenseMicroRelief)]
    public void MilitaryPreviewStartsBoundContinuousGeographyWithoutChangingNormalScope(ulong seed,SuefHistoricalTerrainAudit.Mode? comparison)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,geographyComparison:comparison);
        var game=config.Start();
        var surface=game.Geography.Surface;
        var source=surface.Source;
        Assert.True(source.UsesSampledBoundaries);
        Assert.True(surface.OverflowAtSpill);
        Assert.Equal(2_000_000L,surface.GameplayRiverCutoffRaw);
        Assert.Equal(8_000_000L,surface.GameplayMouthCutoffRaw);
        Assert.Equal(2_000_000L,surface.GameplayTributaryCutoffRaw);
        Assert.Equal(comparison.HasValue,source.UsesGradientRunoff);
        if(comparison==SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail)
            Assert.Equal(seed==20261013UL?209163L:368224L,source.World.SeaLevelRaw);
        if(comparison==SuefHistoricalTerrainAudit.Mode.Current)
            Assert.Equal(-136804L,source.World.SeaLevelRaw);
        Assert.NotNull(source.SharedRelief);
        Assert.Equal(FoundationThermalRunoffProfile.SnowTransitionAudit,source.ThermalProfile);
        Assert.Equal(SuefPhysicalGeographySignature.ContinuousFormatVersion,game.Geography.PhysicalIdentity.FormatVersion);
        Assert.Equal(game.Geography.PhysicalIdentity,SuefPhysicalGeographySignature.Compute(surface));
        Assert.Equal(source.TotalLiquidRunoffRaw,surface.Loss.Flow.CoastalRunoffRaw+surface.Loss.Flow.TotalAppliedLossRaw);
        var player=game.Player;
        var before=player.Snapshot();
        Assert.Equal(0UL,before.Turn);
        var normal=player.Map(1_000_000);
        var review=player.ReviewGeography(1_000_000,normal);
        Assert.True(review.GeographyReview);
        Assert.Equal(source.World.Tiles.Count,review.Tiles.Count);
        Assert.True(normal.Tiles.Count<review.Tiles.Count);
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        var alternate=player.ReviewGeography(4_000_000,normal);
        Assert.Equal(review.Rivers,alternate.Rivers);
        Assert.All(normal.Rivers,r=>Assert.True(surface.HasGameplayRiver(r.Edge.FineStrategicEdgeId)));
        var known=normal.Tiles.Select(t=>t.State.Tile).ToHashSet();
        var vertices=normal.Tiles.SelectMany(t=>t.Boundary).ToHashSet();
        Assert.True(vertices.SetEquals(normal.PhysicalVertices.Select(v=>v.Id)));
        var lakeLevels=surface.Geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .ToDictionary(g=>g.Previous.Tile.FineStrategicCellId,g=>
                source.World.Tiles[checked((int)g.Previous.Tile.FineStrategicCellId.Value-1)].ElevationRaw
                -source.World.SeaLevelRaw+g.Previous.CandidateDepthSumRaw/2.0);
        Assert.All(review.Tiles,t=>
        {
            int i=checked((int)t.State.Tile.FineStrategicCellId.Value-1);
            Assert.Equal((long?)(source.World.Tiles[i].ElevationRaw-source.World.SeaLevelRaw),t.RelativeElevationRaw);
            var id=t.State.Tile.FineStrategicCellId;
            double? expectedWater=lakeLevels.TryGetValue(id,out double level)?level:
                SuefRetentionTopologyAudit.IsLake(surface.TerrainAt(id))?0.0:null;
            Assert.Equal(expectedWater,t.RelativeWaterLevelRaw);
            if(lakeLevels.ContainsKey(id))Assert.True(t.RelativeWaterLevelRaw>t.RelativeElevationRaw);
            if(!known.Contains(t.State.Tile))
            {
                Assert.False(t.State.KnownByScouts);
                Assert.False(t.State.UnitVisible);
                Assert.False(t.State.CommercialVisible);
                Assert.Null(t.State.LocalMinerals);
            }
        });
        Assert.All(review.PhysicalVertices,v=>Assert.Equal(
            (long?)(source.SharedRelief!.VertexElevationRaw[checked((int)v.Id.Value-1)]-source.World.SeaLevelRaw),v.RelativeElevationRaw));
        var again=player.Map(1_000_000);
        Assert.Equal(normal.Tiles.Select(t=>t.State.Tile),again.Tiles.Select(t=>t.State.Tile));
        Assert.Equal(before.Turn,player.Snapshot().Turn);
        if(seed==20261013UL)
        {
            player.Advance();
            Assert.Equal(1UL,player.Snapshot().Turn);
        }
    }

    [Fact]
    public void DefaultMilitaryProfileRemainsHistoricalAndVolcanicMixIsRejected()
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,7);
        Assert.False(config.World.ContinuousGeography);
        Assert.Null(config.World.GeographyComparison);
        Assert.Throws<ArgumentException>(()=>SuefExperimentalStartup.MilitaryCandidate(20261013UL,48,7,geographyComparison:SuefHistoricalTerrainAudit.Mode.HistoricalWithDetail));
        var options=config.World with {Physical=new GoldbergParameters(12,0),Regional=new GoldbergParameters(2,0)};
        var original=SuefNewGame.Prepare(options);
        Assert.False(original.Surface.Source.UsesSampledBoundaries);
        Assert.False(original.Surface.OverflowAtSpill);
        Assert.Null(original.Surface.GameplayRiverCutoffRaw);
        Assert.Null(original.Surface.GameplayMouthCutoffRaw);
        Assert.Null(original.Surface.GameplayTributaryCutoffRaw);
        Assert.Null(original.Surface.Source.SharedRelief);
        Assert.Equal(FoundationThermalRunoffProfile.R243Q,original.Surface.Source.ThermalProfile);
        Assert.Equal(SuefPhysicalGeographySignature.CurrentFormatVersion,original.PhysicalIdentity.FormatVersion);
        Assert.Throws<ArgumentException>(()=>SuefNewGame.Prepare(options with {ContinuousGeography=true,VolcanicGeography=true}));
    }
}
