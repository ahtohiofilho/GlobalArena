using Godot;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    private bool _perfReplayActive;

    // Same route, projection, source and zoom for both submission modes.
    // This exercises normal map redraw and frame scheduling, not a loop
    // that repeatedly rebuilds without allowing the viewport to render.
    private async System.Threading.Tasks.Task ReplayTacticalNavigation()
    {
        if(_perfReplayActive||_perf.Active||!RecomposedCivilianPreview||
            !_geographyReview||!ReliefActive||!DisplayMap.CalibratedRelief||
            System.Environment.GetEnvironmentVariable("GA_SUEF_RELIEF_PROFILE") is null||
            System.Environment.GetEnvironmentVariable("GA_SUEF_FLAT_GPU_SECTORS")=="0")
        {
            _status.Text="PERF replay requires calibrated tactical review, GPU sector experiment enabled and F9 stopped.";
            return;
        }
        EnsurePlayerRelief();
        var relief=_playerRelief!;
        var source=DisplayMap;
        var anchor=_navigation.Center(NorthAxis);
        var axis=ViewNorth(_navigation).Cross(anchor).Normalized();
        var originalZoom=_tacticalZoom;
        bool originalHybrid=relief.FlatGpuSectorsEnabled,originalReuse=relief.WindowReuseEnabled;
        var originalSize=_canvas.Size;
        bool completed=false;
        _perfReplayActive=true;
        _dragging=false;_dragMoved=false;_hoverTile=null;
        try
        {
            relief.WindowReuseEnabled=true;
            _tacticalZoom=StrategicMinZoom;
            var path=new[]{1,2,3,4,5,6,7,8,7,6,5,4,3,2,1,0};
            async System.Threading.Tasks.Task SetPosition(int step)
            {
                if(!ReferenceEquals(DisplayMap,source)||!ReliefActive||_canvas.Size!=originalSize)
                    throw new InvalidOperationException("Replay view or viewport changed.");
                float angle=step*.016f;
                _navigation.SetCenter((anchor*Mathf.Cos(angle)+axis*Mathf.Sin(angle)).Normalized(),NorthAxis);
                RequestMapRedraw();
                for(int frame=0;frame<2;frame++)
                    await ToSignal(GetTree(),SceneTree.SignalName.ProcessFrame);
                ReliefPresentation();
            }
            async System.Threading.Tasks.Task Run(bool hybrid)
            {
                relief.FlatGpuSectorsEnabled=hybrid;
                relief.ResetReplayWindow();
                await SetPosition(0);
                // Warm the canonical bank cache over the same path before
                // the measured pass in either mode.
                foreach(int step in path)await SetPosition(step);
                relief.ResetReplayWindow();
                await SetPosition(0);
                long builds=relief.MeshBuilds,reuses=relief.WindowReuses;
                long uploads=relief.TerrainUploadedVertices;
                string mode=hybrid?"hybrid":"reference";
                GD.Print($"GA_PERF_REPLAY_BEGIN mode={mode} steps={path.Length} zoom={StrategicMinZoom} anchor={anchor}");
                TogglePerformanceProbe();
                foreach(int step in path)await SetPosition(step);
                TogglePerformanceProbe();
                GD.Print($"GA_PERF_REPLAY_END mode={mode} steps={path.Length} builds={relief.MeshBuilds-builds} reuses={relief.WindowReuses-reuses} uploaded_vertices={relief.TerrainUploadedVertices-uploads}");
                if(relief.MeshBuilds<=builds)throw new InvalidOperationException("Replay did not exercise reanchoring.");
            }
            await Run(false);
            await Run(true);
            relief.VerifyResidentScreenProjection();
            completed=true;
        }
        catch(Exception ex)
        {
            GD.PushError("GA_PERF_REPLAY_FAIL "+ex);
            _status.Text="PERF replay failed: "+ex.Message;
        }
        finally
        {
            if(_perf.Active)TogglePerformanceProbe();
            relief.FlatGpuSectorsEnabled=originalHybrid;
            relief.WindowReuseEnabled=originalReuse;
            _navigation.SetCenter(anchor,NorthAxis);_tacticalZoom=originalZoom;
            relief.ResetReplayWindow();RequestMapRedraw();
            _perfReplayActive=false;
        }
        if(completed)
        {
            if(_navigation.Center(NorthAxis).DistanceTo(anchor)>.00001f||_tacticalZoom!=originalZoom||
                relief.FlatGpuSectorsEnabled!=originalHybrid||relief.WindowReuseEnabled!=originalReuse)
                throw new InvalidOperationException("Replay failed to restore the original view.");
            GD.Print("GA_PERF_REPLAY_PASS modes=2 steps=16 restored=true");
            _status.Text="PERF replay complete: reference and hybrid samples in Godot log.";
        }
    }
}
