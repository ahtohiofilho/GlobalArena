using GlobalArena.World;

namespace GlobalArena.Benchmarks;

public static class SuefTerrainPreviewHarness
{
    public static int Run(string[] args)
    {
        int option = Array.IndexOf(args, "--suef-terrain-preview");
        string directory = option + 1 < args.Length
            ? args[option + 1] : Path.Combine("artifacts", "suef-lab02b");
        Directory.CreateDirectory(directory);
        foreach (int resolution in new[] { 48, 96 })
        {
            var physical = GoldbergStrategicTopologyGenerator.Generate(
                new GoldbergParameters(resolution, 0));
            var world = SuefFineTerrainCandidate.Generate(physical, 20261012UL);
            var samples = new (string Name, Func<SuefFineTerrainCandidate.Tile, bool> Match)[] {
                ("coast", t => t.SurfaceCandidate == FoundationFineSurfaceKind.Land &&
                    physical.Cells[checked((int)t.Id.FineStrategicCellId.Value - 1)]
                        .AdjacentCellIds.Any(id => world.Tiles[checked((int)id.Value - 1)]
                            .SurfaceCandidate != FoundationFineSurfaceKind.Land)),
                ("forest", t => t.TerrainCandidate == ExperimentalProceduralBiomeClassifier.Biome.Forest),
                ("hills", t => t.TerrainCandidate == ExperimentalProceduralBiomeClassifier.Biome.Hills)
            };
            foreach (var sample in samples)
            {
                var candidates = world.Tiles.Where(sample.Match).ToArray();
                if (candidates.Length == 0)
                {
                    Console.WriteLine($"G{resolution} {sample.Name}: no matching tile");
                    continue;
                }
                // Fixed ordinal selection, not a hand-picked attractive patch.
                var focus = candidates[candidates.Length / 2].Id.FineStrategicCellId;
                string path = Path.Combine(directory, $"G{resolution}-{sample.Name}.svg");
                File.WriteAllText(path, SuefTerrainPreview.Render(world, focus, 5));
                Console.WriteLine(Path.GetFullPath(path));
            }
        }
        return 0;
    }
}
