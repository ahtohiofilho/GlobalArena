using System.Xml.Linq;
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
        AuditRetention(drainage);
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

    [Fact]
    public void PreviewDrawsExactlyTheSelectedPhysicalEdgesWithoutChangingTerrain()
    {
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(12, 0));
        var world = SuefFineTerrainCandidate.Generate(topology, 20261012UL);
        var drainage = SuefEdgeDrainageCandidate.Generate(world);
        var largest = drainage.Edges.OrderByDescending(e => e.Flow.FlowRaw).First();
        Assert.True(largest.Flow.FlowRaw > 0);
        var focus = topology.Edges[checked((int)largest.Flow.Edge.Value - 1)].IncidentCellIds[0];
        var selected = topology.Cells[checked((int)focus.Value - 1)].AdjacentCellIds.Append(focus).ToHashSet();
        long cutoff = Math.Max(1, largest.Flow.FlowRaw / 2);
        XNamespace ns = "http://www.w3.org/2000/svg";
        var plain = XDocument.Parse(SuefTerrainPreview.Render(world, focus, 1)).Root!;
        var svg = SuefTerrainPreview.Render(world, focus, 1, drainage, cutoff);
        Assert.Equal(svg, SuefTerrainPreview.Render(world, focus, 1, drainage, cutoff));
        var root = XDocument.Parse(svg).Root!;
        Assert.Equal(plain.Elements(ns + "polygon").Select(p => p.ToString()).ToArray(),
            root.Elements(ns + "polygon").Select(p => p.ToString()).ToArray());
        var expected = drainage.Edges.Where(e => e.Flow.FlowRaw >= cutoff &&
            topology.Edges[checked((int)e.Flow.Edge.Value - 1)].IncidentCellIds.Any(selected.Contains))
            .ToDictionary(e => e.Flow.Edge.Value);
        var lines = root.Elements(ns + "line").ToArray();
        Assert.NotEmpty(lines);
        Assert.Equal(expected.Keys.Order().ToArray(),
            lines.Select(l => (ulong)l.Attribute("data-river-edge")!).Order().ToArray());
        var polygons = root.Elements(ns + "polygon").ToDictionary(p => (ulong)p.Attribute("data-tile-id")!);
        foreach (var line in lines)
        {
            var row = expected[(ulong)line.Attribute("data-river-edge")!];
            Assert.Equal(row.Flow.From.Value, (ulong)line.Attribute("data-from")!);
            Assert.Equal(row.Flow.To.Value, (ulong)line.Attribute("data-to")!);
            Assert.Equal(row.Flow.FlowRaw, (long)line.Attribute("data-flow")!);
            Assert.Equal("4", (string?)line.Attribute("stroke-width"));
            string a = (string)line.Attribute("x1")! + "," + (string)line.Attribute("y1")!;
            string b = (string)line.Attribute("x2")! + "," + (string)line.Attribute("y2")!;
            foreach (var bank in topology.Edges[checked((int)row.Flow.Edge.Value - 1)].IncidentCellIds.Where(selected.Contains))
            {
                var points = ((string)polygons[bank.Value].Attribute("points")!).Split(' ', StringSplitOptions.RemoveEmptyEntries);
                int ai = Array.IndexOf(points, a), bi = Array.IndexOf(points, b);
                Assert.True(ai >= 0 && bi >= 0);
                Assert.True(Math.Abs(ai - bi) == 1 || Math.Abs(ai - bi) == points.Length - 1);
            }
        }
        var empty = XDocument.Parse(SuefTerrainPreview.Render(world, focus, 1,
            drainage, checked(largest.Flow.FlowRaw + 1))).Root!;
        Assert.Empty(empty.Elements(ns + "line"));
    }


    [Theory]
    [InlineData(48, 20261013UL)]
    [InlineData(96, 20261013UL)]
    public void AuditRetentionOnIndependentSeed(int resolution, ulong seed)
    {
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(resolution, 0));
        AuditRetention(SuefEdgeDrainageCandidate.Generate(SuefFineTerrainCandidate.Generate(topology, seed)));
    }

    private static void AuditRetention(SuefEdgeDrainageCandidate drainage)
    {
        var world = drainage.World;
        var terrainBefore = world.Tiles.Select(t => t.TerrainCandidate).ToArray();
        var rows = SuefRetentionAudit.Generate(drainage);
        Assert.True(rows.SequenceEqual(SuefRetentionAudit.Generate(drainage)));
        Assert.Equal(rows.Count, rows.Select(r => r.Tile).Distinct().Count());
        var whole = drainage.Basins.SelectMany(b => b.PotentialWholeTiles).Distinct()
            .Select(id => id.Value).Order().ToArray();
        Assert.Equal(whole, rows.Where(r => r.WholeTile)
            .Select(r => r.Tile.FineStrategicCellId.Value).Order().ToArray());
        var basins = drainage.Basins.ToDictionary(b => b.Id);
        var membership = basins.ToDictionary(p => p.Key, p => p.Value.Vertices.ToHashSet());
        var basinByCorner = drainage.Basins.SelectMany(b => b.Vertices.Select(v => (Vertex: v, Basin: b)))
            .ToDictionary(p => p.Vertex, p => p.Basin);
        var byTile = rows.ToDictionary(r => r.Tile);
        for (int i = 0; i < world.Tiles.Count; i++)
        {
            var t = world.Tiles[i];
            var expected = world.PhysicalTopology.Cells[i].IncidentVertexIds
                .Where(v => basinByCorner.ContainsKey(v))
                .Select(v => basinByCorner[v])
                .Where(b => t.SurfaceCandidate == FoundationFineSurfaceKind.Land &&
                    b.SpillLevelSumRaw > 2L * t.ElevationRaw)
                .GroupBy(b => b.Id)
                .OrderByDescending(g => g.Count())
                .ThenByDescending(g => g.First().SpillLevelSumRaw)
                .ThenBy(g => g.Key.Value).FirstOrDefault();
            Assert.Equal(expected is not null, byTile.ContainsKey(t.Id));
            if (expected is not null)
                Assert.Equal(expected.Key, byTile[t.Id].Basin);
        }
        var flows = drainage.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow.FlowRaw);
        foreach (var row in rows)
        {
            int i = checked((int)row.Tile.FineStrategicCellId.Value - 1);
            var tile = world.Tiles[i];
            var basin = basins[row.Basin];
            var corners = world.PhysicalTopology.Cells[i].IncidentVertexIds;
            Assert.Equal(tile.Id, row.Tile);
            Assert.Equal(tile.TerrainCandidate, row.OriginalTerrain);
            Assert.Equal(FoundationFineSurfaceKind.Land, tile.SurfaceCandidate);
            Assert.Equal(corners.Count, row.TotalCorners);
            Assert.Equal(corners.Count(membership[row.Basin].Contains), row.CoveredCorners);
            Assert.InRange(row.CoveredCorners, 1, row.TotalCorners);
            Assert.True(row.PotentialDepthSumRaw > 0);
            Assert.Equal(basin.SpillLevelSumRaw - 2L * tile.ElevationRaw, row.PotentialDepthSumRaw);
            Assert.Equal(flows[basin.OutletEdge], row.BasinOutletFlowRaw);
        }
        Assert.Equal(terrainBefore, world.Tiles.Select(t => t.TerrainCandidate).ToArray());
        int land = world.Tiles.Count(t => t.SurfaceCandidate == FoundationFineSurfaceKind.Land);
        var grouped = rows.ToLookup(r => r.OriginalTerrain);
        string prefix = $"LAB03C G{world.PhysicalTopology.Parameters.M} seed={world.Seed}";
        Console.WriteLine($"{prefix} land={land} exposed={rows.Count} half_or_more={rows.Count(r => r.AtLeastHalfCorners)} whole={whole.Length} partial_half={rows.Count(r => r.AtLeastHalfCorners && !r.WholeTile)} zero_outlet_flow={rows.Count(r => r.BasinOutletFlowRaw == 0)}");
        foreach (var group in world.Tiles.Where(t => t.SurfaceCandidate == FoundationFineSurfaceKind.Land).GroupBy(t => t.TerrainCandidate).OrderBy(g => g.Key))
        {
            var exposed = grouped[group.Key].ToArray();
            int original = group.Count();
            int wholeCount = exposed.Count(r => r.WholeTile);
            int half = exposed.Count(r => r.AtLeastHalfCorners);
            Assert.InRange(exposed.Length, 0, original);
            Console.WriteLine($"{prefix} terrain={group.Key} original={original} exposed={exposed.Length} half_or_more={half} whole={wholeCount} residual_if_whole={original - wholeCount} residual_if_half={original - half}");
        }
    }

}
