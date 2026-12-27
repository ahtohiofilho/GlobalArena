namespace GlobalArena.World;

/// <summary>Detached generation-time experiment. No production mode or
/// saved-world identity changes. Candidate uplift and subsidence kernels
/// are paired with equal radii and opposite amplitudes: their spherical
/// integrals cancel before any sea datum, nonlinear relief or erosion.
/// </summary>
public static class SuefPlanetMorphologyLab
{
    public enum Model { CurrentParent, BalancedMultiscale, RiftedMultiscale, ArcBelts, IslandChains, EllipticalMultiscale, DiverseSummits, GeologicalHistory }

    private readonly record struct Focus(SphericalPoint3 Center,double Radius,double CosRadius,double Amplitude,bool Fine,bool Detail);

    internal static double Next(ref ulong state)
    {
        unchecked
        {
            ulong x=(state+=0x9E3779B97F4A7C15UL);
            x=(x^(x>>30))*0xBF58476D1CE4E5B9UL;
            x=(x^(x>>27))*0x94D049BB133111EBUL;
            x^=x>>31;
            return (x>>11)*(1.0/9007199254740992.0);
        }
    }

    internal static SphericalPoint3 Point(ref ulong state)
    {
        double z=2*Next(ref state)-1,angle=2*Math.PI*Next(ref state);
        double r=Math.Sqrt(Math.Max(0,1-z*z));
        return new(r*Math.Cos(angle),r*Math.Sin(angle),z);
    }

    // Independent experimental sea-level draw, not a production quota.
    // Compare both this draw and identical fixed land fraction in the lab.
    public static int VariedLandPercent(ulong seed)
    {
        ulong state=seed^0x82D021AB6351B98FUL;
        return 20+(int)(36*Next(ref state));
    }

    public static Func<SphericalPoint3,double> CreateSampler(ulong seed,Model model)
        =>CreateSampler(seed,model,null);

