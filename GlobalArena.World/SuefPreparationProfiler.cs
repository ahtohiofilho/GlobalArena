using System.Diagnostics;

namespace GlobalArena.World;

/// <summary>Diagnostic-only preparation measurements across World and
/// Simulation. No measurement enters geometry, economy or a digest.
/// Inclusive phases may nest; only disjoint siblings can be summed.</summary>
public static class SuefPreparationProfiler
{
    [ThreadStatic] private static Session? _active;
    public readonly record struct Sample(string Phase,long Calls,long Microseconds,long ThreadAllocatedBytes);
    public static Session Begin()
    {
        if(_active is not null)throw new InvalidOperationException("Nested preparation profiler.");
        return _active=new Session();
    }
    public static Scope Measure(string phase)=>_active is { } active?new Scope(active,phase):default;
    public sealed class Session : IDisposable
    {
        private readonly Dictionary<string,(long Calls,long Ticks,long Bytes)> _rows=new(StringComparer.Ordinal);
        internal void Add(string phase,long ticks,long bytes)
        {
            var old=_rows.GetValueOrDefault(phase);
            _rows[phase]=(old.Calls+1,old.Ticks+ticks,old.Bytes+bytes);
        }
        public IReadOnlyList<Sample> Read()=>_rows.OrderBy(p=>p.Key,StringComparer.Ordinal).Select(p=>
            new Sample(p.Key,p.Value.Calls,(long)(p.Value.Ticks*(1_000_000d/Stopwatch.Frequency)),p.Value.Bytes)).ToArray();
        public void Dispose(){if(ReferenceEquals(_active,this))_active=null;}
    }
    public readonly struct Scope : IDisposable
    {
        private readonly Session? _session;
        private readonly string? _phase;
        private readonly long _start,_bytes;
        internal Scope(Session session,string phase)
        {
            _session=session;_phase=phase;_bytes=GC.GetAllocatedBytesForCurrentThread();_start=Stopwatch.GetTimestamp();
        }
        public void Dispose()
        {
            if(_session is null)return;
            long elapsed=Stopwatch.GetTimestamp()-_start,bytes=GC.GetAllocatedBytesForCurrentThread()-_bytes;
            _session.Add(_phase!,elapsed,bytes);
        }
    }
}
