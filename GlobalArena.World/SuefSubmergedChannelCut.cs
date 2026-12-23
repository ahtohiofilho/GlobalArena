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

    public readonly record struct Projection(Strip Channel,Point First,Point Last);

    // Multiple strips are a spatial union, not separate freight paths.
    // Each projection describes the SAME natural cut in a different
    // channel coordinate system. Integrate the maximum depth only once.
    public static Reading MeasureUnion(IReadOnlyList<Projection> projections,long runMicro,long depthReference)
    {
        if(projections.Count==0||runMicro<=0||depthReference<=0)
            throw new ArgumentException("Require projected strips and a positive natural cut.");
        long d0=projections[0].First.DepthSumRaw,d1=projections[0].Last.DepthSumRaw;
        foreach(var p in projections)
        {
            p.Channel.Validate();
            if(p.First.DepthSumRaw!=d0||p.Last.DepthSumRaw!=d1)
                throw new ArgumentException("Projections must share the same natural cut.");
        }
        if(projections.Count==1)
        {
            var p=projections[0];
            return Measure(p.Channel,p.First,p.Last,runMicro,depthReference);
        }
        var cuts=new SortedSet<decimal>{0m,1m};
        void Split(decimal a,decimal delta,decimal value)
        {
            if(delta==0)return;
            decimal f=(value-a)/delta;
            if(f>0&&f<1)cuts.Add(f);
        }
        decimal X(Projection p,decimal f)=>p.First.AlongMicro+(p.Last.AlongMicro-p.First.AlongMicro)*f;
        decimal Y(Projection p,decimal f)=>p.First.OffsetMicro+((decimal)p.Last.OffsetMicro-p.First.OffsetMicro)*f;
        decimal Natural(decimal f)=>d0+((decimal)d1-d0)*f;
        foreach(var p in projections)
        {
            Split(p.First.AlongMicro,p.Last.AlongMicro-p.First.AlongMicro,p.Channel.StartMicro);
            Split(p.First.AlongMicro,p.Last.AlongMicro-p.First.AlongMicro,p.Channel.EndMicro);
            foreach(var k in p.Channel.Profile)
                Split(p.First.OffsetMicro,(decimal)p.Last.OffsetMicro-p.First.OffsetMicro,k.OffsetMicro);
        }
        long gain=0;bool intersects=false;
        var bounds=cuts.ToArray();
        for(int i=1;i<bounds.Length;i++)
        {
            decimal a=bounds[i-1],b=bounds[i],mid=(a+b)/2m;
            var active=projections.Where(p=>X(p,mid)>=p.Channel.StartMicro&&X(p,mid)<=p.Channel.EndMicro&&
                p.Channel.Depth(Y(p,mid))>0).ToArray();
            if(active.Length==0)continue;
            intersects=true;
            // Every active profile and the natural bed is affine on
            // this interval. Pairwise crossovers are the only possible
            // changes in the upper envelope.
            var lines=new List<(decimal A,decimal B)>{(Natural(a),Natural(b))};
            lines.AddRange(active.Select(p=>(p.Channel.Depth(Y(p,a)),p.Channel.Depth(Y(p,b)))));
            var split=new SortedSet<decimal>{a,b};
            for(int j=0;j<lines.Count;j++)
            for(int k=j+1;k<lines.Count;k++)
            {
                decimal left=lines[j].A-lines[k].A,right=lines[j].B-lines[k].B;
                if((left<0&&right>0)||(left>0&&right<0))
                    split.Add(a+(b-a)*left/(left-right));
            }
            decimal At((decimal A,decimal B) l,decimal f)=>l.A+(l.B-l.A)*(f-a)/(b-a);
            var pieces=split.ToArray();
            for(int j=1;j<pieces.Length;j++)
            {
                decimal lo=pieces[j-1],hi=pieces[j];
                long length=checked((long)decimal.Floor(runMicro*hi)-(long)decimal.Floor(runMicro*lo));
                if(length<=0)continue;
                decimal u0=lines.Max(l=>At(l,lo)),u1=lines.Max(l=>At(l,hi));
                long D(decimal d)=>checked((long)decimal.Floor(d));
                long before=SuefGeometricWater.MeasureEffective(length,D(Natural(lo)),D(Natural(hi)),depthReference).EffectiveWidthPico!.Value;
                long after=SuefGeometricWater.MeasureEffective(length,D(Math.Max(Natural(lo),u0)),
                    D(Math.Max(Natural(hi),u1)),depthReference).EffectiveWidthPico!.Value;
                if(after<before)throw new InvalidOperationException("Incision reduced natural effective width.");
                gain=checked(gain+after-before);
            }
        }
        return new(gain,intersects);
    }
}
