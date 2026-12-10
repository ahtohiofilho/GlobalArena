using GlobalArena.World;
using Band = GlobalArena.World.ExperimentalRandomMoisturePatchGenerator.MoistureBand;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab02CClassifierTests
{
    [Fact]
    public void AllSixteenTypesAreReachableAndHaveOneSurface()
    {
        var cases = new (long Height, long Relief, long Thermal, Band Moisture, bool Wetland, SuefTerrainKind Expected)[]
        {
            (100_000, 0, 0, Band.Arid, false, SuefTerrainKind.AridPlain),
            (100_000, 0, 0, Band.Fertile, false, SuefTerrainKind.GrasslandPlain),
            (100_000, 0, 0, Band.Humid, false, SuefTerrainKind.ForestPlain),
            (100_000, 0, -800_000, Band.Humid, false, SuefTerrainKind.FrozenPlain),
            (100_000, 100_000, 0, Band.Arid, false, SuefTerrainKind.AridHill),
            (100_000, 100_000, 0, Band.SemiArid, false, SuefTerrainKind.GrasslandHill),
            (100_000, 100_000, 0, Band.Humid, false, SuefTerrainKind.ForestHill),
            (100_000, 100_000, -800_000, Band.Humid, false, SuefTerrainKind.FrozenHill),
            (400_000, 0, 0, Band.Arid, false, SuefTerrainKind.AridHighland),
            (400_000, 100_000, 0, Band.Humid, false, SuefTerrainKind.VegetatedHighland),
            (400_000, 0, -800_000, Band.Fertile, false, SuefTerrainKind.FrozenHighland),
            (400_000, 250_000, 0, Band.Humid, false, SuefTerrainKind.RockyMountain),
            (400_000, 250_000, -800_000, Band.Arid, false, SuefTerrainKind.FrozenMountain),
            (100_000, 0, 0, Band.Humid, true, SuefTerrainKind.Wetland),
            (0, 0, 0, Band.Humid, false, SuefTerrainKind.OpenWater),
            (-100_000, 0, -800_000, Band.Arid, false, SuefTerrainKind.FrozenWater)
        };
        Assert.Equal(Enum.GetValues<SuefTerrainKind>().Order().ToArray(),
            cases.Select(c => c.Expected).Distinct().Order().ToArray());
        foreach (var c in cases)
        {
            var terrain = SuefTerrainClassifier.Classify(c.Height, c.Relief, c.Thermal, c.Moisture, c.Wetland);
            Assert.Equal(c.Expected, terrain);
            var surface = SuefTerrainClassifier.Surface(terrain);
            Assert.Equal(c.Height > 0, surface == FoundationFineSurfaceKind.Land);
        }
    }

    [Fact]
    public void AltitudeDoesNotAutomaticallyCreateMountainOrAridity()
    {
        Assert.Equal(SuefTerrainKind.VegetatedHighland,
            SuefTerrainClassifier.Classify(900_000, 0, 0, Band.Humid));
        Assert.Equal(SuefTerrainKind.AridHighland,
            SuefTerrainClassifier.Classify(900_000, 0, 0, Band.Arid));
        Assert.Equal(SuefTerrainKind.ForestHill,
            SuefTerrainClassifier.Classify(100_000, SuefTerrainClassifier.MountainReliefRaw, 0, Band.Humid));
        Assert.Equal(SuefTerrainKind.ForestHill,
            SuefTerrainClassifier.Classify(SuefTerrainClassifier.HighlandHeightRaw - 1,
                SuefTerrainClassifier.MountainReliefRaw, 0, Band.Humid));
        Assert.Equal(SuefTerrainKind.RockyMountain,
            SuefTerrainClassifier.Classify(SuefTerrainClassifier.HighlandHeightRaw,
                SuefTerrainClassifier.MountainReliefRaw, 0, Band.Humid));
        Assert.Equal(SuefTerrainKind.VegetatedHighland,
            SuefTerrainClassifier.Classify(SuefTerrainClassifier.HighlandHeightRaw,
                SuefTerrainClassifier.MountainReliefRaw - 1, 0, Band.Humid));
        Assert.Equal(SuefTerrainKind.FrozenHill,
            SuefTerrainClassifier.Classify(100_000, 300_000, -800_000, Band.Arid));
        Assert.Equal(SuefTerrainKind.FrozenMountain,
            SuefTerrainClassifier.Classify(400_000, 300_000, -800_000, Band.Arid));
        Assert.Equal(SuefTerrainKind.GrasslandPlain,
            SuefTerrainClassifier.Classify(SuefTerrainClassifier.HighlandHeightRaw - 1,
                SuefTerrainClassifier.HillReliefRaw - 1, 0, Band.Fertile));
        Assert.Equal(SuefTerrainKind.GrasslandHill,
            SuefTerrainClassifier.Classify(100_000, SuefTerrainClassifier.HillReliefRaw, 0, Band.Fertile));
        Assert.Equal(SuefTerrainKind.VegetatedHighland,
            SuefTerrainClassifier.Classify(SuefTerrainClassifier.HighlandHeightRaw, 0, 0, Band.Fertile));
    }

    [Fact]
    public void WaterAndFrozenTerrainHaveExplicitPrecedence()
    {
        Assert.Equal(SuefTerrainKind.OpenWater,
            SuefTerrainClassifier.Classify(0, 300_000, 0, Band.Humid, true));
        Assert.Equal(SuefTerrainKind.FrozenWater,
            SuefTerrainClassifier.Classify(0, 0,
                FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw, Band.Humid));
        Assert.Equal(SuefTerrainKind.FrozenPlain,
            SuefTerrainClassifier.Classify(1, 0,
                SuefTerrainClassifier.FrozenLandTemperatureRaw, Band.Humid, true));
        Assert.Equal(SuefTerrainKind.ForestPlain,
            SuefTerrainClassifier.Classify(1, 0, 0, Band.Humid));
    }

    [Fact]
    public void PhysicalReliefComesFromLandNeighborsNotWaterDepth()
    {
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12, 0));
        var world = SuefFineTerrainCandidate.Generate(topology, 20261012UL);
        var thresholds = ExperimentalPlanetMoistureQuartiles.Calculate(
            world.Tiles.Select(t => t.MoistureRaw).ToArray());
        for (int i = 0; i < world.Tiles.Count; i++)
        {
            var tile = world.Tiles[i];
            var landHeights = topology.Cells[i].AdjacentCellIds
                .Select(id => world.Tiles[checked((int)id.Value - 1)].ElevationRaw)
                .Append(tile.ElevationRaw).Where(h => h > world.SeaLevelRaw).ToArray();
            long expected = tile.ElevationRaw <= world.SeaLevelRaw ? 0
                : landHeights.Max() - landHeights.Min();
            Assert.Equal(expected, tile.ReliefRaw);
            var band = ExperimentalPlanetMoistureQuartiles.Classify(tile.MoistureRaw, thresholds);
            Assert.Equal(SuefTerrainClassifier.Classify(tile.ElevationRaw - world.SeaLevelRaw,
                expected, tile.TemperatureRaw, band), tile.TerrainCandidate);
        }
    }
}
