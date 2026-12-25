using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Keep the separately homologated aquatic bed material response while
// sharing the canonical tangent-plane measurement with terrestrial slopes.
internal static class SuefExposedShoreMaterial
{
    internal const double RockGradient=0.25d;
    internal static double Coverage(double gradient)
    {
        if(double.IsNaN(gradient)||gradient<0d)throw new ArgumentOutOfRangeException(nameof(gradient));
        double t=Math.Clamp((gradient-RockGradient*0.5d)/RockGradient,0d,1d);
        return t*t*(3d-2d*t);
    }
    internal static bool IsRock(double ax,double ay,double az,double ah,
        double bx,double by,double bz,double bh,double cx,double cy,double cz,double ch)
        =>SuefGeometricTerrain.Measure(ax,ay,az,ah,bx,by,bz,bh,cx,cy,cz,ch).Gradient>RockGradient;

    internal static double RockCoverage(double ax,double ay,double az,double ah,
        double bx,double by,double bz,double bh,double cx,double cy,double cz,double ch)
        =>Coverage(SuefGeometricTerrain.Measure(ax,ay,az,ah,bx,by,bz,bh,cx,cy,cz,ch).Gradient);

    internal sealed class VertexBlend<TKey> where TKey:notnull
    {
        private readonly Dictionary<TKey,(double Sum,int Count)> _samples=new();
        internal void Clear()=>_samples.Clear();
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

}
