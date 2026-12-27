using Godot;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Exercise the same canvas callbacks used by a real mouse. No
    // additional world startups and no artificial native input capture.
    private void VerifyJumpNavigation()
    {
        if(!JumpNavigationActive)throw new InvalidOperationException("Expected jump navigation in calibrated tactical review.");
        var relief=_playerRelief!;
        var anchor=_navigation.Center(NorthAxis);
        float originalZoom=_tacticalZoom;
        bool originalMode=_jumpNavigation;
        var start=_canvas.Size*.25f;
        var delta=new Vector2(_canvas.Size.X*.5f,_canvas.Size.Y*.35f);
        const int motions=24;
        void Press()=>OnMapGuiInput(new InputEventMouseButton
            {ButtonIndex=MouseButton.Left,Pressed=true,Position=start});
        void Move(int step)=>OnMapGuiInput(new InputEventMouseMotion
            {Position=start+delta*(step/(float)motions),Relative=delta/motions,ButtonMask=MouseButtonMask.Left});
        void Release()=>OnMapGuiInput(new InputEventMouseButton
            {ButtonIndex=MouseButton.Left,Pressed=false,Position=start+delta});
        try
        {
            _tacticalZoom=StrategicMinZoom;
            ReliefPresentation();
            long builds=relief.MeshBuilds,reuses=relief.WindowReuses;
            Press();
            for(int i=1;i<=motions;i++)
            {
                Move(i);
                // Even an incidental redraw while held must reuse the
                // exact current frame, not shift the underlying world.
                ReliefPresentation();
                if(_navigation.Center(NorthAxis)!=anchor||relief.MeshBuilds!=builds||relief.WindowReuses!=reuses)
                    throw new InvalidOperationException("Jump drag performed presentation work before release.");
            }
            Release();ReliefPresentation();relief.VerifyFullReviewCoverage();
            long committedBuilds=relief.MeshBuilds-builds,committedReuses=relief.WindowReuses-reuses;
            var committed=_navigation.Center(NorthAxis);
            if(committed.DistanceTo(anchor)<.0001f||committedBuilds+committedReuses!=1||_dragging)
                throw new InvalidOperationException("Jump release failed single presentation commit.");
            Press();Move(motions);ResetMapPointer();Release();ReliefPresentation();
            if(_navigation.Center(NorthAxis)!=committed||relief.MeshBuilds!=builds+committedBuilds||
                relief.WindowReuses!=reuses+committedReuses)
                throw new InvalidOperationException("Cancelled jump moved the map.");
            ToggleJumpNavigation();
            Press();Move(motions);
            if(_navigation.Center(NorthAxis).DistanceTo(committed)<.0001f)
                throw new InvalidOperationException("Continuous comparison did not move while held.");
            ResetMapPointer();
            GD.Print($"GA_PERF04B_JUMP motions={motions} held_builds=0 held_reuses=0 release_builds={committedBuilds} release_reuses={committedReuses} cancel=true continuous=true rays=25");
        }
        finally
        {
            ResetMapPointer();_jumpNavigation=originalMode;
            _navigation.SetCenter(anchor,NorthAxis);_tacticalZoom=originalZoom;
            ReliefPresentation();
        }
    }
}
