using Godot;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;
using System.Runtime.CompilerServices;

namespace GlobalArena.Godot;

public partial class SuefLab
{
    // Presentation azimuth only, positive = camera looks left of north.
    // The canonical meridian, latitude and pole contract remain unchanged.
    private float _viewBearing;
    // Product-facing civilian camera. Keep the detached legacy scene
    // profiles unchanged while the new presentation is evaluated.
    private const float StrategicTiltDegrees=35f,StrategicVerticalFovDegrees=12f;
    private const float StrategicMinZoom=.4f,StrategicMaxZoom=1.8f;

    // A once-per-disclosed-map conservative height envelope. Never query
    // unknown terrain or rescan the planet on camera motion. Bank samples
    // and actual water stages matter, not just average tile elevations.
    private sealed record ReliefHeightEnvelope(double MaximumAbsoluteRaw);
    private static readonly ConditionalWeakTable<SuefPlayerMap,ReliefHeightEnvelope> ReliefHeightEnvelopes=new();
    private static float ReliefHeightPixels(SuefPlayerMap source,float scale,bool strategic,long focusRaw=0L)
    {
        if(!strategic||!source.CalibratedRelief)return 0f;
        var envelope=ReliefHeightEnvelopes.GetValue(source,static map=>
        {
            double maximum=0d;
            void Include(double raw)=>maximum=Math.Max(maximum,Math.Abs(raw));
            foreach(var t in map.Tiles)
            {
                Include(t.RelativeElevationRaw.GetValueOrDefault());
                Include(t.RelativeWaterLevelRaw.GetValueOrDefault());
                foreach(var bank in t.ReliefBanks)
                    for(int i=0;i<5;i++)Include(bank.RelativeHeight.At(i));
            }
            foreach(var v in map.PhysicalVertices)Include(v.RelativeElevationRaw.GetValueOrDefault());
            if(map.ScopedLakeReview is { } lakes)
                foreach(var face in lakes.Faces.Values)Include(face.RelativeLevelSumRaw/2d);
            return new ReliefHeightEnvelope(maximum);
        });
        return (float)((envelope.MaximumAbsoluteRaw+Math.Abs((double)focusRaw))/SuefGeometricTerrain.HeightRawPerUnit/SuefGeometricTerrain.PlanetRadius*scale);
    }

    private static Vector2 ReliefWindowSpan(Vector2 size,float tilePixels,bool strategic,float heightPixels=0f)
    {
        // At tilt a and half-FOV b, the far edge of the ground plane
        // is stretched by 1/(sin(a)-cos(a)*tan(b)). Share the same
        // conservative footprint with the review index; retain the
        // existing four-tile margin for relief and incident geometry.
        if(!strategic)return new(size.X*.65f+4*tilePixels,size.Y*.85f+4*tilePixels);
        float a=Mathf.DegToRad(StrategicTiltDegrees),b=Mathf.DegToRad(StrategicVerticalFovDegrees*.5f);
        float denominator=Mathf.Sin(a)-Mathf.Cos(a)*Mathf.Tan(b);
        var ground=new Vector2(Mathf.Max(.65f,.5f*Mathf.Sin(a)/denominator)*size.X+4*tilePixels,
            Mathf.Max(.85f,.5f/denominator)*size.Y+4*tilePixels);
        // Every screen ray can meet a raised or depressed surface away
        // from its datum-plane intersection. Bound that displacement at
        // the worst corner ray (also covers orthographic projection).
        float horizontalSlope=Mathf.Tan(b)*size.X/Mathf.Max(2f,size.Y)/denominator;
        float verticalSlope=(Mathf.Cos(a)+Mathf.Sin(a)*Mathf.Tan(b))/denominator;
        return ground+new Vector2(horizontalSlope,verticalSlope)*heightPixels;
    }
    private float ReliefDragVerticalScale=>RecomposedCivilianPreview?
        Mathf.Sin(Mathf.DegToRad(StrategicTiltDegrees)):.70710678f;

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
