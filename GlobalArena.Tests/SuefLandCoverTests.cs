using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLandCoverTests
{
    [Fact]
    public void CoverUsesExistingClimateResponseRatherThanAltitudeClass()
    {
        var dry=SuefLandCoverReading.FromClimate(100_000,0);
        var medium=SuefLandCoverReading.FromClimate(425_000,0);
        var wet=SuefLandCoverReading.FromClimate(750_000,0);
        Assert.Equal(0,dry.ForestMicro);
        Assert.Equal(500_000,medium.ForestMicro);
        Assert.Equal(1_000_000,wet.ForestMicro);
        Assert.Equal(0,wet.SnowMicro);
        var cold=SuefLandCoverReading.FromClimate(750_000,-625_000);
        Assert.Equal(500_000,cold.SnowMicro);
        Assert.Equal(500_000,cold.ForestMicro);
        Assert.Equal(0,SuefLandCoverReading.FromClimate(750_000,-700_000).ForestMicro);
    }

    [Theory]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    public void HighlandCoverIsIndependentOfLegacyTerrainAndDoesNotChangeRiverMask(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroRelief);
        var game=config.Start();
        var surface=game.Geography.Surface;
        var normal=game.Player.Map(1_000_000);
        var review=game.Player.ReviewGeography(1_000_000,normal);
        int highland=0,forestedHighland=0,mountain=0,forestedMountain=0;
        var normalById=normal.Tiles.ToDictionary(t=>t.State.Tile);
        foreach(var tile in review.Tiles)
        {
            var id=tile.State.Tile.FineStrategicCellId;
            var raw=surface.Source.World.Tiles[checked((int)id.Value-1)];
            if(surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land)
                Assert.Null(tile.LandCover);
            else
            {
                var cover=SuefLandCoverReading.FromClimate(raw.MoistureRaw,raw.TemperatureRaw);
                Assert.Equal((SuefLandCoverReading?)cover,tile.LandCover);
                if(raw.ElevationRaw-surface.Source.World.SeaLevelRaw>=SuefTerrainClassifier.HighlandHeightRaw)
                {highland++;if(cover.ForestMicro>=500_000)forestedHighland++;}
                if(tile.State.Terrain==SuefTerrainKind.RockyMountain)
                {mountain++;if(cover.ForestMicro>=500_000)forestedMountain++;}
            }
            if(normalById.TryGetValue(tile.State.Tile,out var known))Assert.Equal(known.LandCover,tile.LandCover);
        }
        Assert.True(highland>0);
        Assert.True(forestedHighland>0);
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Assert.Equal(seed==20261013UL?2948:1839,review.Rivers.Count);
        Assert.Equal(normal.Tiles.Select(t=>t.State.Tile),game.Player.Map(1_000_000).Tiles.Select(t=>t.State.Tile));
        Console.WriteLine(FormattableString.Invariant($"GA_LANDCOVER seed={seed} highland={highland} highland_cover_ge_half={forestedHighland} mountain={mountain} mountain_cover_ge_half={forestedMountain} rivers={review.Rivers.Count}"));
    }
}
