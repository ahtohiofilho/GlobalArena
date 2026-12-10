using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

/// <summary>
/// LAB-01, research only: compare the actual fine graph returned by the
/// candidate incidence audit to an independently generated physical graph.
/// Does not authorize a new scale or select regional membership rules.
/// </summary>
public sealed class FoundationSuefLab01TopologyTests
{
    [Theory]
    [InlineData(48, 23042)]
    [InlineData(96, 92162)]
    public void RegionalAggregationDoesNotChangePhysicalGraph(
        int fineResolution, int expectedTiles)
    {
        var fineParameters = new GoldbergParameters(fineResolution, 0);
        var timer = Stopwatch.StartNew();
        var physical = GoldbergStrategicTopologyGenerator.Generate(fineParameters);
        var generationMs = timer.ElapsedMilliseconds;
        Assert.Equal(expectedTiles, physical.Cells.Count);
        Assert.Equal(12, physical.Cells.Count(c => c.Kind == StrategicCellKind.Pentagon));
        Assert.Equal(2, physical.Cells.Count - physical.Edges.Count + physical.Vertices.Count);

        foreach (int regionalResolution in new[] { 8, 12 })
        {
            var refinement = new GoldbergScaledRefinement(
                new GoldbergParameters(regionalResolution, 0), fineParameters);
            timer.Restart();
            var (candidate, diagnostic) = PhysicalTacticalIncidenceMapper
                .DiagnoseCandidateWithFineTopology(refinement);
            var auditMs = timer.ElapsedMilliseconds;
            Assert.Equal(fineParameters, candidate.Parameters);
            Assert.Equal(expectedTiles, candidate.Cells.Count);
            Assert.Equal(expectedTiles, diagnostic.CoveredTiles);
            Assert.Equal(expectedTiles, diagnostic.FineCells);
            Assert.Equal((int)refinement.CoarseParameters.StrategicCellCount,
                diagnostic.CoarseCells);
            Assert.Equal(physical.Edges.Count, candidate.Edges.Count);
            Assert.Equal(physical.Vertices.Count, candidate.Vertices.Count);
            for (int i = 0; i < expectedTiles; i++)
            {
                var a = physical.Cells[i];
                var b = candidate.Cells[i];
                Assert.Equal(new PhysicalTacticalTileId(fineParameters, a.Id),
                    new PhysicalTacticalTileId(candidate.Parameters, b.Id));
                Assert.Equal(a.Kind, b.Kind);
                Assert.True(a.AdjacentCellIds.SequenceEqual(b.AdjacentCellIds));
                Assert.True(a.IncidentEdgeIds.SequenceEqual(b.IncidentEdgeIds));
                Assert.True(a.IncidentVertexIds.SequenceEqual(b.IncidentVertexIds));
            }
            for (int i = 0; i < physical.Edges.Count; i++)
            {
                Assert.Equal(physical.Edges[i].Id, candidate.Edges[i].Id);
                Assert.True(physical.Edges[i].IncidentCellIds
                    .SequenceEqual(candidate.Edges[i].IncidentCellIds));
            }

            // Incidence shape is measured, not imposed. Different regional
            // resolutions need not have equal membership statistics.
            Console.WriteLine($"LAB01 G{regionalResolution}/G{fineResolution} tiles={expectedTiles} physical_generation_ms={generationMs} candidate_audit_ms={auditMs} interior={diagnostic.InteriorTiles} edge_shared={diagnostic.EdgeSharedTiles} vertex_shared={diagnostic.VertexSharedTiles} unsupported={diagnostic.UnsupportedOwnerCountTiles} edge_signatures={diagnostic.MatchedCoarseEdgeSignatures}/{diagnostic.ExpectedCoarseEdges} vertex_signatures={diagnostic.MatchedCoarseVertexSignatures}/{diagnostic.ExpectedCoarseVertices}");
        }
    }
}
