using Godot;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Presentation azimuth only, positive = camera looks left of north.
    // The canonical meridian, latitude and pole contract remain unchanged.
    private float _viewBearing;
    private Vector3 ViewNorth(CanonicalNorthUpNavigation nav)
    {
        var north=nav.North(NorthAxis);
        if(!ReferenceEquals(nav,_navigation)||_viewBearing==0f)return north;
        return (new Quaternion(nav.Center(NorthAxis),Mathf.DegToRad(_viewBearing))*north).Normalized();
    }

    private void RotateView(float delta)=>SetViewBearing(_viewBearing+delta);
    private void SetViewBearing(float degrees)
    {
        float bearing=Mathf.PosMod(degrees+180f,360f)-180f;
        if(bearing==_viewBearing)return;
        _viewBearing=bearing;
        _dragging=false;_dragMoved=false;_hoverTile=null;
        RequestMapRedraw();
    }

    private void PanView(float horizontal,float vertical)
    {
        // Convert screen-relative drag into the existing geographic
        // meridian/latitude controller, including the existing tilt scale.
        if(_viewBearing==0f){_navigation.Move(NorthAxis,horizontal,vertical);return;}
        float a=Mathf.DegToRad(_viewBearing),c=Mathf.Cos(a),s=Mathf.Sin(a);
        _navigation.Move(NorthAxis,horizontal*c-vertical*s,horizontal*s+vertical*c);
    }

    private void DrawViewCompass()
    {
        if(_canvas.Size.X<90f||_canvas.Size.Y<90f)return;
        var center=new Vector2(44f,_canvas.Size.Y-44f);
        _canvas.DrawCircle(center,32f,new Color(0.07f,0.10f,0.13f,0.82f));
        _canvas.DrawArc(center,31f,0f,Mathf.Tau,48,new Color("#aab6c1"),1.4f,true);
        var up=ViewNorth(_navigation);
        var right=up.Cross(_navigation.Center(NorthAxis)).Normalized();
        var north=_navigation.North(NorthAxis);
        var n=new Vector2(north.Dot(right),-north.Dot(up)).Normalized();
        var side=new Vector2(-n.Y,n.X);
        _canvas.DrawColoredPolygon(new[]{center+n*18f,center+side*5f,center-side*5f},new Color("#ef6767"));
        _canvas.DrawColoredPolygon(new[]{center-n*13f,center+side*5f,center-side*5f},new Color("#d2d8de"));
        var label=center+n*24f;
        _canvas.DrawString(_canvas.GetThemeDefaultFont(),label+new Vector2(-9f,5f),"N",
            HorizontalAlignment.Center,18f,13,Colors.White);
    }
}
