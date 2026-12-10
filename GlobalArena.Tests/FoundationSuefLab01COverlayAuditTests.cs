using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab01COverlayAuditTests
{
    [Theory]
    [InlineData(48)]
    [InlineData(96)]
    public void AuditConnectedBoardsAndClassifyRegionalVertexWitnesses(int fineResolution)
    {
        var physical = GoldbergStrategicTopologyGenerator.Generate(
            new GoldbergParameters(fineResolution, 0));
        foreach (int regionalResolution in new[] { 8, 12 })
        {
            var regions = GoldbergStrategicTopologyGenerator.Generate(
                new GoldbergParameters(regionalResolution, 0));
            var timer = Stopwatch.StartNew();
            var a = SuefGeometricIncidenceProbe.Audit(physical, regions);
            var s = a.Summary;
            Console.WriteLine($"LAB01C G{regionalResolution}/G{fineResolution} tiles={s.Tiles} boards={s.Regions} board_min={a.MinBoardTiles} board_max={a.MaxBoardTiles} refs={a.BoardReferences} empty={a.EmptyBoards} disconnected={a.DisconnectedBoards} vertex_interior={a.InteriorVertices} vertex_boundary={a.BoundaryVertices} vertex_unknown={a.UnclassifiedVertices} missing_interior={a.MissingTripleAtInterior} missing_boundary={a.MissingTripleAtBoundary} interior_mismatch={a.InteriorMembershipMismatch} coverage_mismatch={a.VertexCoverageMismatch} elapsed_ms={timer.ElapsedMilliseconds}");
            Assert.Equal(physical.Cells.Count, s.Tiles);
            Assert.Equal(regions.Cells.Count, s.Regions);
            Assert.Equal(0, s.Uncovered);
            Assert.Equal(0, s.Other);
            Assert.Equal(s.ExpectedEdges, s.MatchedEdges);
            Assert.Equal(0, s.UnexpectedPairs);
            Assert.Equal(0, s.UnexpectedTriples);
            Assert.Equal((long)s.Exclusive + 2L * s.Double + 3L * s.Triple,
                a.BoardReferences);
            Assert.Equal(0, a.EmptyBoards);
            Assert.Equal(0, a.DisconnectedBoards);
            Assert.Equal(regions.Vertices.Count,
                a.InteriorVertices + a.BoundaryVertices + a.UnclassifiedVertices);
            Assert.Equal(0, a.UnclassifiedVertices);
            Assert.Equal(0, a.InteriorMembershipMismatch);
            Assert.Equal(0, a.VertexCoverageMismatch);
            Assert.Equal(0, a.MissingTripleAtInterior);
            Assert.Equal(s.ExpectedVertices - s.MatchedVertices, a.MissingTripleAtBoundary);
            // A boundary witness may or may not have one triple-sharing tile.
            // The geometry, rather than a predetermined count, decides.
        }
    }
}
