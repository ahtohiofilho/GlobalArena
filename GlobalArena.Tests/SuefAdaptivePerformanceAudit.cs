using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

// Diagnostic harness only. Wall time is not a deterministic test
// assertion. Warm once; repeat same immutable opening three times.
// Timing/allocation runs exclude enabled arithmetic counters and phase
// profiling; a separate pass reads structural work and tier distribution.
internal static class SuefAdaptivePerformanceAudit
{
    internal static void Run<T>(string scenario,Func<T> run,Action<T> verify,
        Func<T,IEnumerable<FoundationLogisticsResourceQuote>> quotes)
    {
        verify(run());
        var elapsed=new long[3];var bytes=new long[3];
        var collections=new int[3];
        long heapBefore=GC.GetTotalMemory(false);
        for(int i=0;i<elapsed.Length;i++)
        {
            int g0=GC.CollectionCount(0),g1=GC.CollectionCount(1),g2=GC.CollectionCount(2);
            long allocated=GC.GetAllocatedBytesForCurrentThread(),start=Stopwatch.GetTimestamp();
            var result=run();
            elapsed[i]=(long)(Stopwatch.GetElapsedTime(start).TotalMicroseconds);
            bytes[i]=GC.GetAllocatedBytesForCurrentThread()-allocated;
            collections[0]+=GC.CollectionCount(0)-g0;
            collections[1]+=GC.CollectionCount(1)-g1;
            collections[2]+=GC.CollectionCount(2)-g2;
            verify(result);
        }
        long heapAfter=GC.GetTotalMemory(false);
        Array.Sort(elapsed);Array.Sort(bytes);
        Console.WriteLine($"GA_ADAPTIVE_TIMING scenario={scenario} samples=3 warmup=1 min_us={elapsed[0]} median_us={elapsed[1]} max_us={elapsed[2]} median_thread_alloc_bytes={bytes[1]} gc0={collections[0]} gc1={collections[1]} gc2={collections[2]} process_heap_delta_bytes={heapAfter-heapBefore} money_struct_bytes={Unsafe.SizeOf<FoundationWideMoney>()} ulong_bytes={sizeof(ulong)} runtime={RuntimeInformation.FrameworkDescription.Replace(' ','_')} arch={RuntimeInformation.ProcessArchitecture}");
        using var arithmetic=FoundationAdaptiveMoneyDiagnostics.Begin();
        using var phases=FoundationTurnProfiler.Begin(true)!;
        var diagnostic=run();
        var phaseRows=phases.Read();
        arithmetic.Dispose();phases.Dispose();
        verify(diagnostic);
        var q=quotes(diagnostic).SelectMany(row=>new[]{row.ForwardExactRate,row.ReverseExactRate}).ToArray();
        string tiers(Func<int,long> read)=>string.Join(",",Enumerable.Range(0,3).Select(read));
        Console.WriteLine($"GA_ADAPTIVE_WORK scenario={scenario} operation_tiers={tiers(arithmetic.TotalOperations)} label_tiers={tiers(arithmetic.Labels)} quote_tiers={tiers(t=>q.LongCount(v=>v.Tier==t))} promotions={arithmetic.Promotions} demotions={arithmetic.Demotions} searches={arithmetic.Searches} ground_expanded={arithmetic.ExpandedGround} water_expanded={arithmetic.ExpandedWater} arcs={arithmetic.ExaminedArcs} cached_sea={arithmetic.CachedSeaQuotes}");
        foreach(var op in Enum.GetValues<FoundationAdaptiveMoneyDiagnostics.Operation>())
            Console.WriteLine($"GA_ADAPTIVE_OPERATION scenario={scenario} operation={op} tiers={tiers(t=>arithmetic.Ops(op,t))}");
        foreach(var phase in phaseRows)
            Console.WriteLine($"GA_ADAPTIVE_PHASE scenario={scenario} phase={phase.Phase} calls={phase.Calls} inclusive_us={phase.ElapsedMicroseconds} thread_alloc_bytes={phase.AllocatedBytes}");
    }
}
