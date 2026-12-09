using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationMultiscaleBoardRingTests
{
    [Theory]
    [InlineData(6)]
    [InlineData(12)]
    public void AuditBoardCentersRingsAndSharedPerimeter(int resolution)
    {
        var map = PhysicalTacticalIncidenceMapper.Materialize(new GoldbergScaledRefinement(
            new GoldbergParameters(resolution, 0), new GoldbergParameters(resolution * 6, 0)));
        var anchors = PhysicalTacticalIncidenceMapper.DiagnoseCanonicalAnchors(map.Refinement);
        Assert.Equal(map.CoarseTopology.Cells.Count, anchors.Count);
        var fine = map.FineTopology.Cells.ToDictionary(c => c.Id);
        var incidence = map.TileIncidences.ToDictionary(r => r.PhysicalTacticalTileId.FineStrategicCellId);
        var boards = map.CoarseTopology.Cells.ToDictionary(c => c.Id,
            _ => new HashSet<StrategicCellId>());
        foreach (var row in map.TileIncidences)
            foreach (var parent in row.IncidentCoarseCellIds)
                boards[parent].Add(row.PhysicalTacticalTileId.FineStrategicCellId);

        Dictionary<StrategicCellId, int> Distances(StrategicCellId start, HashSet<StrategicCellId> allowed)
        {
            var result = new Dictionary<StrategicCellId, int> { [start] = 0 };
            var queue = new Queue<StrategicCellId>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                foreach (var neighbor in fine[current].AdjacentCellIds)
                    if (allowed.Contains(neighbor) && result.TryAdd(neighbor, result[current] + 1))
                        queue.Enqueue(neighbor);
            }
            return result;
        }

        var signatures = new SortedDictionary<string, int>(StringComparer.Ordinal);
        var centers = new HashSet<StrategicCellId>();
        int literalRims = 0, disconnectedShared = 0, ambiguousCenters = 0;
        int anchorNotMedian = 0, selectedMedianKindMismatch = 0, selectedMedianNotAnchor = 0;
        foreach (var parent in map.CoarseTopology.Cells)
        {
            var board = boards[parent.Id];
            var candidates = board.Select(id =>
            {
                var distances = Distances(id, board);
                Assert.Equal(board.Count, distances.Count);
                return (Id: id, Score: distances.Values.Sum(), Distances: distances);
            }).OrderBy(c => c.Score).ThenBy(c => c.Id.Value).ToArray();
            var median = candidates[0];
            if (candidates.Count(c => c.Score == median.Score) > 1) ambiguousCenters++;
            var anchor = anchors[parent.Id];
            Assert.Contains(anchor, board);
            var center = candidates.Single(c => c.Id == anchor);
            if (center.Score != median.Score) anchorNotMedian++;
            if (median.Id != anchor) selectedMedianNotAnchor++;
            if (fine[median.Id].Kind != parent.Kind) selectedMedianKindMismatch++;
            Assert.True(centers.Add(anchor));
            Assert.Equal(parent.Id, Assert.Single(incidence[anchor].IncidentCoarseCellIds));
            Assert.Equal(parent.Kind, fine[anchor].Kind);
            var shared = board.Where(id => incidence[id].IncidentCoarseCellIds.Count > 1).ToHashSet();
            Assert.NotEmpty(shared);
            var outer = center.Distances.Values.Max();
            if (shared.SetEquals(center.Distances.Where(kv => kv.Value == outer).Select(kv => kv.Key)))
                literalRims++;
            if (Distances(shared.OrderBy(id => id.Value).First(), shared).Count != shared.Count)
                disconnectedShared++;
            var rings = center.Distances.GroupBy(kv => kv.Value).OrderBy(g => g.Key)
                .Select(g => $"{g.Key}:{g.Count(kv => incidence[kv.Key].IncidentCoarseCellIds.Count == 1)}/{g.Count(kv => incidence[kv.Key].IncidentCoarseCellIds.Count == 2)}/{g.Count(kv => incidence[kv.Key].IncidentCoarseCellIds.Count == 3)}");
            var signature = $"{parent.Kind} rings={string.Join(",", rings)}";
            signatures[signature] = signatures.GetValueOrDefault(signature) + 1;
        }

        Assert.Equal(map.CoarseTopology.Cells.Count, signatures.Values.Sum());
        Assert.Equal(map.CoarseTopology.Cells.Count, centers.Count);
        foreach (var row in signatures)
            Console.WriteLine($"R249B G{resolution} {row.Key} boards={row.Value}");
        Console.WriteLine($"R249B G{resolution} boards={centers.Count} literal_outer_rims={literalRims} disconnected_shared_rims={disconnectedShared} ambiguous_graph_medians={ambiguousCenters} anchor_not_median={anchorNotMedian} selected_median_not_anchor={selectedMedianNotAnchor} selected_median_kind_mismatch={selectedMedianKindMismatch}");
        // Literal shared rings are an empirical question. Do not assert
        // that the nearest-anchor incidence already implements them.
    }
}
