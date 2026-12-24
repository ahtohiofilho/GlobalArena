namespace GlobalArena.World;

public enum FoundationVolcanicOrigin : byte { Belt=1, Hotspot=2, Isolated=3 }

/// <summary>Seed-stable spherical formation, independent of mesh and sea level.
/// Radii are chord lengths on the unit sphere in millionths, not tile counts.
/// Age is a geological progression index, not a time in years.</summary>
public readonly record struct FoundationVolcanicFocus(
    FoundationVolcanicOrigin Origin,int Chain,int Ordinal,int X,int Y,int Z,
    int AgeMicro,int RadiusMicro,int PeakUpliftRaw,int HeatMicro,int SubsidenceRaw);

public sealed class FoundationVolcanicProjection
{
    public FoundationPlanetaryVolcanism Field { get; }
    public IReadOnlyList<long> UpliftRaw { get; }
    public IReadOnlyList<long> DepressionRaw { get; }
    public IReadOnlyList<int> GeothermalMicro { get; }

    internal FoundationVolcanicProjection(FoundationPlanetaryVolcanism field,
        long[] uplift,long[] depression,int[] geothermal)
    {
        Field=field;UpliftRaw=Array.AsReadOnly(uplift);
        DepressionRaw=Array.AsReadOnly(depression);GeothermalMicro=Array.AsReadOnly(geothermal);
    }

    // Preserve the historical signed elevation domain. No target island
    // count, sea-level mask, or forced compensation of uplift volume.
    public IReadOnlyList<long> Compose(IReadOnlyList<long> original)
    {
        ArgumentNullException.ThrowIfNull(original);
        if(original.Count!=UpliftRaw.Count || original.Any(h=>h< -1_000_000L || h>1_000_000L))
            throw new ArgumentException("Require matching original elevation in the signed physical domain.");
        return Array.AsReadOnly(original.Select((h,i)=>Math.Clamp(
            h+UpliftRaw[i]-DepressionRaw[i],-1_000_000L,1_000_000L)).ToArray());
    }
}

/// <summary>Generation-time only: curved volcanic belts, drifting hotspot
/// chains, and independent isolated volcanoes on a sphere. The seed defines
/// geology before any land mask; a separate broad heat field can survive
/// outside the peak footprint. No simulated plates, eruption or turn cost.</summary>
public sealed class FoundationPlanetaryVolcanism
{
    public const int AlgorithmVersion=1;
    public const int Scale=1_000_000;
    public ulong Seed { get; }
    public IReadOnlyList<FoundationVolcanicFocus> Foci { get; }
    public bool UsesGeologicalHistory { get; }

    private readonly record struct V(long X,long Y,long Z)
    {
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        internal V Times(long micro)=>new(X*micro/Scale,Y*micro/Scale,Z*micro/Scale);
    }

    private FoundationPlanetaryVolcanism(ulong seed,FoundationVolcanicFocus[] foci,bool geologicalHistory)
    {Seed=seed;Foci=Array.AsReadOnly(foci);UsesGeologicalHistory=geologicalHistory;}

