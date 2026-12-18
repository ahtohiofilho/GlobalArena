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
    [InlineData(0,0)]
    [InlineData(249_999,0)]
    [InlineData(250_000,1)]
    [InlineData(499_999,1)]
    [InlineData(500_000,1)]
    [InlineData(749_999,1)]
    [InlineData(750_000,3)]
    [InlineData(999_999,3)]
    [InlineData(1_000_000,3)]
    [InlineData(1_250_000,3)]
    public void NaturalWoodPotentialDeterminesExactRepresentativeTreeCount(int potential,int expected)
    {
        var cover=new SuefLandCoverReading(750_000,potential,0);
        Assert.Equal(expected,cover.RepresentativeTrees);
        foreach(int sectors in new[]{5,6})
            for(ulong tile=1;tile<=12;tile++)
                Assert.Equal(expected,Enumerable.Range(0,sectors).Count(i=>cover.HasTreeSector(tile,i,sectors)));
    }

    [Theory]
    [InlineData(0,0)]
    [InlineData(250_000,0)]
    [InlineData(499_999,0)]
    [InlineData(500_000,0)]
    [InlineData(500_001,2)]
    [InlineData(749_999,499_998)]
    [InlineData(750_000,500_000)]
    [InlineData(1_000_000,1_000_000)]
    [InlineData(1_250_000,1_000_000)]
    public void CanopyShadeIsContinuousAndIndependentOfTreeCount(int potential,int expected)
    {
        var cover=new SuefLandCoverReading(500_000,potential,0);
        Assert.Equal(expected,cover.CanopyMicro);
        Assert.Equal(potential,cover.ForestMicro);
    }

    [Fact]
    public void IncreasingProductivityAddsTreesWithoutDisplacingExistingTrees()
    {
        foreach(int sectors in new[]{5,6})
        for(ulong tile=1;tile<=12;tile++)
        {
            var previous=new HashSet<int>();
            for(int potential=0;potential<=1_000_000;potential+=100_000)
            {
                var cover=new SuefLandCoverReading(750_000,potential,0);
                var current=Enumerable.Range(0,sectors).Where(i=>cover.HasTreeSector(tile,i,sectors)).ToHashSet();
                Assert.True(previous.IsSubsetOf(current));
                previous=current;
            }
        }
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
        long oldTrees=0,linearTrees=0,previousTrees=0,newTrees=0;
        var bandHistogram=new int[4];
        var treeHistogram=new int[6];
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
                treeHistogram[cover.RepresentativeTrees]++;
                newTrees+=cover.RepresentativeTrees;
                linearTrees+=((long)cover.ForestMicro*5+500_000)/1_000_000;
                int p=cover.ForestMicro;
                int previousCanopy=p<=600_000?p/2:p<=800_000?300_000+(p-600_000)*5/2:p;
                previousTrees+=((long)previousCanopy*5+500_000)/1_000_000;
                bandHistogram[Math.Min(3,p/250_000)]++;
                Assert.Equal(cover.RepresentativeTrees,Enumerable.Range(0,tile.Boundary.Count)
                    .Count(i=>cover.HasTreeSector(id.Value,i,tile.Boundary.Count)));
                oldTrees+=Enumerable.Range(0,tile.Boundary.Count).Count(i=>
                {
                    ulong key=(id.Value*31UL+(ulong)i*17UL)%97UL;
                    return key%5UL<3UL&&((key*37UL)%97UL)*1_000_000UL<(ulong)cover.ForestMicro*97UL;
                });
                if(raw.ElevationRaw-surface.Source.World.SeaLevelRaw>=SuefTerrainClassifier.HighlandHeightRaw)
                {highland++;if(cover.ForestMicro>=500_000)forestedHighland++;}
                if(tile.State.Terrain==SuefTerrainKind.RockyMountain)
                {mountain++;if(cover.ForestMicro>=500_000)forestedMountain++;}
            }
            if(normalById.TryGetValue(tile.State.Tile,out var known))Assert.Equal(known.LandCover,tile.LandCover);
        }
        Assert.True(newTrees<=linearTrees);
        Assert.Equal((long)bandHistogram[1]+bandHistogram[2]+3L*bandHistogram[3],newTrees);
        Assert.Equal(0,treeHistogram[2]+treeHistogram[4]+treeHistogram[5]);
        Assert.True(highland>0);
        Assert.True(forestedHighland>0);
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Assert.InRange(review.Rivers.Count,1,seed==20261013UL?2948:1839);
        Assert.Equal(normal.Tiles.Select(t=>t.State.Tile),game.Player.Map(1_000_000).Tiles.Select(t=>t.State.Tile));
        Console.WriteLine(FormattableString.Invariant($"GA_LANDCOVER seed={seed} highland={highland} highland_cover_ge_half={forestedHighland} mountain={mountain} mountain_cover_ge_half={forestedMountain} rivers={review.Rivers.Count} old_tree_sites={oldTrees} linear_tree_sites={linearTrees} previous_tree_sites={previousTrees} new_tree_sites={newTrees} arid={bandHistogram[0]} semiarid={bandHistogram[1]} fertile={bandHistogram[2]} humid={bandHistogram[3]} count0={treeHistogram[0]} count1={treeHistogram[1]} count2={treeHistogram[2]} count3={treeHistogram[3]} count4={treeHistogram[4]} count5={treeHistogram[5]}"));
    }
}
