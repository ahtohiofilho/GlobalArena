using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab01BGeometricIncidenceTests
{
    [Theory]
    [InlineData(48)]
    [InlineData(96)]
    public void ObserveActualPolygonOverlapWithoutChangingPhysicalGraph(int fineResolution)
    {
        var physical = GoldbergStrategicTopologyGenerator.Generate(
            new GoldbergParameters(fineResolution, 0));
        foreach (int regionalResolution in new[] { 8, 12 })
        {
            var regions = GoldbergStrategicTopologyGenerator.Generate(
                new GoldbergParameters(regionalResolution, 0));
            var timer = Stopwatch.StartNew();
            var result = SuefGeometricIncidenceProbe.Compare(physical, regions);
            Assert.Equal(physical.Cells.Count, result.Tiles);
            Assert.Equal(regions.Cells.Count, result.Regions);
            Assert.Equal(result.Tiles, result.Exclusive + result.Double +
                result.Triple + result.Uncovered + result.Other);
            Assert.Equal(0, result.Uncovered);
            // No requirement for a particular sharing signature: this is
            // evidence for the geometry decision, not a new canonical rule.
            Console.WriteLine($"LAB01B G{regionalResolution}/G{fineResolution} tiles={result.Tiles} exclusive={result.Exclusive} double={result.Double} triple={result.Triple} uncovered={result.Uncovered} other={result.Other} pairs={result.MatchedEdges}/{result.ExpectedEdges} vertices={result.MatchedVertices}/{result.ExpectedVertices} unexpected_pairs={result.UnexpectedPairs} unexpected_triples={result.UnexpectedTriples} candidate_pairs={result.CandidatePairs} elapsed_ms={timer.ElapsedMilliseconds}");
        }
    }
}
