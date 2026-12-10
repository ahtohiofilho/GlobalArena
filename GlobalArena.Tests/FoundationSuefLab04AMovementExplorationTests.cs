using System.Xml.Linq;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab04AMovementExplorationTests
{
    [Fact]
    public void ScoutExploresPhysicalTilesAndCrossesRegionalBoardsWithoutTeleportation()
    {
        var topology = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(48, 0));
        var world = SuefFineTerrainCandidate.Generate(topology, 20261013UL);
        var drainage = SuefEdgeDrainageCandidate.Generate(world);
        var surface = SuefRetentionIntegratedCandidate.Generate(drainage, new(500_000, 50_000), 500_000);
        bool Land(StrategicCellId c) => surface.SurfaceAt(c) == FoundationFineSurfaceKind.Land;
        IReadOnlyList<StrategicCellId> Adjacent(StrategicCellId c) =>
            topology.Cells[checked((int)c.Value - 1)].AdjacentCellIds;
        PhysicalTacticalTileId Id(StrategicCellId c) => new(topology.Parameters, c);

        // Select a fixture witness with a real detour, not just the first
        // lake polygon (which could have only one terrestrial neighbor).
        StrategicCellId lake = default, start = default;
        StrategicCellId[] around = Array.Empty<StrategicCellId>();
        foreach (var candidate in surface.ChangedTerrain.Keys.OrderBy(c => c.Value))
        {
            if (!surface.IsProposedLake(candidate)) continue;
            var shores = Adjacent(candidate).Where(Land).OrderBy(c => c.Value).ToArray();
            foreach (var shore in shores)
            {
                var targets = shores.Where(c => c != shore && !Adjacent(shore).Contains(c)).ToHashSet();
                if (targets.Count == 0) continue;
                around = FindPath(new[] { shore }, targets.Contains, Adjacent, Land);
                if (around.Length == 0) continue;
                lake = candidate; start = shore; break;
            }
            if (around.Length > 0) break;
        }
        Assert.NotEmpty(around);
        var unit = new SuefMovementExplorationCandidate(surface, Id(start));
        Assert.Equal(Adjacent(start).Append(start).Select(Id).OrderBy(c => c.FineStrategicCellId.Value),
            unit.KnownTiles);
        Assert.Equal(SuefExplorationStepResult.WaterBlocked, unit.TryStep(Id(lake)));
        Assert.Equal(SuefExplorationStepResult.InvalidTile, unit.TryStep(default));
        Assert.Throws<ArgumentException>(() => new SuefMovementExplorationCandidate(surface, Id(lake)));
        var unknown = topology.Cells.Select(c => c.Id).First(c => !unit.KnownTiles.Contains(Id(c)));
        Assert.Null(unit.KnownTerrainAt(Id(unknown)));
        Assert.Empty(unit.PlanKnownRoute(Id(unknown)));
        Assert.Equal(SuefExplorationStepResult.Unknown, unit.TryStep(Id(unknown)));
        Assert.Equal(Id(start), unit.Position);
        Assert.Equal(0, unit.StepCount);
        var before = unit.KnownTiles.ToArray();
        Assert.Empty(unit.PlanKnownRoute(Id(lake)));
        Assert.Equal(before, unit.KnownTiles.ToArray());
        AuditFog(unit, topology, 4_000_000);

        // Fixture oracle finds a terrestrial path around the lake; only
        // the next adjacent revealed tile is issued as a scout command.
        // The witness was selected above using the fixture oracle.
        Assert.NotEmpty(around);
        Assert.True(around.Length >= 3);
        foreach (var c in around.Skip(1))
        {
            Assert.NotNull(unit.KnownTerrainAt(Id(c)));
            Assert.Equal(SuefExplorationStepResult.Moved, unit.TryStep(Id(c)));
        }
        var known = unit.KnownTiles.ToHashSet();
        var returnRoute = unit.PlanKnownRoute(Id(start));
        Assert.NotEmpty(returnRoute);
        Assert.Equal(unit.Position, returnRoute[0]);
        Assert.Equal(Id(start), returnRoute[^1]);
        Assert.All(returnRoute, c => Assert.Contains(c, known));
        for (int i = 1; i < returnRoute.Count; i++)
            Assert.Contains(returnRoute[i].FineStrategicCellId, Adjacent(returnRoute[i-1].FineStrategicCellId));
        Assert.Equal(SuefExplorationStepResult.NotAdjacent, unit.TryStep(Id(start)));
        foreach (var c in returnRoute.Skip(1))
            Assert.Equal(SuefExplorationStepResult.Moved, unit.TryStep(c));
        Assert.Equal(Id(start), unit.Position);

        // Use actual positive-area regional memberships, not synthetic
        // ownership or nearest-center assignments. Find two adjacent
        // regional boards near the lake and a terrestrial crossing.
        var regions = GoldbergStrategicTopologyGenerator.Generate(new GoldbergParameters(8, 0));
        // Use the existing public incidence diagnostic, not internal geometry
        // or a nearest-center approximation. Prefer boards incident to the
        // lake-detour start and their neighbors; other boards remain valid
        // crossing witnesses if this particular coast has no land crossing.
        var boards = SuefGeometricIncidenceProbe.BoardTiles(topology, regions,
            regions.Cells.Select(c => c.Id).ToArray());
        var incident = regions.Cells.Where(c => boards[c.Id].Contains(start)).ToArray();
        Assert.NotEmpty(incident);
        var nearby = incident.SelectMany(c => c.AdjacentCellIds.Append(c.Id)).ToHashSet();
        var selected = regions.Cells.Select(c => c.Id)
            .OrderByDescending(nearby.Contains).ThenBy(c => c.Value).ToArray();
        StrategicCellId[] crossing = Array.Empty<StrategicCellId>();
        StrategicCellId from = default, to = default;
        foreach (var a in selected)
        {
            foreach (var b in regions.Cells[checked((int)a.Value - 1)].AdjacentCellIds
                .Where(boards.ContainsKey).OrderBy(c => c.Value))
            {
                var left = boards[a].ToHashSet();
                var right = boards[b].ToHashSet();
                var union = left.Concat(right).ToHashSet();
                crossing = FindPath(left.Except(right).Where(Land),
                    c => right.Contains(c) && !left.Contains(c), Adjacent,
                    c => union.Contains(c) && Land(c));
                if (crossing.Length == 0) continue;
                from = a; to = b; break;
            }
            if (crossing.Length > 0) break;
        }
        Assert.NotEmpty(crossing);
        Assert.Contains(crossing[0], boards[from]);
        Assert.DoesNotContain(crossing[0], boards[to]);
        Assert.Contains(crossing[^1], boards[to]);
        Assert.DoesNotContain(crossing[^1], boards[from]);
        var scout = new SuefMovementExplorationCandidate(surface, Id(crossing[0]));
        foreach (var c in crossing.Skip(1))
            Assert.Equal(SuefExplorationStepResult.Moved, scout.TryStep(Id(c)));
        Assert.Equal(Id(crossing[^1]), scout.Position);
        Assert.Equal(crossing.Length - 1, scout.StepCount);
        Assert.Equal(scout.KnownTiles.Count, scout.KnownTiles.Distinct().Count());
        AuditFog(scout, topology, 4_000_000);
        Console.WriteLine($"LAB04A G8/G48 seed={world.Seed} lake={lake.Value} detour_steps={around.Length-1} from_region={from.Value} to_region={to.Value} crossing_steps={scout.StepCount} explored={scout.KnownTiles.Count}");
    }

    private static StrategicCellId[] FindPath(IEnumerable<StrategicCellId> starts,
        Func<StrategicCellId, bool> goal,
        Func<StrategicCellId, IReadOnlyList<StrategicCellId>> adjacent,
        Func<StrategicCellId, bool> allowed)
    {
        var previous = new Dictionary<StrategicCellId, StrategicCellId>();
        var queue = new Queue<StrategicCellId>();
        foreach (var c in starts.OrderBy(c => c.Value))
            if (allowed(c) && previous.TryAdd(c, c)) queue.Enqueue(c);
        while (queue.TryDequeue(out var c))
        {
            if (goal(c))
            {
                var path = new List<StrategicCellId> { c };
                while (previous[c] != c) { c = previous[c]; path.Add(c); }
                path.Reverse();
                return path.ToArray();
            }
            foreach (var next in adjacent(c).OrderBy(c => c.Value))
                if (allowed(next) && previous.TryAdd(next, c)) queue.Enqueue(next);
        }
        return Array.Empty<StrategicCellId>();
    }

    private static void AuditFog(SuefMovementExplorationCandidate scout,
        StrategicTopology topology, long cutoff)
    {
        var svg = scout.RenderForReview(4, cutoff);
        Assert.Equal(svg, scout.RenderForReview(4, cutoff));
        var root = XDocument.Parse(svg).Root!;
        XNamespace ns = root.Name.Namespace;
        var known = scout.KnownTiles.Select(c => c.FineStrategicCellId.Value).ToHashSet();
        foreach (var p in root.Elements(ns + "polygon"))
        {
            ulong id = (ulong)p.Attribute("data-tile-id")!;
            if (known.Contains(id)) Assert.NotNull(p.Attribute("data-terrain"));
            else
            {
                Assert.Null(p.Attribute("data-terrain"));
                Assert.Null(p.Attribute("data-original-terrain"));
                Assert.Null(p.Attribute("data-surface"));
                Assert.Equal("1", (string?)p.Attribute("data-unknown"));
            }
        }
        Assert.All(root.Descendants(ns + "g").Where(g => g.Attribute("data-glyph-tile") != null),
            g => Assert.Contains((ulong)g.Attribute("data-glyph-tile")!, known));
        Assert.All(root.Elements(ns + "line"), line =>
        {
            var edge = topology.Edges[checked((int)(ulong)line.Attribute("data-river-edge")! - 1)];
            Assert.All(edge.IncidentCellIds, c => Assert.Contains(c.Value, known));
            Assert.All(edge.IncidentVertexIds, v => Assert.All(
                topology.Vertices[checked((int)v.Value - 1)].IncidentCellIds,
                c => Assert.Contains(c.Value, known)));
        });
        Assert.Equal(scout.Position.FineStrategicCellId.Value,
            (ulong)Assert.Single(root.Elements(ns + "circle")).Attribute("data-scout-tile")!);
        using var buffer = new System.IO.MemoryStream();
        using (var gzip = new System.IO.Compression.GZipStream(buffer, System.IO.Compression.CompressionLevel.Optimal, true))
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(svg);
            gzip.Write(bytes, 0, bytes.Length);
        }
        Console.WriteLine($"LAB04A preview_step={scout.StepCount} svg_gzip_base64={Convert.ToBase64String(buffer.ToArray())}");
    }
}
