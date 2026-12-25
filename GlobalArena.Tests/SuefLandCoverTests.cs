using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class SuefLandCoverTests
{
    [Fact]
    public void HighlandTintUsesAbsoluteElevationWithoutDiscretizingTerrain()
    {
        Assert.Equal(0f,SuefHighlandPresentation.TintWeight(null));
        Assert.Equal(0f,SuefHighlandPresentation.TintWeight(long.MinValue));
        Assert.Equal(0f,SuefHighlandPresentation.TintWeight(500_000));
        Assert.Equal(0.35f,SuefHighlandPresentation.TintWeight(1_150_000),5);
        Assert.InRange(SuefHighlandPresentation.TintWeight(900_000),0.15f,0.17f);
        Assert.Equal(0.70f,SuefHighlandPresentation.TintWeight(1_800_000),5);
        Assert.Equal(0.70f,SuefHighlandPresentation.TintWeight(long.MaxValue),5);
        float previous=0f;
        for(long h=0;h<=2_000_000;h+=1000)
        {
            float weight=SuefHighlandPresentation.TintWeight(h);
            Assert.InRange(weight,previous,0.70f);
            previous=weight;
        }
    }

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
    [InlineData(0L,50_000L,0,0)]
    [InlineData(200_000L,250_000L,0,0)]
    [InlineData(200_001L,250_001L,0,0)]
    [InlineData(304_761L,399_998L,0,0)]
    [InlineData(304_762L,400_000L,0,0)]
    [InlineData(304_763L,400_002L,1,1)]
    [InlineData(400_000L,600_000L,1,1)]
    [InlineData(533_333L,849_999L,1,1)]
    [InlineData(533_334L,850_001L,1,1)]
    [InlineData(566_666L,899_999L,1,1)]
    [InlineData(566_667L,900_000L,2,1)]
    [InlineData(650_000L,1_000_000L,2,1)]
    [InlineData(766_666L,900_001L,2,1)]
    [InlineData(766_667L,900_000L,2,1)]
    [InlineData(766_668L,899_999L,3,3)]
    [InlineData(800_000L,860_000L,3,3)]
    [InlineData(810_000L,850_000L,3,3)]
    [InlineData(810_001L,849_999L,3,3)]
    [InlineData(900_000L,750_000L,3,3)]
    [InlineData(1_000_000L,650_000L,3,3)]
    public void AgriculturalCurveDeterminesVisualIdentityAndTrees(long moisture,long yield,int band,int expected)
    {
        var cover=SuefLandCoverReading.FromClimate(moisture,0);
        Assert.Equal(yield,cover.AgriculturalReferenceMicro);
        Assert.Equal(WorldGenerationV2AgriculturalProductivity.MoistureYield(moisture),cover.AgriculturalReferenceMicro);
        Assert.Equal((SuefAgriculturalVisualBand)band,cover.VisualBand);
        Assert.Equal(expected,cover.RepresentativeTrees);
        foreach(int sectors in new[]{5,6})
            for(ulong tile=1;tile<=12;tile++)
                Assert.Equal(expected,Enumerable.Range(0,sectors).Count(i=>cover.HasTreeSector(tile,i,sectors)));
    }

    [Fact]
    public void NaturalCropFractionIsIndependentOfHistoricalVegetationBands()
    {
        var dry=SuefLandCoverReading.FromClimate(275_793,-494_671);
        var fertile=dry.WithNaturalCrop(1_458_937,1_562_500);
        var poor=dry.WithNaturalCrop(200_000,1_562_500);
        Assert.Null(dry.NaturalCropFractionMicro);
        Assert.Equal(933_719,fertile.NaturalCropFractionMicro);
        Assert.Equal(933_719L,fertile.GroundFertilityMicro);
        Assert.Equal(128_000L,poor.GroundFertilityMicro);
        Assert.Equal(356_110L,fertile.AgriculturalReferenceMicro);
        Assert.Equal(dry.VisualBand,fertile.VisualBand);
        Assert.Equal(dry.RepresentativeTrees,fertile.RepresentativeTrees);
        Assert.Equal(dry.RepresentativeTrees,poor.RepresentativeTrees);
        Assert.Equal(dry.SnowMicro,fertile.SnowMicro);
        Assert.Equal(0L,dry.WithNaturalCrop(0,1_562_500).GroundFertilityMicro);
        Assert.Throws<ArgumentOutOfRangeException>(()=>dry.WithNaturalCrop(1,0));
    }

    [Fact]
    public void EqualYieldOnOppositeSidesHasDifferentVisualIdentity()
    {
        var dry=SuefLandCoverReading.FromClimate(475_000L,0);
        var wet=SuefLandCoverReading.FromClimate(900_000L,0);
        Assert.Equal(dry.AgriculturalReferenceMicro,wet.AgriculturalReferenceMicro);
        Assert.Equal(SuefAgriculturalVisualBand.SemiArid,dry.VisualBand);
        Assert.Equal(SuefAgriculturalVisualBand.Forest,wet.VisualBand);
        var cold=SuefLandCoverReading.FromClimate(900_000L,-625_000);
        Assert.Equal(wet.VisualBand,cold.VisualBand);
        Assert.Equal(2,cold.RepresentativeTrees);
        Assert.Equal(0,SuefLandCoverReading.FromClimate(900_000L,-700_000).RepresentativeTrees);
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
    public void IncreasingVisualDensityAddsTreesWithoutDisplacingExistingTrees()
    {
        foreach(int sectors in new[]{5,6})
        for(ulong tile=1;tile<=12;tile++)
        {
            var previous=new HashSet<int>();
            for(long moisture=0;moisture<=1_000_000;moisture+=10_000)
            {
                var cover=SuefLandCoverReading.FromClimate(moisture,0);
                var current=Enumerable.Range(0,sectors).Where(i=>cover.HasTreeSector(tile,i,sectors)).ToHashSet();
                Assert.True(previous.IsSubsetOf(current));
                previous=current;
            }
        }
    }

    [Theory]
    [InlineData(20261012UL)]
    [InlineData(20261013UL)]
    [InlineData(20261014UL)]
    [InlineData(20261015UL)]
    public void MeasureAgriculturalBandsOnCurrentSparseRiverGeography(ulong seed)
    {
        var config=SuefExperimentalStartup.MilitaryCandidate(seed,48,7,continuousGeography:true,
            geographyComparison:SuefHistoricalTerrainAudit.Mode.DenseMicroReliefSparseRivers,differentiatedCargo:true);
        var surface=SuefNewGame.Prepare(config.World).Surface;
        var bands=new int[4];
        var initialBands=new int[4];
        var oldBands=new int[4];
        var moistureHistogram=new int[20];
        var elevationHistogram=new int[4];
        var previousElevationHistogram=new int[4];
        var elevationByBand=new int[4,4];
        long highest=0;
        foreach(var tile in surface.Source.World.Tiles)
        {
            var id=tile.Id.FineStrategicCellId;
            if(surface.SurfaceAt(id)!=FoundationFineSurfaceKind.Land||surface.TerrainAt(id)==SuefTerrainKind.Wetland)continue;
            var cover=SuefLandCoverReading.FromClimate(surface.EffectiveMoistureAt(id),tile.TemperatureRaw);
            if(cover.SnowMicro!=0)continue;
            bands[(int)cover.VisualBand]++;
            long elevation=surface.Source.SharedRelief!.Tiles[checked((int)id.Value-1)].CenterRaw-surface.Source.World.SeaLevelRaw;
            highest=Math.Max(highest,elevation);
            float weight=SuefHighlandPresentation.TintWeight(elevation);
            int altitudeBand=weight==0f?0:weight<0.35f?1:weight<0.60f?2:3;
            elevationHistogram[altitudeBand]++;
            float t=Math.Clamp((elevation-500_000L)/800_000f,0f,1f);
            float oldWeight=0.70f*t*t*(3f-2f*t);
            previousElevationHistogram[oldWeight==0f?0:oldWeight<0.35f?1:oldWeight<0.60f?2:3]++;
            Assert.True(weight<=oldWeight+1e-6f);
            elevationByBand[(int)cover.VisualBand,altitudeBand]++;
            long reference=cover.AgriculturalReferenceMicro;
            int initial=reference>=850_000L?2:cover.MoistureRaw>650_000L?3:reference<=250_000L?0:1;
            initialBands[initial]++;
            oldBands[Math.Min(3,FoundationLandClimateResponse.ForestryMoistureFactorMicro(cover.MoistureRaw)/250_000)]++;
            moistureHistogram[Math.Min(19,(int)(cover.MoistureRaw/50_000))]++;
        }
        Assert.True(bands.Sum()>0);
        Assert.Equal(bands.Sum(),elevationHistogram.Sum());
        Assert.True(elevationHistogram[0]>0);
        Assert.True(elevationHistogram.Skip(1).Sum()>0);
        for(int b=0;b<4;b++)
            Assert.Equal(bands[b],Enumerable.Range(0,4).Sum(i=>elevationByBand[b,i]));
        Console.WriteLine($"GA_HIGHLAND_TINT seed={seed} max_snowfree_raw={highest} old={string.Join(",",previousElevationHistogram)} unchanged_light_medium_strong={string.Join(",",elevationHistogram)}");
        Assert.Equal(bands.Sum(),oldBands.Sum());
        Assert.Equal(bands.Sum(),moistureHistogram.Sum());
        Assert.Equal(bands.Sum(),initialBands.Sum());
        // Empirical regression on the four review seeds, not a worldgen
        // quota. Compare the largest class and require a real gain.
        Assert.True(bands.Max()<initialBands.Max());
        Assert.All(bands,n=>Assert.True(n>0));
        Console.WriteLine($"GA_AGRICULTURAL_BANDS_CURRENT seed={seed} total={bands.Sum()} old={string.Join(",",oldBands)} initial={string.Join(",",initialBands)} new={string.Join(",",bands)} moisture5={string.Join(",",moistureHistogram)}");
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
        long oldTrees=0,newTrees=0;
        var bandHistogram=new int[4];
        var oldBands=new int[4];
        var moistureHistogram=new int[20];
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
                var cover=SuefLandCoverReading.FromClimate(surface.EffectiveMoistureAt(id),raw.TemperatureRaw);
                Assert.Equal((SuefLandCoverReading?)cover,tile.LandCover);
                treeHistogram[cover.RepresentativeTrees]++;
                newTrees+=cover.RepresentativeTrees;
                // Compare only snow-free ordinary land; the visual
                // distributions exclude water, wetlands and snow overrides.
                if(cover.SnowMicro==0&&tile.State.Terrain!=SuefTerrainKind.Wetland)
                {
                    bandHistogram[(int)cover.VisualBand]++;
                    oldBands[Math.Min(3,FoundationLandClimateResponse.ForestryMoistureFactorMicro(cover.MoistureRaw)/250_000)]++;
                    moistureHistogram[Math.Min(19,(int)(cover.MoistureRaw/50_000))]++;
                }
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
        Assert.Equal(newTrees,treeHistogram.Select((n,count)=>(long)n*count).Sum());
        Assert.Equal(0,treeHistogram[4]+treeHistogram[5]);
        Assert.Equal(oldBands.Sum(),bandHistogram.Sum());
        Assert.Equal(bandHistogram.Sum(),moistureHistogram.Sum());
        Assert.True(highland>0);
        Assert.True(forestedHighland>0);
        Assert.Equal(surface.GameplayRivers.Select(r=>r.Residual.Edge),review.Rivers.Select(r=>r.Edge.FineStrategicEdgeId));
        Assert.InRange(review.Rivers.Count,1,seed==20261013UL?2948:1839);
        Assert.Equal(normal.Tiles.Select(t=>t.State.Tile),game.Player.Map(1_000_000).Tiles.Select(t=>t.State.Tile));
        Console.WriteLine($"GA_AGRICULTURAL_BANDS seed={seed} total={bandHistogram.Sum()} old={string.Join(",",oldBands)} new={string.Join(",",bandHistogram)} moisture5={string.Join(",",moistureHistogram)}");
        Console.WriteLine(FormattableString.Invariant($"GA_LANDCOVER seed={seed} highland={highland} highland_cover_ge_half={forestedHighland} mountain={mountain} mountain_cover_ge_half={forestedMountain} rivers={review.Rivers.Count} old_tree_sites={oldTrees} new_tree_sites={newTrees} arid={bandHistogram[0]} semiarid={bandHistogram[1]} fertile={bandHistogram[2]} humid={bandHistogram[3]} count0={treeHistogram[0]} count1={treeHistogram[1]} count2={treeHistogram[2]} count3={treeHistogram[3]} count4={treeHistogram[4]} count5={treeHistogram[5]}"));
    }
}
