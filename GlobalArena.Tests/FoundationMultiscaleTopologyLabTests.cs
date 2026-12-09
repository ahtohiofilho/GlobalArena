using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

/// <summary>Geometry-only laboratory. No economy, military state or
/// additional canonical hierarchy is deployed.</summary>
public sealed class FoundationMultiscaleTopologyLabTests
{
    [Theory]
    [InlineData(6, 362, 12962, 11162, 1080, 720)]
    [InlineData(12, 1442, 51842, 44642, 4320, 2880)]
    public void ScaleSixCandidateHasConnectedUniquePhysicalBoards(
        int strategicResolution, int strategicCount, int militaryCount,
        int interiorCount, int edgeCount, int vertexCount)
    {
        var timer = Stopwatch.StartNew();
        var refinement = new GoldbergScaledRefinement(
            new GoldbergParameters(strategicResolution, 0),
            new GoldbergParameters(strategicResolution * 6, 0));
        var map = PhysicalTacticalIncidenceMapper.Materialize(refinement);
        var materializationMs = timer.ElapsedMilliseconds;
        Assert.Equal(strategicCount, map.CoarseTopology.Cells.Count);
        Assert.Equal(militaryCount, map.FineTopology.Cells.Count);
        Assert.Equal(militaryCount, map.TileIncidences.Count);
        Assert.Equal(interiorCount, map.TileIncidences.Count(x => x.IncidentCoarseCellIds.Count == 1));
        Assert.Equal(edgeCount, map.TileIncidences.Count(x => x.IncidentCoarseCellIds.Count == 2));
        Assert.Equal(vertexCount, map.TileIncidences.Count(x => x.IncidentCoarseCellIds.Count == 3));
        Assert.Equal(12, map.FineTopology.Cells.Count(x => x.Kind == StrategicCellKind.Pentagon));
        Assert.Equal(12, map.CoarseTopology.Cells.Count(x => x.Kind == StrategicCellKind.Pentagon));

        // Build local board membership in one pass over canonical incidence.
        // A shared tile is referenced by multiple boards, never copied.
        var boards = map.CoarseTopology.Cells.ToDictionary(c => c.Id,
            _ => new HashSet<StrategicCellId>());
        var ids = new HashSet<PhysicalTacticalTileId>();
        foreach (var row in map.TileIncidences)
        {
            Assert.True(ids.Add(row.PhysicalTacticalTileId));
            foreach (var owner in row.IncidentCoarseCellIds)
                Assert.True(boards[owner].Add(row.PhysicalTacticalTileId.FineStrategicCellId));
        }
        Assert.Equal(militaryCount, ids.Count);
        Assert.Equal(interiorCount + 2 * edgeCount + 3 * vertexCount, boards.Values.Sum(b => b.Count));
        var fine = map.FineTopology.Cells.ToDictionary(c => c.Id);
        foreach (var parent in map.CoarseTopology.Cells)
        {
            var board = boards[parent.Id];
            Assert.NotEmpty(board);
            // Traversal is restricted to the board including its shared rim.
            var first = board.First();
            var seen = new HashSet<StrategicCellId> { first };
            var queue = new Queue<StrategicCellId>();
            queue.Enqueue(first);
            while (queue.Count > 0)
                foreach (var neighbor in fine[queue.Dequeue()].AdjacentCellIds)
                    if (board.Contains(neighbor) && seen.Add(neighbor))
                        queue.Enqueue(neighbor);
            Assert.Equal(board.Count, seen.Count);
            Assert.Equal(parent.Kind == StrategicCellKind.Pentagon ? 1 : 0,
                board.Count(id => fine[id].Kind == StrategicCellKind.Pentagon));
        }
        foreach (var edge in map.CoarseTopology.Edges)
        {
            var a = boards[edge.IncidentCellIds[0]];
            var b = boards[edge.IncidentCellIds[1]];
            // One edge-shared tile and two triple-junction tiles.
            Assert.Equal(3, a.Count(b.Contains));
        }
        Console.WriteLine($"R249A topology G{strategicResolution} G{strategicResolution * 6} strategic={strategicCount} physical={militaryCount} interior={interiorCount} edge_shared={edgeCount} vertex_shared={vertexCount} board_min={boards.Values.Min(b => b.Count)} board_max={boards.Values.Max(b => b.Count)} materialization_ms={materializationMs} total_ms={timer.ElapsedMilliseconds}");
    }
}
