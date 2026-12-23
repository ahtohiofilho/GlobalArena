namespace GlobalArena.World;

/// <summary>Detached finite strip incision. In the strip, use the deeper
/// of the natural bed and the fixed calibrated transverse channel.
/// Outside it the natural bed is unchanged. No additive water width,
/// no new aperture coefficient and no authoritative geometry mutation.</summary>
public static class SuefSubmergedChannelCut
{
    public readonly record struct Knot(long OffsetMicro,long DepthSumRaw);
    public readonly record struct Point(decimal AlongMicro,long OffsetMicro,long DepthSumRaw);
    public sealed record Strip(decimal StartMicro,decimal EndMicro,IReadOnlyList<Knot> Profile)
    {
        public void Validate()
        {
            if(StartMicro>=EndMicro||Profile.Count<3||Profile[0].DepthSumRaw!=0||
                Profile[^1].DepthSumRaw!=0||Profile.All(p=>p.DepthSumRaw==0)||
                Profile.Any(p=>p.DepthSumRaw<0)||
                Enumerable.Range(1,Profile.Count-1).Any(i=>Profile[i].OffsetMicro<=Profile[i-1].OffsetMicro))
                throw new ArgumentException("Require ordered finite channel strip with dry lateral margins.");
        }
        public decimal Depth(decimal offset)
        {
            if(offset<=Profile[0].OffsetMicro||offset>=Profile[^1].OffsetMicro)return 0;
            for(int i=1;i<Profile.Count;i++)
            {
                var a=Profile[i-1];var b=Profile[i];
                if(offset<=b.OffsetMicro)return a.DepthSumRaw+
                    ((decimal)b.DepthSumRaw-a.DepthSumRaw)*(offset-a.OffsetMicro)/(b.OffsetMicro-a.OffsetMicro);
            }
            throw new InvalidOperationException("Incomplete channel profile.");
        }
    }
    public readonly record struct Reading(long AdditionalEffectivePico,bool IntersectsChannel);

    // All intersections and the natural/channel crossover are explicit
    // rational-linear breakpoints in the existing fixed length units.
    // Compare union and natural on identical quantized subintervals;
    // only their nonnegative difference is added to the canonical cut.
    public static Reading Measure(Strip strip,Point first,Point last,long runMicro,long depthReference)
    {
        strip.Validate();
        if(runMicro<=0||depthReference<=0)throw new ArgumentOutOfRangeException(nameof(runMicro));
        decimal dx=last.AlongMicro-first.AlongMicro,dy=(decimal)last.OffsetMicro-first.OffsetMicro;
        var cuts=new SortedSet<decimal>{0m,1m};
        void Split(decimal a,decimal delta,decimal value)
        {
            if(delta==0)return;
            decimal f=(value-a)/delta;
            if(f>0&&f<1)cuts.Add(f);
        }
        Split(first.AlongMicro,dx,strip.StartMicro);Split(first.AlongMicro,dx,strip.EndMicro);
        foreach(var p in strip.Profile)Split(first.OffsetMicro,dy,p.OffsetMicro);
        decimal Natural(decimal f)=>first.DepthSumRaw+((decimal)last.DepthSumRaw-first.DepthSumRaw)*f;
        decimal Channel(decimal f)=>strip.Depth(first.OffsetMicro+dy*f);
        bool Inside(decimal f)
        {
            decimal x=first.AlongMicro+dx*f;
            return x>=strip.StartMicro&&x<=strip.EndMicro;
        }
        var bounds=cuts.ToArray();
        long gain=0;bool intersects=false;
        for(int i=1;i<bounds.Length;i++)
        {
            decimal a=bounds[i-1],b=bounds[i],mid=(a+b)/2m;
            if(!Inside(mid)||Channel(mid)<=0)continue;
            intersects=true;
            decimal da=Channel(a)-Natural(a),db=Channel(b)-Natural(b);
            if(da<=0&&db<=0)continue;
            if(da<0)a+=(b-a)*(-da)/(db-da);
            else if(db<0)b=a+(b-a)*da/(da-db);
            long length=checked((long)decimal.Floor(runMicro*b)-(long)decimal.Floor(runMicro*a));
            if(length<=0)continue;
            long D(decimal d)=>checked((long)decimal.Floor(d));
            long n0=D(Natural(a)),n1=D(Natural(b));
            long u0=D(Math.Max(Natural(a),Channel(a))),u1=D(Math.Max(Natural(b),Channel(b)));
            long before=SuefGeometricWater.MeasureEffective(length,n0,n1,depthReference).EffectiveWidthPico!.Value;
            long after=SuefGeometricWater.MeasureEffective(length,u0,u1,depthReference).EffectiveWidthPico!.Value;
            if(after<before)throw new InvalidOperationException("Incision reduced natural effective width.");
            gain=checked(gain+after-before);
        }
        return new(gain,intersects);
    }
}
