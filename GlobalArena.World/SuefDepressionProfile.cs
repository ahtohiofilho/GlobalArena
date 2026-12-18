namespace GlobalArena.World;

/// <summary>Experimental asymmetric impulse footprint. Positive uplift is
/// untouched. Negative impulses have a wider support and reduced depth,
/// using spherical cap area as a normalization proxy (not exact volume).</summary>
public static class SuefDepressionProfile
{
    public const double RadiusMultiplier=1.5;
    public static (double Amplitude,double Radius) Distribute(double amplitude,double radius)
    {
        if(!double.IsFinite(amplitude)||!double.IsFinite(radius)||radius<=0||radius>=Math.PI/RadiusMultiplier)
            throw new ArgumentOutOfRangeException(nameof(radius));
        if(amplitude>=0)return(amplitude,radius);
        double expanded=radius*RadiusMultiplier;
        double ratio=Math.Pow(Math.Sin(radius/2)/Math.Sin(expanded/2),2);
        return(amplitude*ratio,expanded);
    }
}