    // Fine-band attenuation is opt-in and preserves the original accumulation order.
    internal static Func<SphericalPoint3,double> CreateSampler(ulong seed,Model model,Func<SphericalPoint3,double>? fineRetention,Func<SphericalPoint3,double>? detailGain=null,bool compactMicroRelief=false)
    {
        if(compactMicroRelief&&model!=Model.GeologicalHistory)throw new ArgumentException("Compact micro relief requires GeologicalHistory.");
        if(!Enum.IsDefined(model))throw new ArgumentOutOfRangeException(nameof(model));
        if(model is Model.CurrentParent or Model.DiverseSummits or Model.GeologicalHistory)
        {
            var radial=TacticalRadialElevationGenerator.CreateRadialSampler(seed,diffuseDepressions:true,
                geologicalHistory:model==Model.GeologicalHistory);
            var detail=TacticalIndependentScaleGenerator.CreateRawSampler(1.5,2,3,seed,true,
                includeMacro:false,diffuseDepressions:true,microCountMultiplier:2,fineRetention:fineRetention,detailGain:detailGain,diverseSummits:model==Model.DiverseSummits,
                geologicalHistory:model==Model.GeologicalHistory,compactMicroRelief:compactMicroRelief);
            return p=>radial(p)+detail(p)+0.08;
        }
        var foci=new List<Focus>();
        var ellipses=new List<(SuefSphericalEllipse Shape,double Amplitude)>();
        ulong shapeState=seed^0xF1357AEA2E62A9C5UL;
        void AddPair(SphericalPoint3 uplift,SphericalPoint3 subsidence,double radius,double strength,bool elliptical=false,bool fine=false,bool detail=false)
        {
            if(elliptical)
            {
                // Keep the original balanced epicentres, amplitudes and
                // approximate tangent-plane area. Only shape changes,
                // from almost circular to 3:1, with independent orientation.
                double aspect=1+2*Next(ref shapeState);
                double major=radius*Math.Sqrt(aspect),minor=radius/Math.Sqrt(aspect);
                ellipses.Add((new(uplift,2*Math.PI*Next(ref shapeState),major,minor),strength));
                ellipses.Add((new(subsidence,2*Math.PI*Next(ref shapeState),major,minor),-strength));
                return;
            }
            double cos=Math.Cos(radius);
            foci.Add(new(uplift,radius,cos,strength,fine,detail));
            foci.Add(new(subsidence,radius,cos,-strength,fine,detail));
        }
        // Additional experiment: weak broad shelf relief lets regional
        // foci and island chains compete with the continental skeleton.
        // Independent continuous island strength, not a prescribed count
        // of islands or a per-tile coastline correction.
        ulong styleState=seed^0x5D24C9179A63F8B1UL;
        double islandStrength=0.65+0.70*Next(ref styleState);
        for(int band=0;band<4;band++)
        {
            // Independent bands: editing micro relief cannot relocate the
            // continental skeleton. Planet-wide style varies continuously.
            ulong state=unchecked(seed^((ulong)(band+1)*0x8CB92BA72F3D8DD7UL));
            int count=band switch {0=>3+(int)(10*Next(ref state)),1=>18+(int)(55*Next(ref state)),
                2=>65+(int)(180*Next(ref state)),_=>200+(int)(500*Next(ref state))};
            double scale=0.75+0.5*Next(ref state);
            double intensity=0.65+0.70*Next(ref state);
            double weight=band switch {0=>0.85,1=>0.42,2=>0.18,_=>0.075};
            if(model==Model.RiftedMultiscale)
            {
                if(band==0){scale*=1.15;weight*=1.1;}
                if(band==1){scale*=0.8;weight*=1.7;}
                if(band==2)weight*=1.35;
            }
            if(model==Model.ArcBelts&&band==0)weight*=0.8;
            if(model==Model.IslandChains)
            {
                if(band==0){scale*=0.60;weight*=0.35;}
                if(band==1){count*=2;scale*=0.70;weight*=1.25*islandStrength;}
                if(band==2){scale*=0.85;weight*=1.55*islandStrength;}
                if(band==3)weight*=1.15;
            }
            for(int i=0;i<count;i++)
            {
                double radius=scale*(band switch {0=>0.48+0.72*Math.Pow(Next(ref state),1.6),
                    1=>0.15+0.32*Next(ref state),2=>0.06+0.12*Next(ref state),
                    _=>0.024+0.065*Next(ref state)});
                // Same signed integral per pair even if radii differ
                // widely between pairs. Not a zero-height quota per tile.
                double strength=weight*intensity*(0.45+0.55*Next(ref state));
                AddPair(Point(ref state),Point(ref state),radius,strength,
                    model==Model.EllipticalMultiscale&&band<2,fine:band==3,detail:band>=2);
            }
        }
        if(model is Model.ArcBelts or Model.IslandChains)
        {
            // A curved chain of local uplifts and a separate identically
            // sized depression chain. Arbitrary spherical orientations,
            // not hard-coded Mediterranean coordinates or fixed islands.
            ulong state=seed^0x57D09A36E521FCB1UL;
            int chains=2+(int)(4*Next(ref state));
            if(model==Model.IslandChains)chains*=3;
            for(int c=0;c<chains;c++)
            {
                var positive=Point(ref state);var negative=Point(ref state);
                double colatitude=0.22+0.38*Next(ref state);
                double sweep=1.5+2.0*Next(ref state);
                double start=2*Math.PI*Next(ref state),other=2*Math.PI*Next(ref state);
                int n=5+(int)(6*Next(ref state));
                for(int i=0;i<n;i++)
                {
                    double t=i/(double)(n-1),angle=sweep*t;
                    double radius=0.065+0.09*Next(ref state);
                    double strength=0.25+0.45*Next(ref state);
                    if(model==Model.IslandChains){radius*=0.8;strength*=islandStrength;}
                    AddPair(AlongArc(positive,colatitude,start+angle),
                        AlongArc(negative,colatitude,other+angle),radius,strength);
                }
            }
        }
        var frozen=foci.ToArray();
        var frozenEllipses=ellipses.ToArray();
        return p=>
        {
            double raw=0;
            double retention=fineRetention?.Invoke(p)??1;
            double roughness=detailGain?.Invoke(p)??1;
            foreach(var f in frozen)
            {
                double dot=p.X*f.Center.X+p.Y*f.Center.Y+p.Z*f.Center.Z;
                if(dot<=f.CosRadius)continue;
                double ratio=Math.Acos(Math.Clamp(dot,-1,1))/f.Radius;
                double t=Math.Max(0,1-ratio*ratio);
                double contribution=f.Amplitude*t*t*(3-2*t);
                if(f.Fine&&retention!=1)contribution*=retention;
                if(f.Detail&&roughness!=1)contribution*=roughness;
                raw+=contribution;
            }
            foreach(var e in frozenEllipses)raw+=e.Amplitude*e.Shape.Weight(p);
            return raw;
        };
    }

    private static SphericalPoint3 AlongArc(SphericalPoint3 axis,double radius,double angle)
    {
        // Orthonormal tangent basis independent of latitude; no singular
        // division at either pole.
        var reference=Math.Abs(axis.Z)<0.9?new SphericalPoint3(0,0,1):new SphericalPoint3(1,0,0);
        double ex=reference.Y*axis.Z-reference.Z*axis.Y;
        double ey=reference.Z*axis.X-reference.X*axis.Z;
        double ez=reference.X*axis.Y-reference.Y*axis.X;
        double norm=Math.Sqrt(ex*ex+ey*ey+ez*ez);
        ex/=norm;ey/=norm;ez/=norm;
        double nx=axis.Y*ez-axis.Z*ey,ny=axis.Z*ex-axis.X*ez,nz=axis.X*ey-axis.Y*ex;
        double a=Math.Cos(radius),b=Math.Sin(radius)*Math.Cos(angle),c=Math.Sin(radius)*Math.Sin(angle);
        return new(a*axis.X+b*ex+c*nx,a*axis.Y+b*ey+c*ny,a*axis.Z+b*ez+c*nz);
    }
}
