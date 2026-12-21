namespace GlobalArena.World;

// Coordinates in the tangent logarithmic map at a spherical epicentre.
// Rotation of the whole frame preserves the integral of its kernel.
internal readonly record struct SuefSphericalEllipse
{
    internal SphericalPoint3 Center {get;}
    internal SphericalPoint3 Major {get;}
    internal SphericalPoint3 Minor {get;}
    internal double MajorRadius {get;}
    internal double MinorRadius {get;}
    private readonly double _cosRadius;

    internal SuefSphericalEllipse(SphericalPoint3 center,double orientation,double majorRadius,double minorRadius)
    {
        if(!center.IsValid||!double.IsFinite(orientation)||!double.IsFinite(majorRadius)||
            !double.IsFinite(minorRadius)||minorRadius<=0||majorRadius<minorRadius||majorRadius>=Math.PI)
            throw new ArgumentException("Require a finite spherical ellipse.");
        Center=center;MajorRadius=majorRadius;MinorRadius=minorRadius;_cosRadius=Math.Cos(majorRadius);
        var r=Math.Abs(center.Z)<0.9?new SphericalPoint3(0,0,1):new SphericalPoint3(1,0,0);
        var e=Cross(r,center);var n=Cross(center,e);
        double c=Math.Cos(orientation),s=Math.Sin(orientation);
        Major=new(c*e.X+s*n.X,c*e.Y+s*n.Y,c*e.Z+s*n.Z);
        Minor=Cross(center,Major);
    }

    private static SphericalPoint3 Cross(SphericalPoint3 a,SphericalPoint3 b)
        =>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
    internal static double Dot(SphericalPoint3 a,SphericalPoint3 b)=>a.X*b.X+a.Y*b.Y+a.Z*b.Z;

    internal double Weight(SphericalPoint3 p)
    {
        double dot=Math.Clamp(Dot(Center,p),-1,1);
        if(dot<=_cosRadius)return 0;
        double angle=Math.Acos(dot);
        double scale=angle<1e-10?1:angle/Math.Sin(angle);
        double x=Dot(Major,p)*scale/MajorRadius,y=Dot(Minor,p)*scale/MinorRadius;
        double t=Math.Max(0,1-x*x-y*y);
        return t*t*(3-2*t);
    }

    // The discontinuity is along the major axis. The two half lenses
    // are related by reflection, hence have equal integrated weight.
    internal bool PositiveSide(SphericalPoint3 p)=>Dot(Minor,p)>=0;
}
