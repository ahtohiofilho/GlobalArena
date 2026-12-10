using GlobalArena.World;

namespace GlobalArena.Benchmarks;

public static class SuefRiverPreviewHarness
{
    public static int Run(string[] args)
    {
        int option = Array.IndexOf(args, "--suef-river-preview");
        string directory = option + 1 < args.Length
            ? args[option + 1] : Path.Combine("artifacts", "suef-lab03b");
        Directory.CreateDirectory(directory);
        long[] cutoffs = { 4_000_000, 8_000_000, 16_000_000 };
        foreach (int resolution in new[] { 48, 96 })
        {
            var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution, 0));
            var world = SuefFineTerrainCandidate.Generate(topology, 20261012UL);
            var drainage = SuefEdgeDrainageCandidate.Generate(world);
            var outgoing = drainage.Edges.ToDictionary(e => e.Flow.From);
            var mouths = drainage.Edges.Where(e => !outgoing.ContainsKey(e.Flow.To) &&
                e.Flow.FlowRaw >= cutoffs[^1]).OrderBy(e => e.Flow.FlowRaw)
                .ThenBy(e => e.Flow.Edge.Value).ToArray();
            if (mouths.Length == 0)
            {
                Console.WriteLine($"G{resolution}: no mouth at highest cutoff; no comparable samples.");
                continue;
            }
            // Select a median mouth among courses visible at every cutoff;
            // follow the strongest upstream branch until halfway to its
            // highest-cutoff head. Both foci stay fixed across cutoffs.
            var mouth = mouths[mouths.Length / 2];
            var incoming = drainage.Edges.Where(e => e.Flow.FlowRaw >= cutoffs[^1])
                .GroupBy(e => e.Flow.To).ToDictionary(g => g.Key,
                    g => g.OrderByDescending(e => e.Flow.FlowRaw)
                        .ThenBy(e => e.Flow.Edge.Value).First());
            var path = new List<FoundationSpillEdgeReading> { mouth };
            while (incoming.TryGetValue(path[^1].Flow.From, out var upstream))
                path.Add(upstream);
            var samples = new[] { (Name: "mouth", Edge: mouth),
                (Name: "upstream", Edge: path[path.Count / 2]) };
            foreach (long cutoff in cutoffs)
            {
                var selected = drainage.MaterializedEdges(cutoff);
                Console.WriteLine($"G{resolution} cutoff={cutoff} world_edges={selected.Count}");
                foreach (var sample in samples)
                {
                    var edge = topology.Edges[checked((int)sample.Edge.Flow.Edge.Value - 1)];
                    var focus = edge.IncidentCellIds.OrderBy(id => id.Value).First();
                    string file = Path.Combine(directory, $"G{resolution}-{sample.Name}-{cutoff}.svg");
                    File.WriteAllText(file, SuefTerrainPreview.Render(world, focus, 5, drainage, cutoff));
                    Console.WriteLine(Path.GetFullPath(file));
                }
            }
            Console.WriteLine($"G{resolution} highest_cutoff_branch_edges={path.Count}; samples may overlap for short branches.");
        }
        return 0;
    }
}
