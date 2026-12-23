namespace GlobalArena.Simulation.Foundation;

// Diagnostic observations never participate in pricing, decisions or
// canonical evidence. Synchronous thread-local scope, no global counters.
// Timing runs are separate from operation-count runs.
internal sealed class FoundationAdaptiveMoneyDiagnostics : IDisposable
{
    [ThreadStatic] private static FoundationAdaptiveMoneyDiagnostics? _current;
    internal static bool Enabled=>_current is not null;
    internal enum Operation { Add, Subtract, Compare, Divide, Import }
    private readonly long[,] _ops=new long[5,3];
    private readonly long[] _labels=new long[3];
    internal long Promotions {get;private set;}
    internal long Demotions {get;private set;}
    internal long Searches {get;private set;}
    internal long ExpandedGround {get;private set;}
    internal long ExpandedWater {get;private set;}
    internal long ExaminedArcs {get;private set;}
    internal long CachedSeaQuotes {get;private set;}
    internal static FoundationAdaptiveMoneyDiagnostics Begin()
    {
        if(_current is not null)throw new InvalidOperationException("Nested adaptive money diagnostic.");
        return _current=new();
    }
    internal static void Observe(Operation op,byte input,byte output)
    {
        if(_current is not { } s)return;
        s._ops[(int)op,Math.Max(input,output)]++;
        if(op is Operation.Add or Operation.Subtract or Operation.Divide)
        {
            if(output>input)s.Promotions++;
            if(output<input)s.Demotions++;
        }
    }
    internal static void Label(byte tier)
    {
        if(_current is { } s)s._labels[tier]++;
    }
    internal static void Search(int ground,long water,long arcs,int sea)
    {
        if(_current is not { } s)return;
        s.Searches++;s.ExpandedGround+=ground;s.ExpandedWater+=water;s.ExaminedArcs+=arcs;s.CachedSeaQuotes+=sea;
    }
    internal long Ops(Operation op,int tier)=>_ops[(int)op,tier];
    internal long Labels(int tier)=>_labels[tier];
    internal long TotalOperations(int tier)=>Enumerable.Range(0,5).Sum(i=>_ops[i,tier]);
    public void Dispose()
    {
        if(ReferenceEquals(_current,this))_current=null;
    }
}
