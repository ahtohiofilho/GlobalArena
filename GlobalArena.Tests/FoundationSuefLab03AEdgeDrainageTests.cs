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
        AuditProjection(drainage, rows);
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


    [Fact]
    public void RetentionClassificationRespectsDiscreteGeometryAndFrozenLand()
    {
        var reading = new SuefRetentionTileReading(default, SuefTerrainKind.ForestPlain,
            default, 6, 6, 100_000, 1_000_000);
        Assert.Equal(SuefTerrainKind.ForestPlain, SuefRetentionProjection.Classify(reading, 0, 0, 50_000));
        Assert.Equal(SuefTerrainKind.Wetland, SuefRetentionProjection.Classify(reading, 0, 49_999, 50_000));
        Assert.Equal(SuefTerrainKind.OpenWater, SuefRetentionProjection.Classify(reading, 0, 50_000, 50_000));
        Assert.Equal(SuefTerrainKind.Wetland, SuefRetentionProjection.Classify(reading with { CoveredCorners = 3 }, 0, 100_000, 50_000));
        Assert.Equal(SuefTerrainKind.ForestPlain, SuefRetentionProjection.Classify(reading with { CoveredCorners = 2 }, 0, 100_000, 50_000));
        var frozen = reading with { OriginalTerrain = SuefTerrainKind.FrozenPlain };
        Assert.Equal(SuefTerrainKind.FrozenPlain, SuefRetentionProjection.Classify(frozen, -800_000, 49_999, 50_000));
        Assert.Equal(SuefTerrainKind.FrozenWater, SuefRetentionProjection.Classify(frozen, -800_000, 50_000, 50_000));
    }

    private static void AuditProjection(SuefEdgeDrainageCandidate drainage, IReadOnlyList<SuefRetentionTileReading> audit)
    {
        var world = drainage.World;
        var byTile = audit.ToDictionary(r => r.Tile);
        var originals = world.Tiles.GroupBy(t => t.TerrainCandidate).ToDictionary(g => g.Key, g => g.Count());
        var previous = (SuefRetentionProjection?)null;
        foreach (long loss in new long[] { 250_000, 500_000, 1_000_000 })
        {
            var profile = new SuefRetentionProjectionProfile(loss, 50_000);
            var result = SuefRetentionProjection.Generate(drainage, profile);
            var replay = SuefRetentionProjection.Generate(drainage, profile);
            Assert.True(result.Basins.SequenceEqual(replay.Basins));
            Assert.True(result.Proposals.SequenceEqual(replay.Proposals));
            Assert.Equal(result.Proposals.Count, result.Proposals.Select(p => p.Tile).Distinct().Count());
            Assert.True(result.Basins.Sum(b => b.LocalSupplyRaw) <= drainage.TotalLiquidRunoffRaw);
            var basins = result.Basins.ToDictionary(b => b.Basin);
            foreach (var b in result.Basins)
            {
                Assert.True(b.LocalSupplyRaw >= 0);
                Assert.True(b.LossProxyRaw > 0);
                Assert.InRange(b.CandidateLevelSumRaw, b.FloorSumRaw, b.SpillLevelSumRaw);
            }
            if (previous is not null)
            {
                var old = previous.Basins.ToDictionary(b => b.Basin);
                Assert.All(result.Basins, b => Assert.True(b.CandidateLevelSumRaw <= old[b.Basin].CandidateLevelSumRaw));
                Assert.True(result.Proposals.Count <= previous.Proposals.Count);
            }
            previous = result;
            foreach (var p in result.Proposals)
            {
                var r = byTile[p.Tile];
                Assert.True(r.AtLeastHalfCorners);
                Assert.Equal(r.OriginalTerrain, p.OriginalTerrain);
                Assert.Equal(r.Basin, p.Basin);
                Assert.True(p.CandidateDepthSumRaw > 0);
                Assert.True(p.CandidateDepthSumRaw <= r.PotentialDepthSumRaw);
                var t = world.Tiles[checked((int)p.Tile.FineStrategicCellId.Value - 1)];
                Assert.Equal(basins[p.Basin].CandidateLevelSumRaw - 2L * t.ElevationRaw, p.CandidateDepthSumRaw);
                if (p.ProposedTerrain is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater)
                    Assert.True(r.WholeTile);
                else Assert.Equal(SuefTerrainKind.Wetland, p.ProposedTerrain);
            }
            AuditTopology(drainage, profile, result);
            string prefix = $"LAB03D G{world.PhysicalTopology.Parameters.M} seed={world.Seed} loss={loss} min_depth=50000";
            int land = world.Tiles.Count(t => t.SurfaceCandidate == FoundationFineSurfaceKind.Land);
            int lakes = result.Proposals.Count(p => p.ProposedTerrain is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater);
            Console.WriteLine($"{prefix} land={land} projected_lake_tiles={lakes} projected_wetlands={result.Proposals.Count - lakes} local_supply={result.Basins.Sum(b => b.LocalSupplyRaw)} eligible_basins={result.Basins.Count}");
            foreach (var g in result.Proposals.GroupBy(p => p.OriginalTerrain).OrderBy(g => g.Key))
            {
                int original = originals[g.Key];
                int removed = g.Count();
                Assert.InRange(removed, 1, original);
                Console.WriteLine($"{prefix} terrain={g.Key} original={original} to_lake={g.Count(p => p.ProposedTerrain is SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater)} to_wetland={g.Count(p => p.ProposedTerrain == SuefTerrainKind.Wetland)} residual={original - removed}");
            }
        }
    }


    private static void AuditTopology(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile, SuefRetentionProjection projection)
    {
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        var before = world.Tiles.Select(t => t.TerrainCandidate).ToArray();
        var flowBefore = drainage.Edges.ToArray();
        var result = SuefRetentionTopologyAudit.Generate(drainage, profile);
        var replay = SuefRetentionTopologyAudit.Generate(drainage, profile);
        Assert.True(result.Geometry.SequenceEqual(replay.Geometry));
        Assert.True(result.Edges.SequenceEqual(replay.Edges));
        Assert.True(result.Lakes.SequenceEqual(replay.Lakes));
        Assert.True(projection.Proposals.SequenceEqual(result.Geometry.Select(g => g.Previous)));
        var lakeIds = result.Geometry.Where(g => SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .Select(g => g.Previous.Tile.FineStrategicCellId).ToHashSet();
        var levels = projection.Basins.ToDictionary(b => b.Basin, b => b.CandidateLevelSumRaw);
        var members = drainage.Basins.ToDictionary(b => b.Id, b => b.Vertices.ToHashSet());
        foreach (var g in result.Geometry)
        {
            var p = g.Previous;
            var corners = topology.Cells[checked((int)p.Tile.FineStrategicCellId.Value - 1)].IncidentVertexIds;
            Assert.InRange(g.ConnectedCorners, 0, g.SpillCorners);
            Assert.Equal(g.SpillCorners, corners.Count(members[p.Basin].Contains));
            Assert.True(g.RefinedTerrain == p.OriginalTerrain ||
                g.RefinedTerrain == p.ProposedTerrain ||
                (SuefRetentionTopologyAudit.IsLake(p.ProposedTerrain) && g.RefinedTerrain == SuefTerrainKind.Wetland));
            if (SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            {
                Assert.Equal(corners.Count, g.ConnectedCorners);
                // Independent reachability from the first corner across the
                // actual physical graph, not the drainage predecessor tree.
                var reached = new HashSet<StrategicVertexId> { corners[0] };
                var queue = new Queue<StrategicVertexId>();
                queue.Enqueue(corners[0]);
                while (queue.TryDequeue(out var at))
                    foreach (var id in topology.Vertices[checked((int)at.Value - 1)].IncidentEdgeIds)
                    {
                        var edge = topology.Edges[checked((int)id.Value - 1)];
                        if (!edge.IncidentVertexIds.All(members[p.Basin].Contains)) continue;
                        var banks = edge.IncidentCellIds.Select(c => world.Tiles[checked((int)c.Value - 1)]).ToArray();
                        if (banks.Any(t => t.SurfaceCandidate != FoundationFineSurfaceKind.Land) ||
                            banks.Sum(t => t.ElevationRaw) >= levels[p.Basin]) continue;
                        var next = edge.IncidentVertexIds.Single(v => v != at);
                        if (reached.Add(next)) queue.Enqueue(next);
                    }
                Assert.All(corners, c => Assert.Contains(c, reached));
            }
            if (g.RefinedTerrain == SuefTerrainKind.Wetland && g.RefinedTerrain != p.OriginalTerrain)
                Assert.True(2 * g.ConnectedCorners >= corners.Count);
        }
        Assert.Equal(lakeIds.Count, result.Lakes.Sum(l => l.TileCount));
        Assert.All(result.Lakes, l =>
        {
            Assert.True(l.TileCount > 0);
            Assert.InRange(l.BasinCount, 1, l.TileCount);
            Assert.Contains(l.Id, lakeIds);
        });
        Assert.Equal(result.Edges.Count, drainage.Edges.Count);
        var raw = drainage.Edges.ToDictionary(e => e.Flow.Edge);
        foreach (var e in result.Edges)
        {
            var f = raw[e.Edge].Flow;
            var edge = topology.Edges[checked((int)e.Edge.Value - 1)];
            Assert.InRange(e.NewWaterBanks, 0, 2);
            Assert.Equal(edge.IncidentCellIds.Count(lakeIds.Contains), e.NewWaterBanks);
            Assert.Equal(f.FlowRaw, e.OriginalFlowRaw);
            bool Touches(StrategicVertexId v) => topology.Vertices[checked((int)v.Value - 1)]
                .IncidentCellIds.Any(lakeIds.Contains);
            Assert.Equal(Touches(f.From), e.FromTouchesNewWater);
            Assert.Equal(Touches(f.To), e.ToTouchesNewWater);
            if (e.NewWaterBanks > 0) Assert.True(e.FromTouchesNewWater && e.ToTouchesNewWater);
        }
        var ledger = SuefLakeFlowLedger.Generate(drainage, profile);
        Assert.True(result.Lakes.Select(l => l.Id).SequenceEqual(ledger.Lakes.Select(l => l.Lake)));
        Assert.Equal(ledger.Lakes.Sum(l => l.Outlets), ledger.ExitLinks.Count);
        Assert.Equal(ledger.ExitLinks.Count, ledger.ExitLinks.Select(l => l.Exit).Distinct().Count());
        Assert.True(ledger.Lakes.Sum(l => l.LocalRunoffRaw) <= drainage.TotalLiquidRunoffRaw);
        Assert.InRange(ledger.UnresolvedContractedNodes, 0, ledger.Lakes.Count);
        var lakeVertices = lakeIds.SelectMany(id => topology.Cells[checked((int)id.Value - 1)].IncidentVertexIds).ToHashSet();
        Assert.Equal(lakeVertices.Count, ledger.Lakes.Sum(l => l.VertexCount));
        var ids = ledger.Lakes.Select(l => l.Lake).ToHashSet();
        Assert.All(ledger.Lakes, l =>
        {
            Assert.True(l.VertexCount > 0);
            Assert.True(l.Outlets > 0);
            Assert.True(l.IncomingRaw >= 0 && l.LocalRunoffRaw >= 0 && l.OutgoingRaw >= 0);
            Assert.Equal(l.IncomingRaw + l.LocalRunoffRaw, l.OutgoingRaw);
        });
        var byExit = ledger.ExitLinks.ToDictionary(l => l.Exit);
        foreach (var edge in result.Edges.Where(e => e.FromTouchesNewWater && !e.ToTouchesNewWater))
            Assert.Contains(edge.Edge, byExit.Keys);
        foreach (var link in ledger.ExitLinks)
        {
            Assert.Contains(link.FromLake, ids);
            if (link.NextLake.HasValue) Assert.Contains(link.NextLake.Value, ids);
            var f = raw[link.Exit].Flow;
            Assert.Contains(f.From, lakeVertices);
        }
        if (topology.Parameters.M == 48 && world.Seed == 20261012UL && profile.BaseLossPerTileRaw == 500_000)
        {
            var ledgerReplay = SuefLakeFlowLedger.Generate(drainage, profile);
            Assert.True(ledger.Lakes.SequenceEqual(ledgerReplay.Lakes));
            Assert.True(ledger.ExitLinks.SequenceEqual(ledgerReplay.ExitLinks));
            Assert.Equal(ledger.UnresolvedContractedNodes, ledgerReplay.UnresolvedContractedNodes);
        }
        string ledgerPrefix = $"LAB03F G{topology.Parameters.M} seed={world.Seed} loss={profile.BaseLossPerTileRaw}";
        Console.WriteLine($"{ledgerPrefix} lakes={ledger.Lakes.Count} inlets={ledger.Lakes.Sum(l => l.Inlets)} outlets={ledger.Lakes.Sum(l => l.Outlets)} multiple_outlets={ledger.Lakes.Count(l => l.Outlets > 1)} gross_in={ledger.Lakes.Sum(l => l.IncomingRaw)} local={ledger.Lakes.Sum(l => l.LocalRunoffRaw)} gross_out={ledger.Lakes.Sum(l => l.OutgoingRaw)} same_lake_reentry={ledger.ExitLinks.Count(l => l.NextLake == l.FromLake)} next_lake={ledger.ExitLinks.Count(l => l.NextLake.HasValue && l.NextLake != l.FromLake)} unresolved={ledger.UnresolvedContractedNodes}");
        foreach (var l in ledger.Lakes)
            Console.WriteLine($"{ledgerPrefix} lake={l.Lake.Value} vertices={l.VertexCount} inlets={l.Inlets} outlets={l.Outlets} in={l.IncomingRaw} local={l.LocalRunoffRaw} out={l.OutgoingRaw}");
        AuditConservativeFlow(drainage, profile, lakeVertices, ledger);
        AuditLakeLoss(drainage, profile, result);
        if (profile.BaseLossPerTileRaw == 500_000) AuditIntegratedPreview(drainage, profile, result);
        Assert.Equal(before, world.Tiles.Select(t => t.TerrainCandidate).ToArray());
        Assert.True(flowBefore.SequenceEqual(drainage.Edges));
        string prefix = $"LAB03E G{topology.Parameters.M} seed={world.Seed} loss={profile.BaseLossPerTileRaw}";
        int wetlands = result.Geometry.Count(g => g.RefinedTerrain == SuefTerrainKind.Wetland &&
            g.RefinedTerrain != g.Previous.OriginalTerrain);
        Console.WriteLine($"{prefix} previous={projection.Proposals.Count} refined_lake_tiles={lakeIds.Count} refined_wetlands={wetlands} changed={result.Geometry.Count(g => g.RefinedTerrain != g.Previous.ProposedTerrain)} lake_components={result.Lakes.Count} largest_lake={result.Lakes.Select(l => l.TileCount).DefaultIfEmpty(0).Max()} cross_basin={result.Lakes.Count(l => l.BasinCount > 1)} coastal_contact={result.Lakes.Count(l => l.TouchesOriginalWater)}");
        foreach (long cutoff in new long[] { 500_000, 1_000_000, 2_000_000, 4_000_000, 8_000_000 })
        {
            var selected = result.Edges.Where(e => e.OriginalFlowRaw >= cutoff).ToArray();
            Console.WriteLine($"{prefix} cutoff={cutoff} edges={selected.Length} two_land={selected.Count(e => e.NewWaterBanks == 0)} shore={selected.Count(e => e.NewWaterBanks == 1)} submerged={selected.Count(e => e.NewWaterBanks == 2)} enters={selected.Count(e => e.NewWaterBanks == 0 && !e.FromTouchesNewWater && e.ToTouchesNewWater)} exits={selected.Count(e => e.NewWaterBanks == 0 && e.FromTouchesNewWater && !e.ToTouchesNewWater)} both_contacts={selected.Count(e => e.NewWaterBanks == 0 && e.FromTouchesNewWater && e.ToTouchesNewWater)}");
        }
        foreach (var g in result.Geometry.Where(g => g.RefinedTerrain != g.Previous.OriginalTerrain)
            .GroupBy(g => g.Previous.OriginalTerrain).OrderBy(g => g.Key))
            Console.WriteLine($"{prefix} terrain={g.Key} converted={g.Count()} residual={world.Tiles.Count(t => t.TerrainCandidate == g.Key) - g.Count()}");
    }


    private static void AuditConservativeFlow(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile, HashSet<StrategicVertexId> lakeVertices,
        SuefLakeFlowLedger ledger)
    {
        var zero = SuefConservativeFlowCandidate.Generate(drainage,
            new Dictionary<StrategicVertexId, long>());
        Assert.Equal(0L, zero.TotalAppliedLossRaw);
        Assert.Equal(drainage.CoastalRunoffRaw, zero.CoastalRunoffRaw);
        Assert.True(drainage.Edges.Select(e => e.Flow).SequenceEqual(zero.Edges));
        Assert.Equal(drainage.TotalLiquidRunoffRaw, zero.Vertices.Sum(v => v.LocalRaw));
        var localDemand = zero.Vertices.Where(v => lakeVertices.Contains(v.Vertex))
            .ToDictionary(v => v.Vertex, v => v.LocalRaw);
        Assert.Equal(lakeVertices.Count, localDemand.Count);
        Assert.Equal(ledger.Lakes.Sum(l => l.LocalRunoffRaw), localDemand.Values.Sum());
        var local = SuefConservativeFlowCandidate.Generate(drainage, localDemand);
        var full = SuefConservativeFlowCandidate.Generate(drainage,
            lakeVertices.ToDictionary(v => v, _ => long.MaxValue));
        Assert.Equal(localDemand.Values.Sum(), local.TotalAppliedLossRaw);
        Assert.True(zero.CoastalRunoffRaw >= local.CoastalRunoffRaw);
        Assert.True(local.CoastalRunoffRaw >= full.CoastalRunoffRaw);
        Assert.True(local.TotalAppliedLossRaw <= full.TotalAppliedLossRaw);
        var previous = zero;
        foreach (var candidate in new[] { zero, local, full })
        {
            Assert.Equal(drainage.TotalLiquidRunoffRaw,
                candidate.CoastalRunoffRaw + candidate.TotalAppliedLossRaw);
            Assert.Equal(candidate.TotalAppliedLossRaw, candidate.Vertices.Sum(v => v.AppliedLossRaw));
            Assert.Equal(candidate.CoastalRunoffRaw,
                candidate.Vertices.Where(v => v.IsCoastalTerminal).Sum(v => v.RemainingRaw));
            Assert.Equal(zero.Vertices.Count, candidate.Vertices.Count);
            Assert.Equal(zero.Edges.Count, candidate.Edges.Count);
            var incoming = candidate.Edges.GroupBy(e => e.To)
                .ToDictionary(g => g.Key, g => g.Sum(e => e.FlowRaw));
            var outgoing = candidate.Edges.ToDictionary(e => e.From);
            foreach (var v in candidate.Vertices)
            {
                Assert.Equal(incoming.GetValueOrDefault(v.Vertex), v.IncomingRaw);
                Assert.Equal(v.LocalRaw + v.IncomingRaw, v.AppliedLossRaw + v.RemainingRaw);
                Assert.InRange(v.AppliedLossRaw, 0L, v.RequestedLossRaw);
                Assert.True(v.RemainingRaw >= 0);
                if (!lakeVertices.Contains(v.Vertex)) Assert.Equal(0L, v.AppliedLossRaw);
                if (v.IsCoastalTerminal) Assert.False(outgoing.ContainsKey(v.Vertex));
                else Assert.Equal(v.RemainingRaw, outgoing[v.Vertex].FlowRaw);
                if (ReferenceEquals(candidate, full) && lakeVertices.Contains(v.Vertex))
                    Assert.Equal(0L, v.RemainingRaw);
            }
            for (int i = 0; i < candidate.Edges.Count; i++)
            {
                var edge = candidate.Edges[i];
                var prior = previous.Edges[i];
                Assert.Equal(prior.Edge, edge.Edge);
                Assert.Equal(prior.From, edge.From);
                Assert.Equal(prior.To, edge.To);
                Assert.InRange(edge.FlowRaw, 0L, prior.FlowRaw);
            }
            previous = candidate;
        }
        var world = drainage.World;
        if (world.PhysicalTopology.Parameters.M == 48 && world.Seed == 20261012UL &&
            profile.BaseLossPerTileRaw == 500_000)
        {
            var replay = SuefConservativeFlowCandidate.Generate(drainage, localDemand);
            Assert.True(local.Edges.SequenceEqual(replay.Edges));
            Assert.True(local.Vertices.SequenceEqual(replay.Vertices));
            var inland = drainage.Edges.First().Flow.From;
            Assert.Throws<ArgumentOutOfRangeException>(() => SuefConservativeFlowCandidate.Generate(
                drainage, new Dictionary<StrategicVertexId, long> { [inland] = -1L }));
            var coast = zero.Vertices.First(v => v.IsCoastalTerminal).Vertex;
            Assert.Throws<ArgumentOutOfRangeException>(() => SuefConservativeFlowCandidate.Generate(
                drainage, new Dictionary<StrategicVertexId, long> { [coast] = 1L }));
        }
        string prefix = $"LAB03G G{world.PhysicalTopology.Parameters.M} seed={world.Seed} loss_profile={profile.BaseLossPerTileRaw}";
        Console.WriteLine($"{prefix} total={drainage.TotalLiquidRunoffRaw} lake_vertices={lakeVertices.Count} zero_coast={zero.CoastalRunoffRaw} local_loss={local.TotalAppliedLossRaw} local_coast={local.CoastalRunoffRaw} full_loss={full.TotalAppliedLossRaw} full_coast={full.CoastalRunoffRaw} contraction_unresolved={ledger.UnresolvedContractedNodes}");
        foreach (long cutoff in new long[] { 500_000, 1_000_000, 2_000_000, 4_000_000, 8_000_000 })
            Console.WriteLine($"{prefix} cutoff={cutoff} zero_edges={zero.Edges.Count(e => e.FlowRaw >= cutoff)} local_edges={local.Edges.Count(e => e.FlowRaw >= cutoff)} full_edges={full.Edges.Count(e => e.FlowRaw >= cutoff)}");
    }


    [Fact]
    public void LakeDemandIsThermallyMonotonicAndExcludesFrozenWater()
    {
        long previous = -1;
        for (long t = -1_000_000; t <= 1_000_000; t += 100_000)
        {
            long demand = SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater, t, 500_000);
            Assert.InRange(demand, 0L, 500_000L);
            Assert.True(demand >= previous);
            Assert.Equal(0L, SuefLakeLossCandidate.TileDemand(SuefTerrainKind.FrozenWater, t, 500_000));
            Assert.Equal(0L, SuefLakeLossCandidate.TileDemand(SuefTerrainKind.Wetland, t, 500_000));
            Assert.Equal(0L, SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater, t, 0));
            previous = demand;
        }
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            SuefLakeLossCandidate.TileDemand(SuefTerrainKind.OpenWater, 0, -1));
    }

    private static void AuditLakeLoss(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile, SuefRetentionTopologyAudit geometry)
    {
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        var expected = geometry.Geometry.Where(g => SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .ToDictionary(g => g.Previous.Tile, g => g.RefinedTerrain);
        long[] rates = { 0, 250_000, 500_000, 1_000_000 };
        var cases = SuefLakeLossCandidate.Generate(drainage, profile, rates);
        Assert.True(rates.SequenceEqual(cases.Select(c => c.CoefficientRaw)));
        Assert.True(drainage.Edges.Select(e => e.Flow).SequenceEqual(cases[0].Flow.Edges));
        var prior = cases[0];
        foreach (var candidate in cases)
        {
            Assert.Equal(expected.Count, candidate.Tiles.Count);
            Assert.Equal(expected.Count, candidate.Tiles.Select(t => t.Tile).Distinct().Count());
            var requests = new Dictionary<StrategicVertexId, long>();
            foreach (var row in candidate.Tiles)
            {
                Assert.Equal(expected[row.Tile], row.Terrain);
                int i = checked((int)row.Tile.FineStrategicCellId.Value - 1);
                Assert.Equal(world.Tiles[i].TemperatureRaw, row.TemperatureRaw);
                Assert.InRange(row.RequestedLossRaw, 0L, candidate.CoefficientRaw);
                if (row.Terrain == SuefTerrainKind.FrozenWater)
                    Assert.Equal(0L, row.RequestedLossRaw);
                var corners = topology.Cells[i].IncidentVertexIds.OrderBy(v => v.Value).ToArray();
                for (int j = 0; j < corners.Length; j++)
                {
                    long share = row.RequestedLossRaw / corners.Length +
                        (j < row.RequestedLossRaw % corners.Length ? 1L : 0L);
                    if (share > 0) requests[corners[j]] = checked(requests.GetValueOrDefault(corners[j]) + share);
                }
            }
            Assert.Equal(requests.Count, candidate.Requests.Count);
            Assert.All(requests, p => Assert.Equal(p.Value, candidate.Requests[p.Key]));
            Assert.Equal(candidate.Tiles.Sum(t => t.RequestedLossRaw), candidate.TotalRequestedLossRaw);
            Assert.Equal(requests.Values.Sum(), candidate.TotalRequestedLossRaw);
            Assert.InRange(candidate.Flow.TotalAppliedLossRaw, 0L, candidate.TotalRequestedLossRaw);
            Assert.Equal(drainage.TotalLiquidRunoffRaw,
                candidate.Flow.CoastalRunoffRaw + candidate.Flow.TotalAppliedLossRaw);
            Assert.True(candidate.TotalRequestedLossRaw >= prior.TotalRequestedLossRaw);
            Assert.True(candidate.Flow.TotalAppliedLossRaw >= prior.Flow.TotalAppliedLossRaw);
            Assert.All(prior.Requests, p => Assert.True(candidate.Requests.GetValueOrDefault(p.Key) >= p.Value));
            Assert.Equal(prior.Flow.Edges.Count, candidate.Flow.Edges.Count);
            for (int i = 0; i < candidate.Flow.Edges.Count; i++)
            {
                var edge = candidate.Flow.Edges[i];
                Assert.Equal(prior.Flow.Edges[i].Edge, edge.Edge);
                Assert.InRange(edge.FlowRaw, 0L, prior.Flow.Edges[i].FlowRaw);
            }
            Assert.All(candidate.Flow.Vertices, v =>
                Assert.Equal(candidate.Requests.GetValueOrDefault(v.Vertex), v.RequestedLossRaw));
            string prefix = $"LAB03H G{topology.Parameters.M} seed={world.Seed} geometry={profile.BaseLossPerTileRaw} rate={candidate.CoefficientRaw}";
            Console.WriteLine($"{prefix} total={drainage.TotalLiquidRunoffRaw} open_tiles={candidate.Tiles.Count(t => t.Terrain == SuefTerrainKind.OpenWater)} frozen_tiles={candidate.Tiles.Count(t => t.Terrain == SuefTerrainKind.FrozenWater)} requested={candidate.TotalRequestedLossRaw} applied={candidate.Flow.TotalAppliedLossRaw} unmet={candidate.TotalRequestedLossRaw - candidate.Flow.TotalAppliedLossRaw} coastal={candidate.Flow.CoastalRunoffRaw} capped_vertices={candidate.Flow.Vertices.Count(v => v.AppliedLossRaw < v.RequestedLossRaw)}");
            foreach (long cutoff in new long[] { 500_000, 1_000_000, 2_000_000, 4_000_000, 8_000_000 })
                Console.WriteLine($"{prefix} cutoff={cutoff} edges={candidate.Flow.Edges.Count(e => e.FlowRaw >= cutoff)}");
            prior = candidate;
        }
        if (topology.Parameters.M == 48 && world.Seed == 20261012UL &&
            profile.BaseLossPerTileRaw == 500_000)
        {
            var replay = SuefLakeLossCandidate.Generate(drainage, profile, new long[] { 500_000 }).Single();
            Assert.True(cases[2].Tiles.SequenceEqual(replay.Tiles));
            Assert.True(cases[2].Flow.Vertices.SequenceEqual(replay.Flow.Vertices));
            Assert.True(cases[2].Flow.Edges.SequenceEqual(replay.Flow.Edges));
        }
    }


    private static void AuditIntegratedPreview(SuefEdgeDrainageCandidate drainage,
        SuefRetentionProjectionProfile profile, SuefRetentionTopologyAudit prior)
    {
        var world = drainage.World;
        var topology = world.PhysicalTopology;
        var candidate = SuefRetentionIntegratedCandidate.Generate(drainage, profile, 500_000);
        Assert.True(prior.Geometry.SequenceEqual(candidate.Geometry.Geometry));
        Assert.Equal(drainage.TotalLiquidRunoffRaw,
            candidate.Loss.Flow.TotalAppliedLossRaw + candidate.Loss.Flow.CoastalRunoffRaw);
        Assert.True(candidate.UnmetLossRaw >= 0);
        var changes = prior.Geometry.Where(g => g.RefinedTerrain != g.Previous.OriginalTerrain)
            .ToDictionary(g => g.Previous.Tile.FineStrategicCellId, g => g.RefinedTerrain);
        Assert.Equal(changes.Count, candidate.ChangedTerrain.Count);
        Assert.All(changes, p => Assert.Equal(p.Value, candidate.ChangedTerrain[p.Key]));
        // One proposed categorical terrain per physical tile; no elevation
        // modifier or alternate tactical terrain authority.
        foreach (var cell in topology.Cells)
        {
            var tile = world.Tiles[checked((int)cell.Id.Value - 1)];
            var expected = changes.GetValueOrDefault(cell.Id, tile.TerrainCandidate);
            Assert.Equal(expected, candidate.TerrainAt(cell.Id));
            Assert.Equal(SuefTerrainClassifier.Surface(expected), candidate.SurfaceAt(cell.Id));
            Assert.Equal(changes.ContainsKey(cell.Id) && SuefRetentionTopologyAudit.IsLake(expected),
                candidate.IsProposedLake(cell.Id));
        }
        Assert.Throws<ArgumentOutOfRangeException>(() => candidate.TerrainAt(default));
        var lakeTiles = changes.Where(p => SuefRetentionTopologyAudit.IsLake(p.Value))
            .Select(p => p.Key).ToHashSet();
        var lakeCorners = lakeTiles.SelectMany(c => topology.Cells[checked((int)c.Value - 1)].IncidentVertexIds).ToHashSet();
        var original = drainage.Edges.ToDictionary(e => e.Flow.Edge, e => e.Flow);
        Assert.Equal(original.Count, candidate.Edges.Count);
        foreach (var row in candidate.Edges)
        {
            var f = row.Residual;
            var edge = topology.Edges[checked((int)f.Edge.Value - 1)];
            int banks = edge.IncidentCellIds.Count(lakeTiles.Contains);
            Assert.Equal(banks == 0, row.IsRiver);
            Assert.Equal(original[f.Edge].From, f.From);
            Assert.Equal(original[f.Edge].To, f.To);
            Assert.InRange(f.FlowRaw, 0L, original[f.Edge].FlowRaw);
            if (banks == 1) Assert.Equal(SuefRetentionEdgeRole.Shore, row.Role);
            else if (banks == 2) Assert.Equal(SuefRetentionEdgeRole.Submerged, row.Role);
            else
            {
                bool from = lakeCorners.Contains(f.From), to = lakeCorners.Contains(f.To);
                var expected = from && to ? SuefRetentionEdgeRole.LakeToLakeContact :
                    from ? SuefRetentionEdgeRole.LakeOutlet : to ? SuefRetentionEdgeRole.LakeInlet :
                    SuefRetentionEdgeRole.TerrestrialRiver;
                Assert.Equal(expected, row.Role);
            }
        }
        // Compare identical raw thresholds and tile-count normalized controls.
        // G48 is a comparison denominator here, not the production resolution.
        const int referenceTiles = 10 * 48 * 48 + 2;
        string prefix = $"LAB03I G{topology.Parameters.M} seed={world.Seed}";
        foreach (long baseline in new long[] { 2_000_000, 4_000_000, 8_000_000 })
        {
            long scaled = SuefRetentionIntegratedCandidate.ScaleCutoff(baseline, referenceTiles, topology.Cells.Count);
            var raw = candidate.MaterializedRivers(baseline);
            var normalized = candidate.MaterializedRivers(scaled);
            Assert.Equal(candidate.Edges.Count(e => e.IsRiver && e.Residual.FlowRaw >= scaled), normalized.Count);
            Assert.All(normalized, e => Assert.True(e.IsRiver && e.Residual.FlowRaw >= scaled));
            Console.WriteLine($"{prefix} reference_cutoff={baseline} scaled_cutoff={scaled} raw_rivers={raw.Count} scaled_rivers={normalized.Count} inlet={normalized.Count(e => e.Role == SuefRetentionEdgeRole.LakeInlet)} outlet={normalized.Count(e => e.Role == SuefRetentionEdgeRole.LakeOutlet)} both={normalized.Count(e => e.Role == SuefRetentionEdgeRole.LakeToLakeContact)} unmet={candidate.UnmetLossRaw}");
        }
        if (prior.Lakes.Count == 0) return;
        var focus = prior.Lakes.OrderByDescending(l => l.TileCount).ThenBy(l => l.Id.Value).First().Id;
        const int radius = 4;
        long cutoff = SuefRetentionIntegratedCandidate.ScaleCutoff(4_000_000, referenceTiles, topology.Cells.Count);
        string svg = candidate.Render(focus, radius, cutoff);
        Assert.Equal(svg, candidate.Render(focus, radius, cutoff));
        var root = XDocument.Parse(svg).Root!;
        var baseRoot = XDocument.Parse(SuefTerrainPreview.Render(world, focus, radius, drainage, cutoff)).Root!;
        XNamespace ns = "http://www.w3.org/2000/svg";
        var polygons = root.Elements(ns + "polygon").ToDictionary(p => (ulong)p.Attribute("data-tile-id")!);
        Assert.Equal(baseRoot.Elements(ns + "polygon").Count(), polygons.Count);
        foreach (var p in baseRoot.Elements(ns + "polygon"))
        {
            ulong id = (ulong)p.Attribute("data-tile-id")!;
            var actual = polygons[id];
            var tile = world.Tiles[checked((int)id - 1)];
            var terrain = changes.GetValueOrDefault(tile.Id.FineStrategicCellId, tile.TerrainCandidate);
            Assert.Equal((string?)p.Attribute("points"), (string?)actual.Attribute("points"));
            Assert.Equal(terrain.ToString(), (string?)actual.Attribute("data-terrain"));
            Assert.Equal(SuefTerrainClassifier.Surface(terrain).ToString(), (string?)actual.Attribute("data-surface"));
            if (terrain == tile.TerrainCandidate) Assert.Equal(p.ToString(), actual.ToString());
            else Assert.Equal(tile.TerrainCandidate.ToString(), (string?)actual.Attribute("data-original-terrain"));
        }
        var expectedRivers = candidate.MaterializedRivers(cutoff).Where(e =>
            topology.Edges[checked((int)e.Residual.Edge.Value - 1)].IncidentCellIds.Any(c => polygons.ContainsKey(c.Value)))
            .ToDictionary(e => e.Residual.Edge.Value);
        var lines = root.Elements(ns + "line").ToArray();
        Assert.Equal(expectedRivers.Keys.Order().ToArray(),
            lines.Select(l => (ulong)l.Attribute("data-river-edge")!).Order().ToArray());
        var originalLines = baseRoot.Elements(ns + "line").ToDictionary(l => (ulong)l.Attribute("data-river-edge")!);
        foreach (var line in lines)
        {
            ulong id = (ulong)line.Attribute("data-river-edge")!;
            var expected = expectedRivers[id];
            Assert.Equal(expected.Residual.FlowRaw, (long)line.Attribute("data-flow")!);
            Assert.Equal(expected.Role.ToString(), (string?)line.Attribute("data-river-role"));
            foreach (string key in new[] { "x1", "y1", "x2", "y2" })
                Assert.Equal((string?)originalLines[id].Attribute(key), (string?)line.Attribute(key));
        }
        string review = candidate.RenderForReview(focus, radius, cutoff);
        if (topology.Parameters.M == 48 && world.Seed == 20261012UL)
            Assert.Equal(review, candidate.RenderForReview(focus, radius, cutoff));
        var reviewRoot = XDocument.Parse(review).Root!;
        var overlay = Assert.Single(reviewRoot.Elements(ns + "g"));
        Assert.Equal("1", (string?)overlay.Attribute("data-terrain-glyphs"));
        var groups = overlay.Elements(ns + "g").ToDictionary(g => (ulong)g.Attribute("data-glyph-tile")!);
        foreach (var p in polygons)
        {
            var kind = Enum.Parse<SuefTerrainKind>((string)p.Value.Attribute("data-terrain")!);
            bool expectedGlyph = kind is SuefTerrainKind.ForestPlain or SuefTerrainKind.ForestHill
                or SuefTerrainKind.AridHill or SuefTerrainKind.GrasslandHill or SuefTerrainKind.FrozenHill
                or SuefTerrainKind.AridHighland or SuefTerrainKind.VegetatedHighland or SuefTerrainKind.FrozenHighland
                or SuefTerrainKind.RockyMountain or SuefTerrainKind.FrozenMountain or SuefTerrainKind.Wetland;
            Assert.Equal(expectedGlyph, groups.ContainsKey(p.Key));
            if (expectedGlyph)
            {
                Assert.Equal(kind.ToString(), (string?)groups[p.Key].Attribute("data-glyph-kind"));
                Assert.NotEmpty(groups[p.Key].Elements(ns + "path"));
            }
        }
        Assert.True(reviewRoot.Elements().TakeWhile(e => e != overlay).Any(e => e.Name == ns + "polygon"));
        Assert.DoesNotContain(reviewRoot.Elements().TakeWhile(e => e != overlay), e => e.Name == ns + "line");
        overlay.Remove();
        Assert.Equal(root.ToString(SaveOptions.DisableFormatting),
            reviewRoot.ToString(SaveOptions.DisableFormatting));
        svg = review;
        // Compact recoverable SVG evidence in CI logs, no workflow change.
        var bytes = System.Text.Encoding.UTF8.GetBytes(svg);
        using var buffer = new System.IO.MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(buffer, System.IO.Compression.CompressionLevel.Optimal, true))
            gzip.Write(bytes, 0, bytes.Length);
        Console.WriteLine($"{prefix} preview_focus={focus.Value} radius={radius} cutoff={cutoff} svg_gzip_base64={Convert.ToBase64String(buffer.ToArray())}");
    }

}
