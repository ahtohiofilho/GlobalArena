using System.Diagnostics;
using GlobalArena.World;

namespace GlobalArena.Tests;

public sealed class FoundationSuefLab01BGeometricIncidenceTests
{
    [Theory]
    [InlineData(48,8)]
    [InlineData(96,12)]
    public void IndexedBoardsPreserveAllCanonicalMemberships(int fineResolution,int regionalResolution)
    {
        var physical=GoldbergStrategicTopologyGenerator.Generate(new(fineResolution,0));
        var regions=GoldbergStrategicTopologyGenerator.Generate(new(regionalResolution,0));
        var selected=regions.Cells.Select(c=>c.Id).ToArray();
        IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> Read(bool indexed,
            IReadOnlyList<StrategicCellId> ids)=>SuefGeometricIncidenceProbe.BoardTilesForAudit(physical,regions,ids,indexed);
        var expected=Read(false,selected);
        void Equivalent(IReadOnlyDictionary<StrategicCellId,IReadOnlyList<StrategicCellId>> actual,
            IReadOnlyList<StrategicCellId> ids)
        {
            Assert.Equal(ids.Distinct().OrderBy(id=>id.Value).ToArray(),actual.Keys.ToArray());
            foreach(var id in actual.Keys)Assert.Equal(expected[id].ToArray(),actual[id].ToArray());
        }
        Equivalent(Read(true,selected),selected);
        Equivalent(SuefGeometricIncidenceProbe.BoardTiles(physical,regions,selected),selected);
        // Arbitrary selection order, repeated IDs, both scan and index
        // policies, empty selection and invalid IDs retain the contract.
        var small=new[]{selected[^1],selected[0],selected[^1]};
        var partial=selected.Where((_,i)=>i%7==0).Reverse().Concat(small).ToArray();
        Equivalent(Read(true,small),small);
        Equivalent(Read(true,partial),partial);
        Equivalent(Read(true,Array.Empty<StrategicCellId>()),Array.Empty<StrategicCellId>());
        foreach(bool indexed in new[]{false,true})
        {
            Assert.Throws<ArgumentOutOfRangeException>(()=>Read(indexed,new[]{default(StrategicCellId)}));
            Assert.Throws<ArgumentOutOfRangeException>(()=>Read(indexed,selected.Append(new StrategicCellId((ulong)selected.Length+1)).ToArray()));
        }
        var times=new[]{new List<long>(),new List<long>()};
        var bytes=new[]{new List<long>(),new List<long>()};
        for(int i=0;i<3;i++)
        foreach(int mode in i%2==0?new[]{0,1}:new[]{1,0})
        {
            long startBytes=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var actual=Read(mode==1,selected);
            long elapsed=(long)Stopwatch.GetElapsedTime(start).TotalMicroseconds;
            long allocated=GC.GetAllocatedBytesForCurrentThread()-startBytes;
            Equivalent(actual,selected);
            times[mode].Add(elapsed);bytes[mode].Add(allocated);
        }
        long Median(List<long> rows)=>rows.OrderBy(v=>v).ElementAt(1);
        Console.WriteLine($"GA_STARTUP_BOARDS_TOTAL fine={fineResolution} regions={regionalResolution} tiles={physical.Cells.Count} boards={expected.Count} references={expected.Values.Sum(v=>(long)v.Count)} reference_median_us={Median(times[0])} indexed_median_us={Median(times[1])} reference_median_alloc={Median(bytes[0])} indexed_median_alloc={Median(bytes[1])} parity=true");
    }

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
