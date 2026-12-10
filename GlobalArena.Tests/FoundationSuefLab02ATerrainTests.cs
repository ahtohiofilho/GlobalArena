using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab02ATerrainTests
{
    [Fact]
    public void SameFineTopologyAndSeedReplayIdenticalTiles()
    {
        var physical = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12, 0));
        var a = SuefFineTerrainCandidate.Generate(physical, 20261012UL);
        var b = SuefFineTerrainCandidate.Generate(physical, 20261012UL);
        Assert.Same(physical, a.PhysicalTopology);
        Assert.Equal(a.SeaLevelRaw, b.SeaLevelRaw);
        Assert.True(a.Tiles.SequenceEqual(b.Tiles));
    }

    [Theory]
    [InlineData(48)]
    [InlineData(96)]
    public void MeasureDiscreteTerrainPatchesOnThePhysicalGraph(int resolution)
    {
        var physical = GoldbergStrategicTopologyGenerator.Generate(
            new GoldbergParameters(resolution, 0));
        var timer = Stopwatch.StartNew();
        var world = SuefFineTerrainCandidate.Generate(physical, 20261012UL);
        long generationMs = timer.ElapsedMilliseconds;
        Assert.Same(physical, world.PhysicalTopology);
        Assert.Equal(physical.Cells.Count, world.Tiles.Count);
        int land = 0, coast = 0, sameTerrainEdges = 0;
        for (int i = 0; i < world.Tiles.Count; i++)
        {
            var tile = world.Tiles[i];
            Assert.Equal(new PhysicalTacticalTileId(physical.Parameters, physical.Cells[i].Id), tile.Id);
            bool isLand = tile.ElevationRaw > world.SeaLevelRaw;
            Assert.Equal(isLand, tile.SurfaceCandidate == FoundationFineSurfaceKind.Land);
            Assert.Equal(!isLand, (tile.TerrainCandidate is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater));
            Assert.Equal(SuefTerrainClassifier.Surface(tile.TerrainCandidate), tile.SurfaceCandidate);
            Assert.NotEqual(SuefTerrainKind.Wetland, tile.TerrainCandidate);
            if (isLand) land++;
            if (!isLand)
                Assert.Equal(tile.TemperatureRaw <= FoundationFineFirstPhysicalGeography.FirmSeaIceTemperatureRaw,
                    tile.SurfaceCandidate == FoundationFineSurfaceKind.FirmSeaIce);
        }
        Assert.InRange(land, 1, world.Tiles.Count - 1);
        foreach (var edge in physical.Edges)
        {
            var a = world.Tiles[checked((int)edge.IncidentCellIds[0].Value - 1)];
            var b = world.Tiles[checked((int)edge.IncidentCellIds[1].Value - 1)];
            if ((a.SurfaceCandidate == FoundationFineSurfaceKind.Land) !=
                (b.SurfaceCandidate == FoundationFineSurfaceKind.Land)) coast++;
            if (a.TerrainCandidate == b.TerrainCandidate) sameTerrainEdges++;
        }
        // One flood fill over the fine graph. Report patch extent in tiles,
        // not in terrestrial kilometers; no fixed design target yet.
        var seen = new bool[world.Tiles.Count];
        var patches = new Dictionary<SuefTerrainKind, List<int>>();
        for (int start = 0; start < seen.Length; start++)
        {
            if (seen[start]) continue;
            var terrain = world.Tiles[start].TerrainCandidate;
            seen[start] = true;
            var queue = new Queue<int>();
            queue.Enqueue(start);
            int count = 0;
            while (queue.Count > 0)
            {
                int current = queue.Dequeue();
                count++;
                foreach (var id in physical.Cells[current].AdjacentCellIds)
                {
                    int next = checked((int)id.Value - 1);
                    if (seen[next] || world.Tiles[next].TerrainCandidate != terrain) continue;
                    seen[next] = true;
                    queue.Enqueue(next);
                }
            }
            if (!patches.TryGetValue(terrain, out var sizes))
                patches.Add(terrain, sizes = new List<int>());
            sizes.Add(count);
        }
        Assert.Equal(world.Tiles.Count, patches.Values.Sum(s => s.Sum()));
        Console.WriteLine($"LAB02C G{resolution} seed={world.Seed} tiles={world.Tiles.Count} land={land} sea_level={world.SeaLevelRaw} coastal_edges={coast} same_terrain_edges={sameTerrainEdges}/{physical.Edges.Count} firm_ice={world.Tiles.Count(t => t.SurfaceCandidate == FoundationFineSurfaceKind.FirmSeaIce)} generation_ms={generationMs}");
        foreach (var pair in patches.OrderBy(p => p.Key))
        {
            var sizes = pair.Value.Order().ToArray();
            Console.WriteLine($"LAB02C G{resolution} terrain={pair.Key} tiles={sizes.Sum()} patches={sizes.Length} singletons={sizes.Count(x => x == 1)} median_patch={sizes[sizes.Length / 2]} max_patch={sizes[^1]}");
        }
    }
}
