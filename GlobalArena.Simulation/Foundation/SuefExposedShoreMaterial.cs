namespace GlobalArena.Simulation.Foundation;

// A provisional material criterion in normalized relief units, not a
// geodetic angle or economic terrain classifier. Project globe-fixed
// positions to the center tangent plane and measure the triangle's
// steepest gradient from its unamplified heights. No camera dependency.
internal static class SuefExposedShoreMaterial
{
    internal const double RockGradient=0.25;
    internal static bool IsRock(double ax,double ay,double az,double ah,
        double bx,double by,double bz,double bh,double cx,double cy,double cz,double ch)
    {
        var (horizontalSquared,vertical)=GradientParts(ax,ay,az,ah,bx,by,bz,bh,cx,cy,cz,ch);
        return horizontalSquared>RockGradient*RockGradient*vertical*vertical;
    }

    // Continuous response around the previously tested 1/4 reference.
    // Sand below 1/8, rock above 3/8, smooth mixture between.
    internal static double RockCoverage(double ax,double ay,double az,double ah,
        double bx,double by,double bz,double bh,double cx,double cy,double cz,double ch)
    {
        var (h,v)=GradientParts(ax,ay,az,ah,bx,by,bz,bh,cx,cy,cz,ch);
        if(h==0d)return 0d;
        if(v==0d)return 1d;
        double t=Math.Clamp((Math.Sqrt(h)/Math.Abs(v)-RockGradient*0.5)/(RockGradient),0d,1d);
        return t*t*(3d-2d*t);
    }

    internal sealed class VertexBlend<TKey> where TKey:notnull
    {
        private readonly Dictionary<TKey,(double Sum,int Count)> _samples=new();
        internal void Add(TKey key,double weight)
        {
            if(!double.IsFinite(weight)||weight<0d||weight>1d)throw new ArgumentOutOfRangeException(nameof(weight));
            var previous=_samples.GetValueOrDefault(key);
            _samples[key]=(previous.Sum+weight,previous.Count+1);
        }
        internal float Read(TKey key)
        {
            var sample=_samples[key];
            return (float)(sample.Sum/sample.Count);
        }
    }

    private static (double HorizontalSquared,double Vertical) GradientParts(
        double ax,double ay,double az,double ah,double bx,double by,double bz,double bh,
        double cx,double cy,double cz,double ch)
    {
        double length=Math.Sqrt(ax*ax+ay*ay+az*az);
        if(length<=0)throw new ArgumentException("Require nonzero globe position.");
        double nx=ax/length,ny=ay/length,nz=az/length;
        (double X,double Y,double Z) Leg(double x,double y,double z,double h)
        {
            x-=ax;y-=ay;z-=az;
            double normal=x*nx+y*ny+z*nz;
            return (x+(h-ah-normal)*nx,y+(h-ah-normal)*ny,z+(h-ah-normal)*nz);
        }
        var b=Leg(bx,by,bz,bh);var c=Leg(cx,cy,cz,ch);
        double x=b.Y*c.Z-b.Z*c.Y,y=b.Z*c.X-b.X*c.Z,z=b.X*c.Y-b.Y*c.X;
        double vertical=x*nx+y*ny+z*nz;
        double horizontalSquared=Math.Max(0d,x*x+y*y+z*z-vertical*vertical);
        // Degenerate faces are discarded by the renderer. Do not
        // manufacture a rock cliff for a zero-area sample.
        return (horizontalSquared,vertical);
    }
}