    // All parameters below are initial calibration, fixed in algorithm V1.
    public static FoundationPlanetaryVolcanism Generate(ulong seed,bool geologicalHistory=false)
    {
        var rows=new List<FoundationVolcanicFocus>();
        ulong belt=Mix(seed^0xFC5574D4A1D2A2B7UL);
        ulong hot=Mix(seed^0xA32F9F7C91E85921UL);
        ulong isolated=Mix(seed^0x08B7C152E4AD27F1UL);
        int belts=Between(ref belt,2,5),hotspots=Between(ref hot,2,6),singles=Between(ref isolated,3,12);
        for(int chain=1;chain<=belts;chain++)
            Trace(FoundationVolcanicOrigin.Belt,chain,Between(ref belt,9,18),ref belt);
        for(int chain=1;chain<=hotspots;chain++)
            Trace(FoundationVolcanicOrigin.Hotspot,chain,Between(ref hot,3,7),ref hot);
        for(int i=1;i<=singles;i++)
            Add(FoundationVolcanicOrigin.Isolated,i,1,Direction(ref isolated),Between(ref isolated,0,Scale),ref isolated);
        return new(seed,rows.ToArray(),geologicalHistory);

        void Trace(FoundationVolcanicOrigin kind,int chain,int count,ref ulong stream)
        {
            var p=Direction(ref stream);
            // A normal defines the initial tangent. Non-collinearity is
            // guaranteed by rejection, with no polar coordinate singularity.
            V axis;
            do {axis=Cross(p,Direction(ref stream));} while(Norm2(axis)<10_000L*10_000L);
            axis=Unit(axis);
            int firstAge=Between(ref stream,0,120_000);
            int lastAge=Between(ref stream,780_000,Scale);
            for(int ordinal=1;ordinal<=count;ordinal++)
            {
                int age=kind==FoundationVolcanicOrigin.Hotspot
                    ?firstAge+(lastAge-firstAge)*(ordinal-1)/(count-1)
                    :Between(ref stream,0,Scale);
                Add(kind,chain,ordinal,p,age,ref stream);
                var tangent=Unit(Cross(axis,p));
                int step=kind==FoundationVolcanicOrigin.Belt
                    ?Between(ref stream,105_000,210_000):Between(ref stream,65_000,130_000);
                // Irregular spacing, smoothly changing direction and gaps.
                if(kind==FoundationVolcanicOrigin.Belt && Between(ref stream,0,5)==0)step*=2;
                axis=Unit(axis+p.Times(Between(ref stream,-280_000,280_000)));
                p=Unit(p+tangent.Times(step));
                // Restore exact tangency after bending.
                axis=Unit(Cross(p,Cross(axis,p)));
            }
        }

        void Add(FoundationVolcanicOrigin origin,int chain,int ordinal,V p,int age,ref ulong stream)
        {
            // Small young cones grow to maturity, then erode/subside.
            int maturity=age<=600_000
                ?200_000+age*4/3
                :Scale-(age-600_000)*2;
            int radius=Between(ref stream,38_000,100_000);
            radius=checked((int)((long)radius*(450_000L+550_000L*maturity/Scale)/Scale));
            int peak=checked((int)((long)Between(ref stream,400_000,900_000)*maturity/Scale));
            // Heat is independent of height: youngest can be hottest.
            int heat=checked((int)((long)Between(ref stream,700_000,Scale)*(Scale-950_000L*age/Scale)/Scale));
            // Existing maturity already sets radius and peak. Do not
            // age those dimensions twice. Heat decays continuously to
            // zero at entry to the ancient era, leaving residual relief.
            if(geologicalHistory)
                heat=(int)((long)heat*Math.Max(0L,2L*Scale-3L*age)/(2L*Scale));
            int subsidence=Between(ref stream,15_000,80_000);
            rows.Add(new(origin,chain,ordinal,(int)p.X,(int)p.Y,(int)p.Z,age,radius,peak,heat,subsidence));
        }
    }

