using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab03AEdgeDrainageTests
{
    [Theory]
    [InlineData(48)]
    [InlineData(96)]
    public void EdgeDrainageConservesRunoffAndMaterializedCoursesReachWater(int resolution)
    {
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution, 0));
        var world = SuefFineTerrainCandidate.Generate(topology, 20261012UL);
        var drainage = SuefEdgeDrainageCandidate.Generate(world);
        Assert.Same(world, drainage.World);
        Assert.True(drainage.TotalLiquidRunoffRaw > 0);
        Assert.Equal(drainage.TotalLiquidRunoffRaw, drainage.CoastalRunoffRaw);

        bool Land(StrategicCellId id) => world.Tiles[checked((int)id.Value - 1)]
            .SurfaceCandidate == FoundationFineSurfaceKind.Land;
        var outgoing = drainage.Edges.ToDictionary(e => e.Flow.From);
        Assert.Equal(drainage.Edges.Count, drainage.Edges.Select(e => e.Flow.Edge).Distinct().Count());
        foreach (var row in drainage.Edges)
        {
            var flow = row.Flow;
            var edge = topology.Edges[checked((int)flow.Edge.Value - 1)];
            Assert.Contains(flow.From, edge.IncidentVertexIds);
            Assert.Contains(flow.To, edge.IncidentVertexIds);
            Assert.NotEqual(flow.From, flow.To);
            Assert.Equal(2, edge.IncidentCellIds.Count);
            Assert.All(edge.IncidentCellIds, id => Assert.True(Land(id)));
            Assert.True(flow.FlowRaw >= 0);
            Assert.True(drainage.SpillLevelsSumRaw[flow.From] >= drainage.SpillLevelsSumRaw[flow.To]);
            if (outgoing.TryGetValue(flow.To, out var next))
                Assert.True(next.Flow.FlowRaw >= flow.FlowRaw);
            else
            {
                var mouth = topology.Vertices[checked((int)flow.To.Value - 1)];
                Assert.Contains(mouth.IncidentCellIds, id => !Land(id));
                Assert.Contains(mouth.IncidentCellIds, Land);
            }
        }

        // Existing historical runoff reference and multiples, not a choice
        // of final cutoff. Materialized edges cannot disappear downstream.
        int previousCount = int.MaxValue;
        foreach (long cutoff in new long[] { 500_000, 1_000_000, 2_000_000, 4_000_000, 8_000_000 })
        {
            var materialized = drainage.MaterializedEdges(cutoff).ToHashSet();
            Assert.True(materialized.Count <= previousCount);
            previousCount = materialized.Count;
            int mouths = 0, sources = 0, confluences = 0;
            var selected = drainage.Edges.Where(e => materialized.Contains(e.Flow.Edge)).ToArray();
            var incoming = selected.GroupBy(e => e.Flow.To).ToDictionary(g => g.Key, g => g.Count());
            foreach (var row in selected)
            {
                Assert.True(row.Flow.FlowRaw >= cutoff);
                if (outgoing.TryGetValue(row.Flow.To, out var next))
                    Assert.Contains(next.Flow.Edge, materialized);
                else mouths++;
                if (!incoming.ContainsKey(row.Flow.From)) sources++;
                if (incoming.GetValueOrDefault(row.Flow.From) > 1) confluences++;
            }
            Console.WriteLine($"LAB03A G{resolution} cutoff={cutoff} edges={materialized.Count} mouths={mouths} sources={sources} confluences={confluences}");
        }
        Console.WriteLine($"LAB03A G{resolution} seed={world.Seed} raw_edges={drainage.Edges.Count} basins={drainage.Basins.Count} potential_whole_tiles={drainage.Basins.SelectMany(b => b.PotentialWholeTiles).Distinct().Count()} liquid={drainage.TotalLiquidRunoffRaw} coastal={drainage.CoastalRunoffRaw}");
    }

    [Fact]
    public void SamePhysicalWorldReplaysIdenticalEdgeDrainage()
    {
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12, 0));
        var world = SuefFineTerrainCandidate.Generate(topology, 20261012UL);
        var a = SuefEdgeDrainageCandidate.Generate(world);
        var b = SuefEdgeDrainageCandidate.Generate(world);
        Assert.True(a.Edges.SequenceEqual(b.Edges));
        Assert.Equal(a.TotalLiquidRunoffRaw, b.TotalLiquidRunoffRaw);
        Assert.True(a.MaterializedEdges(500_000).SequenceEqual(b.MaterializedEdges(500_000)));
        Assert.Throws<ArgumentOutOfRangeException>(() => a.MaterializedEdges(0));
    }
}
