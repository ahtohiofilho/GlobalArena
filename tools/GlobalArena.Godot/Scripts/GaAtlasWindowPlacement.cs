using Godot;

namespace GlobalArena.Godot;

// Session-local placement for the Atlas Vivo panels. Use native GUI mouse
// capture on the designated title only, not viewport-wide input interception.
// Close, info, navigation and order buttons retain their normal input routing.
internal sealed class GaAtlasWindowPlacement
{
    private const float Margin=8f;
    private readonly Control _panel,_parent,_handle;
    private readonly Action _onDragStart;
    private Vector2? _preferred;
    private bool _pressed,_applying;
    private Vector2 _pointerOrigin,_windowOrigin;
    internal bool HasPlacement=>_preferred.HasValue;

    internal GaAtlasWindowPlacement(Control panel,Control handle,Action onDragStart)
    {
        _panel=panel;_handle=handle;_onDragStart=onDragStart;
        _parent=panel.GetParent() as Control??throw new ArgumentException("Require a Control parent.");
        handle.MouseFilter=Control.MouseFilterEnum.Stop;
        handle.MouseDefaultCursorShape=Control.CursorShape.Move;
        handle.GuiInput+=OnTitleInput;
        panel.VisibilityChanged+=()=>{
            _pressed=false;
            if(panel.IsVisibleInTree())Apply();
        };
        panel.Resized+=Apply;
        _parent.Resized+=Apply;
        panel.GetWindow().FocusExited+=()=>_pressed=false;
    }

    private Vector2 ParentPoint(Vector2 titleLocal)
        =>_parent.GetGlobalTransformWithCanvas().AffineInverse()*
            (_handle.GetGlobalTransformWithCanvas()*titleLocal);

    private void OnTitleInput(InputEvent input)
    {
        if(!_panel.IsVisibleInTree())return;
        if(input is InputEventMouseButton mouse&&mouse.ButtonIndex==MouseButton.Left)
        {
            _pressed=mouse.Pressed;
            if(_pressed)
            {
                _onDragStart();
                _pointerOrigin=ParentPoint(mouse.Position);
                _windowOrigin=_panel.Position;
            }
            _handle.AcceptEvent();
            return;
        }
        if(input is not InputEventMouseMotion move||!_pressed)return;
        if((move.ButtonMask&MouseButtonMask.Left)==0)
        {
            _pressed=false;
            return;
        }
        var delta=ParentPoint(move.Position)-_pointerOrigin;
        // A click alone leaves the default placement policy intact.
        if(delta.LengthSquared()>0||HasPlacement)
        {
            if(!HasPlacement)
            {
                // Convert the bottom-left report anchor to absolute parent
                // coordinates only after the first genuine drag.
                var size=_panel.Size;var position=_panel.Position;
                _panel.SetAnchorsPreset(Control.LayoutPreset.TopLeft,true);
                _panel.Size=size;_panel.Position=position;
            }
            _preferred=_windowOrigin+delta;
            Apply();
        }
        _handle.AcceptEvent();
    }

    internal void Apply()
    {
        if(_applying||!_panel.IsVisibleInTree()||_preferred is not { } point)return;
        _applying=true;
        try
        {
            // For supported desktop bounds keep the entire panel inside.
            // If the viewport is smaller than the minimum shell, preserve
            // access to its top-left header; no new responsive sizing policy.
            _panel.Position=new Vector2(
                Mathf.Clamp(point.X,Margin,Mathf.Max(Margin,_parent.Size.X-_panel.Size.X-Margin)),
                Mathf.Clamp(point.Y,Margin,Mathf.Max(Margin,_parent.Size.Y-_panel.Size.Y-Margin)));
        }
        finally{_applying=false;}
    }
}
