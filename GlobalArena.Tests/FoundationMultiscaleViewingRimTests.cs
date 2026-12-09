using GlobalArena.World;

namespace GlobalArena.Tests;

/// <summary>Compare overlapping viewing footprints, never economic ownership.</summary>
public sealed class FoundationMultiscaleViewingRimTests
{
    [Theory]
    [InlineData(6)]
    [InlineData(12)]
    public void CompareCompleteGraphRingsWithoutChangingPhysicalIncidence(int resolution)
    {
        var map = PhysicalTacticalIncidenceMapper.Materialize(new GoldbergScaledRefinement(
            new GoldbergParameters(resolution, 0), new GoldbergParameters(resolution * 6, 0)));
        var anchors = PhysicalTacticalIncidenceMapper.DiagnoseCanonicalAnchors(map.Refinement);
        var fine = map.FineTopology.Cells.ToDictionary(c => c.Id);
        var coarse = map.CoarseTopology.Cells.ToDictionary(c => c.Id);
        var canonical = map.TileIncidences.ToDictionary(r => r.PhysicalTacticalTileId.FineStrategicCellId);
        Dictionary<StrategicCellId, int> Distances(StrategicCellId start, int limit,
            HashSet<StrategicCellId>? allowed = null)
        {
            var result = new Dictionary<StrategicCellId, int> { [start] = 0 };
            var queue = new Queue<StrategicCellId>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var current = queue.Dequeue();
                if (result[current] == limit) continue;
                foreach (var next in fine[current].AdjacentCellIds)
                    if ((allowed is null || allowed.Contains(next)) &&
                        result.TryAdd(next, result[current] + 1))
                        queue.Enqueue(next);
            }
            return result;
        }

        // The nearest-anchor map remains the sole canonical incidence.
        // These are transient read-only view footprints over its physical IDs.
        var distances = anchors.ToDictionary(kv => kv.Key, kv => Distances(kv.Value, 5));
        foreach (int radius in new[] { 3, 4, 5 })
        {
            var boards = distances.ToDictionary(kv => kv.Key,
                kv => kv.Value.Where(p => p.Value <= radius).Select(p => p.Key).ToHashSet());
            var memberships = fine.Keys.ToDictionary(id => id, _ => new List<StrategicCellId>());
            foreach (var board in boards.OrderBy(kv => kv.Key.Value))
                foreach (var tile in board.Value)
                    memberships[tile].Add(board.Key);
            int uncovered = memberships.Values.Count(x => x.Count == 0);
            int sharedPositions = memberships.Values.Count(x => x.Count > 1);
            int maxMembership = memberships.Values.Max(x => x.Count);
            int extraRefs = boards.Values.Sum(b => b.Count) - (fine.Count - uncovered);
            int completeRims = 0, literalRims = 0, disconnectedShared = 0;
            int innerShared = 0, outerUnshared = 0, canonicalOmitted = 0;
            int nonAdjacentPairContacts = 0, missingEdgeContacts = 0;
            foreach (var parent in coarse.Values)
            {
                var board = boards[parent.Id];
                var anchor = anchors[parent.Id];
                Assert.Contains(anchor, board);
                Assert.Equal(parent.Kind, fine[anchor].Kind);
                Assert.Single(memberships[anchor]);
                Assert.Equal(board.Count, Distances(anchor, radius, board).Count);
                var shared = board.Where(id => memberships[id].Count > 1).ToHashSet();
                var rim = board.Where(id => distances[parent.Id][id] == radius).ToHashSet();
                if (rim.IsSubsetOf(shared)) completeRims++;
                if (rim.SetEquals(shared)) literalRims++;
                if (shared.Count == 0 ||
                    Distances(shared.OrderBy(id => id.Value).First(), int.MaxValue, shared).Count != shared.Count)
                    disconnectedShared++;
                innerShared += shared.Count(id => !rim.Contains(id));
                outerUnshared += rim.Count(id => !shared.Contains(id));
            }
            foreach (var pair in memberships)
            {
                var parents = pair.Value;
                canonicalOmitted += canonical[pair.Key].IncidentCoarseCellIds.Count(id => !parents.Contains(id));
                for (int i = 0; i < parents.Count; i++)
                    for (int j = i + 1; j < parents.Count; j++)
                        if (!coarse[parents[i]].AdjacentCellIds.Contains(parents[j]))
                            nonAdjacentPairContacts++;
            }
            foreach (var edge in map.CoarseTopology.Edges)
                if (!boards[edge.IncidentCellIds[0]].Overlaps(boards[edge.IncidentCellIds[1]]))
                    missingEdgeContacts++;
            Assert.Equal(fine.Count, memberships.Count);
            Assert.Equal(map.CoarseTopology.Cells.Count, boards.Count);
            Assert.Equal(boards.Values.Sum(b => b.Count), memberships.Values.Sum(m => m.Count));
            // Results are measured, not predetermined acceptance thresholds.
            Console.WriteLine($"R249C G{resolution} radius={radius} boards={boards.Count} board_min={boards.Values.Min(b => b.Count)} board_max={boards.Values.Max(b => b.Count)} uncovered={uncovered} shared_positions={sharedPositions} extra_refs={extraRefs} max_membership={maxMembership} complete_rims={completeRims} literal_rims={literalRims} disconnected_shared={disconnectedShared} inner_shared_refs={innerShared} outer_unshared_refs={outerUnshared} canonical_omitted_refs={canonicalOmitted} nonadjacent_pair_contacts={nonAdjacentPairContacts} missing_edge_contacts={missingEdgeContacts}");
        }
        // A view may overlap, but the canonical incidence was never replaced.
        Assert.Equal(fine.Count, map.TileIncidences.Count);
        Assert.All(map.TileIncidences, row => Assert.Same(row,
            canonical[row.PhysicalTacticalTileId.FineStrategicCellId]));
    }
}
