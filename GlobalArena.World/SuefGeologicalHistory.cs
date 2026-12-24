namespace GlobalArena.World;

// Three generation-time epochs. Age is an abstract count of subsequent
// weathering intervals, not years. Linear superposition lets each event
// be aged once at construction rather than simulating intermediate maps.
public static class SuefGeologicalHistory
{
    public enum Era { Recent=0,Intermediate=1,Ancient=2 }

    public static Era EraAt(ulong domain,int ordinal)
    {
        if(ordinal<0)throw new ArgumentOutOfRangeException(nameof(ordinal));
        unchecked
        {
            ulong x=domain+((ulong)ordinal+1UL)*0x9E3779B97F4A7C15UL;
            x=(x^(x>>30))*0xBF58476D1CE4E5B9UL;
            x=(x^(x>>27))*0x94D049BB133111EBUL;
            return (Era)((x^(x>>31))%3UL);
        }
    }

    // Diffusion-inspired footprint growth, with spherical cap area as
    // the existing amplitude compensation proxy. No sediment inventory.
    public static (double Amplitude,double Radius) Weather(double amplitude,double radius,Era era)
    {
        if(!Enum.IsDefined(era)||!double.IsFinite(amplitude)||!double.IsFinite(radius)||radius<=0d||radius>=Math.PI)
            throw new ArgumentException("Require finite deformation and geological era.");
        if(era==Era.Recent)return(amplitude,radius);
        double expanded=Math.Min(Math.PI,radius*Math.Sqrt(1d+(int)era));
        double ratio=Math.Sin(radius/2d)/Math.Sin(expanded/2d);
        return(amplitude*ratio*ratio,expanded);
    }

    // Old events retain broad rounded relief. Younger uplifts retain
    // an apex cusp; the compact boundary still has zero slope.
    // Subsidence is smooth in every era.
    public static double Kernel(double ratio,Era era,bool uplift)
    {
        if(ratio>=1d)return 0d;
        double t=1d-ratio*ratio;
        double smooth=t*t*(3d-2d*t);
        if(!uplift||era==Era.Ancient)return smooth;
        double sharp=(1d-ratio)*t;
        return era==Era.Recent?sharp:(smooth+sharp)*.5d;
    }
}
