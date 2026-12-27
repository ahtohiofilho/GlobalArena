using Godot;
using System.Diagnostics;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private enum PerfPhase { FrameGap, Input, Hit, Projection, ProjectionBuild, MapDraw, MapSubmit, Relief, ReliefReuse, ReliefBuild, MeshUpload, ReliefAssets, BatchBuild, ReliefPrepare, ReliefSourceIndex, ReliefScope, ReliefTerrain, ReliefWalls, ReliefRivers, ReliefResident, StrategicSummary, StrategicProjection, Count }
    private readonly PerfProbe _perf=new();

    // Main-thread wall-clock spans. Nested spans overlap; do not sum them.
    // No GPU timer, no per-frame logs or allocations, no gameplay changes.
    private sealed class PerfProbe
    {
        private readonly long[] _calls=new long[(int)PerfPhase.Count];
        private readonly long[] _total=new long[(int)PerfPhase.Count];
        private readonly long[] _max=new long[(int)PerfPhase.Count];
        private readonly long[] _allocated=new long[(int)PerfPhase.Count];
        private readonly long[] _maxAllocated=new long[(int)PerfPhase.Count];
        private readonly long[] _gcSpans=new long[(int)PerfPhase.Count];
        private readonly long[] _modeFrames=new long[4]; // strategic, flat, ortho, perspective
        private readonly long[] _startGc=new long[3];
        private long _startBytes,_lastBytes,_lastGc,_slowGc,_slow100Gc;
        private TimeSpan _startGcPause;
        private long _start,_lastFrame,_frames,_slow33,_slow100;
        private static long GcCollections()=> (long)GC.CollectionCount(0)+GC.CollectionCount(1)+GC.CollectionCount(2);
        private string _mode="";
        private long _submissions,_tilesTotal,_facesTotal,_treesTotal;
        private int _tilesMax,_facesMax,_treesMax;
        internal bool Active {get;private set;}
        internal long Calls(PerfPhase p)=>_calls[(int)p];
        private static double Ms(long ticks)=>ticks*1000.0/Stopwatch.Frequency;

        internal readonly struct Scope : IDisposable
        {
            private readonly PerfProbe? _owner;
            private readonly PerfPhase _phase;
            private readonly long _stamp,_bytes,_gc;
            internal Scope(PerfProbe owner,PerfPhase phase)
            {
                _owner=owner;_phase=phase;
                _bytes=GC.GetAllocatedBytesForCurrentThread();_gc=GcCollections();
                _stamp=Stopwatch.GetTimestamp();
            }
            public void Dispose()
            {
                if(_owner is not null)_owner.Record(_phase,Stopwatch.GetTimestamp()-_stamp,
                    GC.GetAllocatedBytesForCurrentThread()-_bytes,GcCollections()!=_gc);
            }
        }
        internal Scope Measure(PerfPhase p)=>Active?new Scope(this,p):default;
        private void Record(PerfPhase p,long ticks,long bytes,bool gc)
        {
            if(!Active)return;
            int i=(int)p;
            _calls[i]++;_total[i]+=ticks;_max[i]=Math.Max(_max[i],ticks);
            _allocated[i]+=bytes;_maxAllocated[i]=Math.Max(_maxAllocated[i],bytes);
            if(gc)_gcSpans[i]++;
        }
        internal void Start(string mode)
        {
            Array.Clear(_calls);Array.Clear(_total);Array.Clear(_max);
            Array.Clear(_allocated);Array.Clear(_maxAllocated);Array.Clear(_gcSpans);Array.Clear(_modeFrames);
            _startBytes=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<3;i++)_startGc[i]=GC.CollectionCount(i);
            _startGcPause=GC.GetTotalPauseDuration();
            _lastBytes=_startBytes;_lastGc=GcCollections();_slowGc=_slow100Gc=0;
            _mode=mode;_frames=_slow33=_slow100=_lastFrame=0;
            _submissions=_tilesTotal=_facesTotal=_treesTotal=0;
            _tilesMax=_facesMax=_treesMax=0;
            _start=Stopwatch.GetTimestamp();Active=true;
            GD.Print("GA_PERF_BEGIN "+mode);
        }
        // Submitted terrain and vegetation workload, not GPU visibility counters.
        internal void ReliefSubmission(int tiles,int faces,int trees)
        {
            if(!Active)return;
            _submissions++;_tilesTotal+=tiles;_facesTotal+=faces;_treesTotal+=trees;
            _tilesMax=Math.Max(_tilesMax,tiles);_facesMax=Math.Max(_facesMax,faces);_treesMax=Math.Max(_treesMax,trees);
        }
        internal void Frame(int mode)
        {
            if(!Active)return;
            long now=Stopwatch.GetTimestamp(),bytes=GC.GetAllocatedBytesForCurrentThread(),gc=GcCollections();
            _frames++;_modeFrames[mode]++;
            if(_lastFrame!=0)
            {
                bool collected=gc!=_lastGc;
                long ticks=now-_lastFrame;Record(PerfPhase.FrameGap,ticks,bytes-_lastBytes,collected);
                double ms=Ms(ticks);
                if(ms>33.333){_slow33++;if(collected)_slowGc++;}
                if(ms>100){_slow100++;if(collected)_slow100Gc++;}
            }
            _lastFrame=now;_lastBytes=bytes;_lastGc=gc;
        }
        internal void Stop(string endMode)
        {
            if(!Active)return;
            double elapsed=Ms(Stopwatch.GetTimestamp()-_start);
            long bytes=GC.GetAllocatedBytesForCurrentThread()-_startBytes;
            double pause=(GC.GetTotalPauseDuration()-_startGcPause).TotalMilliseconds;
            long gen0=GC.CollectionCount(0)-_startGc[0],gen1=GC.CollectionCount(1)-_startGc[1],gen2=GC.CollectionCount(2)-_startGc[2];
            Active=false;
            GD.Print(FormattableString.Invariant($"GA_PERF_SUMMARY start={_mode} end={endMode} wall_ms={elapsed:F1} process_frames={_frames} fps={_frames*1000.0/Math.Max(1,elapsed):F2} gaps_gt33ms={_slow33} gaps_gt100ms={_slow100}"));
            GD.Print(FormattableString.Invariant($"GA_PERF_GC main_thread_alloc_bytes={bytes} gen0={gen0} gen1={gen1} gen2={gen2} process_gc_pause_ms={pause:F2} gaps_gt33_with_gc={_slowGc} gaps_gt100_with_gc={_slow100Gc}"));
            GD.Print($"GA_PERF_MODES strategic_frames={_modeFrames[0]} flat_frames={_modeFrames[1]} ortho_frames={_modeFrames[2]} perspective_frames={_modeFrames[3]}");
            for(int i=0;i<(int)PerfPhase.Count;i++)
            {
                if(_calls[i]==0)continue;
                GD.Print(FormattableString.Invariant($"GA_PERF_PHASE phase={(PerfPhase)i} calls={_calls[i]} total_ms={Ms(_total[i]):F2} mean_ms={Ms(_total[i])/_calls[i]:F2} max_ms={Ms(_max[i]):F2} alloc_bytes={_allocated[i]} alloc_mean_bytes={(double)_allocated[i]/_calls[i]:F0} alloc_max_bytes={_maxAllocated[i]} spans_with_gc={_gcSpans[i]}"));
            }
            if(_submissions>0)
                GD.Print(FormattableString.Invariant($"GA_PERF_RELIEF submissions={_submissions} tiles_mean={(double)_tilesTotal/_submissions:F2} tiles_max={_tilesMax} terrain_faces_mean={(double)_facesTotal/_submissions:F2} terrain_faces_max={_facesMax} tree_instances_mean={(double)_treesTotal/_submissions:F2} tree_instances_max={_treesMax}"));
            GD.Print("GA_PERF_END");
        }
    }

    private string PerfMode()=> $"{(_geographyReview?"full":"normal")}/{(_atlas?"strategic":ReliefActive?(_playerRelief?.Perspective==true?"perspective":"orthographic"):"flat")}/z{(_atlas?_atlasZoom:_tacticalZoom):F2}/turn{_state.Turn}/{(IndependentStrategic?$"provinces{DisplayMap.Regions.Count}":$"tiles{DisplayMap.Tiles.Count}")}";

    private void TogglePerformanceProbe()
    {
        if((!MilitaryPreview&&!RecomposedCivilianPreview)||_map is null||_state is null)return;
        if(_perf.Active)
        {
            if(_playerRelief is { } cache)
            {
                GD.Print("GA_PERF_SECTOR phase=end "+cache.SectorCacheTelemetry);
                GD.Print("GA_PERF_GPU_SECTOR phase=end "+cache.FlatGpuTelemetry);
                GD.Print("GA_PERF_OCEAN phase=end "+cache.OpaqueOceanTelemetry);
            }
            _perf.Stop(PerfMode());_status.Text="PERF: sample written to Godot log (GA_PERF).";
        }
        else
        {
            _perf.Start(PerfMode());
            if(_playerRelief is { } cache)
            {
                GD.Print("GA_PERF_SECTOR phase=start "+cache.SectorCacheTelemetry);
                GD.Print("GA_PERF_GPU_SECTOR phase=start "+cache.FlatGpuTelemetry);
                GD.Print("GA_PERF_OCEAN phase=start "+cache.OpaqueOceanTelemetry);
            }
            string Env(string key)=>System.Environment.GetEnvironmentVariable(key)??"unset";
            GD.Print($"GA_PERF_CONTEXT seed={Env("GA_SUEF_MILITARY_SEED")} profile={Env("GA_SUEF_RELIEF_PROFILE")} model={Env("GA_SUEF_MORPHOLOGY_MODEL")} civs={Env("GA_SUEF_MANUAL_CIVS")} founder_style={Env("GA_SUEF_FOUNDER_STYLE")} physical={DisplayMap.Physical.M} regional={DisplayMap.Regional.M} calibrated={DisplayMap.CalibratedRelief}");
            if(ReliefActive&&_playerRelief is { } relief)
            {
                var frame=ReliefPresentation();
                _perf.ReliefSubmission(frame.Tiles.Count,relief.SubmittedFaces,relief.SubmittedTreeInstances);
            }
            _status.Text="PERF: recording; F9 stops and writes summary. Keep view mode unchanged.";
        }
    }

    public override void _Process(double delta)
    {
        if(_perf.Active)_perf.Frame(_atlas?0:!ReliefActive?1:_playerRelief?.Perspective==true?3:2);
    }
}