    public FoundationVolcanicProjection Project(StrategicSphericalGeometry geometry)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        int count=geometry.Cells.Count;
        var uplift=new long[count];var depression=new long[count];var heat=new int[count];
        var sample=CreateSampler();
        for(int i=0;i<count;i++)
        {
            var value=sample(geometry.Cells[i].Center);
            uplift[i]=value.UpliftRaw;
            depression[i]=value.DepressionRaw;
            heat[i]=value.GeothermalMicro;
        }
        return new(this,uplift,depression,heat);
    }

    // Same V1 integer kernels at arbitrary spherical points. The caller
    // can sample centers, vertices and boundary positions without a second
    // volcano model or resolution-dependent interpolation.
    public Func<SphericalPoint3,(long UpliftRaw,long DepressionRaw,int GeothermalMicro)> CreateSampler()
    {
        var foci=Foci.Select(f=>(Focus:f,
            R2:(long)f.RadiusMicro*f.RadiusMicro,
            Outer2:(long)f.RadiusMicro*f.RadiusMicro*9L,
            Heat2:(long)f.RadiusMicro*f.RadiusMicro*16L)).ToArray();
        return c =>
        {
            long x=(long)Math.Round(c.X*Scale,MidpointRounding.AwayFromZero),
                 y=(long)Math.Round(c.Y*Scale,MidpointRounding.AwayFromZero),
                 z=(long)Math.Round(c.Z*Scale,MidpointRounding.AwayFromZero);
            long u=0,d=0;int h=0;
            foreach(var row in foci)
            {
                var f=row.Focus;
                long dx=x-f.X,dy=y-f.Y,dz=z-f.Z;
                long distance=dx*dx+dy*dy+dz*dz;
                if(distance>=row.Heat2)continue;
                if(distance<row.R2)
                {
                    // Compact steeper cone: quadratic falloff in chord squared.
                    long t=(row.R2-distance)*Scale/row.R2;
                    if(UsesGeologicalHistory)
                    {
                        var era=SuefGeologicalHistory.FromAgeMicro(f.AgeMicro);
                        double ratio=Math.Sqrt(distance/(double)row.R2);
                        u+=(long)Math.Round(f.PeakUpliftRaw*SuefGeologicalHistory.Kernel(ratio,era,true),
                            MidpointRounding.AwayFromZero);
                    }
                    else u+=f.PeakUpliftRaw*t/Scale*t/Scale;
                }
                else if(distance<row.Outer2)
                {
                    // Local subsidence ring, smooth at both boundaries.
                    long t=(distance-row.R2)*Scale/(row.Outer2-row.R2);
                    d+=f.SubsidenceRaw*4L*t/Scale*(Scale-t)/Scale;
                }
                int geothermal=(int)((long)f.HeatMicro*(row.Heat2-distance)/row.Heat2);
                h=Math.Max(h,geothermal);
            }
            return (Math.Min(1_000_000L,u),Math.Min(300_000L,d),h);
        };
    }

    private static long Norm2(V v)=>v.X*v.X+v.Y*v.Y+v.Z*v.Z;
    private static V Cross(V a,V b)=>new((a.Y*b.Z-a.Z*b.Y)/Scale,
        (a.Z*b.X-a.X*b.Z)/Scale,(a.X*b.Y-a.Y*b.X)/Scale);
    private static V Direction(ref ulong stream)
    {
        V v;long norm;
        do
        {
            v=new(Between(ref stream,-Scale,Scale),Between(ref stream,-Scale,Scale),Between(ref stream,-Scale,Scale));
            norm=Norm2(v);
        }while(norm==0L || norm>(long)Scale*Scale);
        return Unit(v);
    }
    private static V Unit(V v)
    {
        long norm=Norm2(v);
        if(norm==0L)throw new InvalidOperationException("Degenerate volcanic direction.");
        UInt128 square=(UInt128)(ulong)norm*(uint)Scale*(uint)Scale;
        ulong lo=0UL,hi=4UL*Scale*Scale+1UL;
        while(hi-lo>1)
        {
            ulong mid=lo+(hi-lo)/2;
            if((UInt128)mid*mid<=square)lo=mid;else hi=mid;
        }
        long N(long x)=>checked((long)((Int128)x*Scale*Scale/(long)lo));
        return new(N(v.X),N(v.Y),N(v.Z));
    }
    private static int Between(ref ulong stream,int min,int max)
    {
        unchecked {stream+=0x9E3779B97F4A7C15UL;}
        return min+(int)(Mix(stream)%(uint)(max-min+1));
    }
    private static ulong Mix(ulong value)
    {
        unchecked
        {
            value=(value^(value>>30))*0xBF58476D1CE4E5B9UL;
            value=(value^(value>>27))*0x94D049BB133111EBUL;
            return value^(value>>31);
        }
    }
}
