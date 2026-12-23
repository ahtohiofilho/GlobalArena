namespace GlobalArena.World;

/// <summary>Detached, model-independent regional relief relaxation.
/// A seeded continuous envelope attenuates local relief towards a regional
/// reference altitude; it does not prescribe sea level, plains or mountains.
/// </summary>
public sealed class SuefRegionalMaturityLab
{
    private readonly record struct Region(SphericalPoint3 Center,double CosRadius,double Radius,
        double Strength,double Reference);
    private readonly Region[] _regions;
    private SuefRegionalMaturityLab(Region[] regions)=>_regions=regions;
    public int RegionCount=>_regions.Length;

    public static SuefRegionalMaturityLab Create(ulong seed,Func<SphericalPoint3,double> parent,
        bool enabled=true)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if(!enabled)return new(Array.Empty<Region>());
        ulong state=seed^0xBA7183D4E29F60C5UL;
        int count=3+(int)(6*SuefPlanetMorphologyLab.Next(ref state));
        var regions=new Region[count];
        static SphericalPoint3 Cross(SphericalPoint3 a,SphericalPoint3 b)
            =>new(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        for(int i=0;i<count;i++)
        {
            var center=SuefPlanetMorphologyLab.Point(ref state);
            double radius=0.20+0.48*SuefPlanetMorphologyLab.Next(ref state);
            double strength=0.30+0.55*SuefPlanetMorphologyLab.Next(ref state);
            // Four opposite probes, plus the center, form a broad local
            // reference without an arbitrary sea-level or altitude target.
            var axis=Math.Abs(center.Z)<0.9?new SphericalPoint3(0,0,1):new SphericalPoint3(1,0,0);
            var e=Cross(axis,center);
            double norm=Math.Sqrt(e.X*e.X+e.Y*e.Y+e.Z*e.Z);
            e=new(e.X/norm,e.Y/norm,e.Z/norm);
            var n=Cross(center,e);
            double c=Math.Cos(radius*0.55),s=Math.Sin(radius*0.55);
            SphericalPoint3 Probe(SphericalPoint3 d,double sign)
                =>new(c*center.X+sign*s*d.X,c*center.Y+sign*s*d.Y,c*center.Z+sign*s*d.Z);
            double reference=0.5*parent(center)+0.125*(parent(Probe(e,1))+parent(Probe(e,-1))
                +parent(Probe(n,1))+parent(Probe(n,-1)));
            regions[i]=new(center,Math.Cos(radius),radius,strength,reference);
        }
        return new(regions);
    }

    private static double Weight(Region r,SphericalPoint3 p)
    {
        double dot= Math.Clamp(p.X*r.Center.X+p.Y*r.Center.Y+p.Z*r.Center.Z,-1,1);
        if(dot<=r.CosRadius)return 0;
        double q=Math.Acos(dot)/r.Radius;
        double t=Math.Max(0,1-q*q);
        return r.Strength*t*t*(3-2*t);
    }

    // Composition is bounded even for overlapping regions, with no
    // discontinuities at the envelope boundaries. No per-cell random draws.
    public (double Height,double Maturity) Apply(SphericalPoint3 point,double parentHeight)
    {
        double sum=0,residual=0,remaining=1;
        foreach(var region in _regions)
        {
            double w=Weight(region,point);
            if(w==0)continue;
            sum+=w;remaining*=1-w;
            residual+=w*(region.Reference-parentHeight);
        }
        if(sum==0)return (parentHeight,0);
        double maturity=1-remaining;
        return (parentHeight+maturity*(residual/sum),maturity);
    }

    // Signed regional activity over the existing smooth compact envelopes.
    // A separate seed domain chooses polarity without moving the foci.
    // The amplitude is a bounded reciprocal gain, not additive elevation
    // or noise per tile. Overlap cannot multiply gains without bound.
    public static Func<SphericalPoint3,double> CreateRoughnessGain(ulong seed)
    {
        var mask=Create(seed,_=>0d);
        ulong state=seed^0x1CC7E4A39DB825F1UL;
        var signs=new double[mask._regions.Length];
        for(int i=0;i<signs.Length;i++)signs[i]=SuefPlanetMorphologyLab.Next(ref state)<0.5d?-1d:1d;
        return p=>
        {
            double sum=0d,signed=0d,remaining=1d;
            for(int i=0;i<signs.Length;i++)
            {
                double w=Weight(mask._regions[i],p);
                sum+=w;signed+=w*signs[i];remaining*=1d-w;
            }
            if(sum==0d)return 1d;
            double contrast=Math.Clamp((1d-remaining)*(signed/sum),-1d,1d);
            return Math.Pow(4d,contrast);
        };
    }

    // Neutral arm exercises the same detail-gain path, without exposing
    // the internal morphology sampler or allowing arbitrary gain callbacks.
    public static Func<SphericalPoint3,double> CreateRoughnessSampler(ulong seed,SuefPlanetMorphologyLab.Model model,bool enabled=true)
        =>SuefPlanetMorphologyLab.CreateSampler(seed,model,null,enabled?CreateRoughnessGain(seed):_=>1d);

    // Same regional envelopes as the original experiment; only the
    // shortest native detail band is attenuated, never the arc chains.
    public static Func<SphericalPoint3,double> CreateScaleSelectiveSampler(ulong seed,
        SuefPlanetMorphologyLab.Model model,bool enabled=true)
    {
        if(!enabled)return SuefPlanetMorphologyLab.CreateSampler(seed,model);
        var mask=Create(seed,_=>0);
        return SuefPlanetMorphologyLab.CreateSampler(seed,model,p=>1-mask.Apply(p,0).Maturity);
    }

    public static Func<SphericalPoint3,double> CreateSampler(ulong seed,
        SuefPlanetMorphologyLab.Model model,bool enabled=true)
    {
        var parent=SuefPlanetMorphologyLab.CreateSampler(seed,model);
        if(!enabled)return parent;
        var lab=Create(seed,parent);
        return p=>lab.Apply(p,parent(p)).Height;
    }
}
