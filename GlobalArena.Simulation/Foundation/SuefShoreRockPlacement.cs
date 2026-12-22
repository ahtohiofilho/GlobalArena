using System.Numerics;

namespace GlobalArena.Simulation.Foundation;

// Presentation-only. The existing bed triangle is never subdivided for
// rendering. Clip a temporary polygon to its strictly exposed part,
// then inscribe a small decorative rock inside its horizontal footprint.
internal static class SuefShoreRockPlacement
{
    internal readonly record struct Site(Vector3 Ground,float Radius);

    internal static Site? Read(Vector3 a,Vector3 b,Vector3 c,float stage)
    {
        var points=new[]{a,b,c};
        var dry=new List<Vector3>(4);
        for(int i=0;i<3;i++)
        {
            var l=points[i];var r=points[(i+1)%3];
            bool land=l.Y>stage,next=r.Y>stage;
            if(land)dry.Add(l);
            if(land!=next)
            {
                var cut=Vector3.Lerp(l,r,(stage-l.Y)/(r.Y-l.Y));
                cut.Y=stage;dry.Add(cut);
            }
        }
        if(dry.Count<3)return null;
        var center=dry.Aggregate(Vector3.Zero,(sum,p)=>sum+p)/dry.Count;
        if(center.Y<=stage)return null;
        float clearance=float.PositiveInfinity;
        for(int i=0;i<dry.Count;i++)
        {
            var p=dry[i];var q=dry[(i+1)%dry.Count];
            var edge=new Vector2(q.X-p.X,q.Z-p.Z);
            float length=edge.Length();
            if(length<=1e-7f)continue;
            var d=new Vector2(center.X-p.X,center.Z-p.Z);
            clearance=Math.Min(clearance,Math.Abs(edge.X*d.Y-edge.Y*d.X)/length);
        }
        // The shared mesh fits in a unit-radius sphere, even after
        // alignment to the bed. Keep its whole projection inside dry
        // ground, with a little margin. Ignore tiny slivers.
        float radius=Math.Min(0.12f,clearance*0.8f);
        if(!float.IsFinite(clearance)||radius<0.008f)return null;
        return new(center,radius);
    }
}
