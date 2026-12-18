using Godot;
using System.Diagnostics;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private enum PerfPhase { FrameGap, Input, Hit, Projection, ProjectionBuild, Inset, InsetBuild, MapDraw, MapSubmit, Relief, ReliefBuild, MeshUpload, ReliefAssets, BatchBuild, Count }
    private readonly PerfProbe _perf=new();

    // Main-thread wall-clock spans. Nested spans overlap; do not sum them.
    // No GPU timer, no per-frame logs or allocations, no gameplay changes.
    private sealed class PerfProbe
    {
        private readonly long[] _calls=new long[(int)PerfPhase.Count];
        private readonly long[] _total=new long[(int)PerfPhase.Count];
        private readonly long[] _max=new long[(int)PerfPhase.Count];
        private long _start,_lastFrame,_frames,_slow33,_slow100;
        private string _mode="";
        internal bool Active {get;private set;}
        internal long Calls(PerfPhase p)=>_calls[(int)p];
        private static double Ms(long ticks)=>ticks*1000.0/Stopwatch.Frequency;

        internal readonly struct Scope : IDisposable
        {
            private readonly PerfProbe? _owner;
            private readonly PerfPhase _phase;
            private readonly long _stamp;
            internal Scope(PerfProbe owner,PerfPhase phase)
            { _owner=owner;_phase=phase;_stamp=Stopwatch.GetTimestamp(); }
            public void Dispose()
            { if(_owner is not null)_owner.Record(_phase,Stopwatch.GetTimestamp()-_stamp); }
        }
        internal Scope Measure(PerfPhase p)=>Active?new Scope(this,p):default;
        private void Record(PerfPhase p,long ticks)
        {
            if(!Active)return;
            int i=(int)p;
            _calls[i]++;_total[i]+=ticks;_max[i]=Math.Max(_max[i],ticks);
        }
        internal void Start(string mode)
        {
            Array.Clear(_calls);Array.Clear(_total);Array.Clear(_max);
            _mode=mode;_frames=_slow33=_slow100=_lastFrame=0;
            _start=Stopwatch.GetTimestamp();Active=true;
            GD.Print("GA_PERF_BEGIN "+mode);
        }
        internal void Frame()
        {
            if(!Active)return;
            long now=Stopwatch.GetTimestamp();
            _frames++;
            if(_lastFrame!=0)
            {
                long ticks=now-_lastFrame;Record(PerfPhase.FrameGap,ticks);
                double ms=Ms(ticks);
                if(ms>33.333)_slow33++;
                if(ms>100)_slow100++;
            }
            _lastFrame=now;
        }
        internal void Stop(string endMode)
        {
            if(!Active)return;
            double elapsed=Ms(Stopwatch.GetTimestamp()-_start);
            Active=false;
            GD.Print(FormattableString.Invariant($"GA_PERF_SUMMARY start={_mode} end={endMode} wall_ms={elapsed:F1} process_frames={_frames} fps={_frames*1000.0/Math.Max(1,elapsed):F2} gaps_gt33ms={_slow33} gaps_gt100ms={_slow100}"));
            for(int i=0;i<(int)PerfPhase.Count;i++)
            {
                if(_calls[i]==0)continue;
                GD.Print(FormattableString.Invariant($"GA_PERF_PHASE phase={(PerfPhase)i} calls={_calls[i]} total_ms={Ms(_total[i]):F2} mean_ms={Ms(_total[i])/_calls[i]:F2} max_ms={Ms(_max[i]):F2}"));
            }
            GD.Print("GA_PERF_END");
        }
    }

    private string PerfMode()=> $"{(_geographyReview?"full":"normal")}/{(_atlas?"strategic":ReliefActive?"relief":"flat")}/z{(_atlas?_atlasZoom:_tacticalZoom):F2}/turn{_state.Turn}/tiles{DisplayMap.Tiles.Count}";

    private void TogglePerformanceProbe()
    {
        if(!MilitaryPreview||_map is null||_state is null)return;
        if(_perf.Active)
        {
            _perf.Stop(PerfMode());_status.Text="PERF: sample written to Godot log (GA_PERF).";
        }
        else
        {
            _perf.Start(PerfMode());_status.Text="PERF: recording; F9 stops and writes summary. Keep view mode unchanged.";
        }
    }

    public override void _Process(double delta)
    {
        if(_perf.Active)_perf.Frame();
    }
}
