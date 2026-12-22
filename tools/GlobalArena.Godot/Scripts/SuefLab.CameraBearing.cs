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

    private Vector2 CompassAnchor=>new(44f,_canvas.Size.Y-44f);

    private Func<Vector2,Vector2> ViewCompassProjection()
    {
        var anchor=CompassAnchor;
        return ReliefActive&&_playerRelief is { } relief?
            relief.GroundOverlayProjection(anchor):offset=>anchor+offset;
    }

    private void DrawViewCompass()
    {
        if(_canvas.Size.X<90f||_canvas.Size.Y<90f)return;
        var project=ViewCompassProjection();
        var disk=Enumerable.Range(0,48).Select(i=>{
            float a=i*Mathf.Tau/48f;
            return project(new Vector2(Mathf.Cos(a),Mathf.Sin(a))*32f);
        }).ToArray();
        _canvas.DrawColoredPolygon(disk,new Color(0.07f,0.10f,0.13f,0.20f));
        _canvas.DrawPolyline(disk.Append(disk[0]).ToArray(),new Color("#aab6c1"),1.4f,true);
        var up=ViewNorth(_navigation);
        var right=up.Cross(_navigation.Center(NorthAxis)).Normalized();
        var north=_navigation.North(NorthAxis);
        // Rotate in the map plane BEFORE projecting, so the needle and
        // rim stay coplanar at every bearing and in perspective.
        var n=new Vector2(north.Dot(right),-north.Dot(up)).Normalized();
        var side=new Vector2(-n.Y,n.X);
        _canvas.DrawColoredPolygon(new[]{project(n*18f),project(side*5f),project(-side*5f)},new Color("#ef6767"));
        _canvas.DrawColoredPolygon(new[]{project(-n*13f),project(side*5f),project(-side*5f)},new Color("#d2d8de"));
        // Small vector N, laid on the same plane rather than billboarded.
        var label=n*24f;
        _canvas.DrawPolyline(new[]{
            project(label-side*3f-n*4f),project(label-side*3f+n*4f),
            project(label+side*3f-n*4f),project(label+side*3f+n*4f)
        },Colors.White,1.5f,true);
    }
}
