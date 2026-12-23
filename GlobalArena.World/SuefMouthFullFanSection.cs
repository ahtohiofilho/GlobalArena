using System.Numerics;

namespace GlobalArena.World;

/// <summary>Detached full receiving-tile transverse profile. A quarter
/// seam is a triangulation boundary, not a physical channel-width cap.
/// Keep real tile boundary and unresolved continuation distinct.</summary>
public static class SuefMouthFullFanSection
{
    private readonly record struct V(BigInteger X,BigInteger Y,BigInteger Z)
    {
        private static long Q(double x)=>checked((long)Math.Round(x*SuefGeometricProductiveArea.CoordinateScale,MidpointRounding.ToEven));
        internal static V From(SphericalPoint3 p)=>new(Q(p.X),Q(p.Y),Q(p.Z));
        public static V operator +(V a,V b)=>new(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        public static V operator -(V a,V b)=>new(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        public static V operator *(V a,int n)=>new(a.X*n,a.Y*n,a.Z*n);
        internal BigInteger Dot(V b)=>X*b.X+Y*b.Y+Z*b.Z;
        internal V Cross(V b)=>new(Y*b.Z-Z*b.Y,Z*b.X-X*b.Z,X*b.Y-Y*b.X);
    }
    private readonly record struct Point(BigInteger X,BigInteger Y,long Height);
    public readonly record struct BankPoint(long RunMicro,long RiseRaw);
    public sealed record Profile(IReadOnlyList<BankPoint> First,IReadOnlyList<BankPoint> Second);
    public sealed record Candidate(decimal DepthMicro,decimal FirstWidthMicro,decimal SecondWidthMicro,
        decimal TargetAreaMicro,SuefGeometricWater.Section Section);
    public sealed record Station(int Index,Profile Terrain,Candidate? Incision);
    public sealed record FaceContact(int Face,long FootprintWidthPico,long NaturalOverlapWidthPico);
    private readonly record struct FaceSlice(int Face,long First,long Last);

    // Intersect the transverse line with ALL radial seams and outer
    // quarter edges. Project exactly in the center tangent plane using
    // the same coordinate quantization and radius as existing geometry.
    public static Profile ReadProfile(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,int sample)
        =>ReadProfileCore(world,terminal,sample,null);

    private static Profile ReadProfileCore(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,
        int sample,List<FaceSlice>? slices)
    {
        if(sample is <1 or >3||!terminal.Approach.RequiresContinuation||!terminal.Approach.HasPositiveWater)
            throw new ArgumentException("Require an exposed terminal station.");
        var c=V.From(world.Geometry.GetCell(terminal.Water).Center);
        var v=(V.From(world.Geometry.GetVertex(terminal.Vertex).Position)-c)*4;
        BigInteger norm=c.Dot(c);
        BigInteger Dot(V a,V b)=>a.Dot(b)*norm-a.Dot(c)*b.Dot(c);
        BigInteger vv=Dot(v,v);
        if(vv<=0)throw new InvalidOperationException("Degenerate terminal ray.");
        long centerRaw=world.Relief.Center(terminal.Water);
        long stage=world.WaterGeometry.Tiles[terminal.Water].LevelSumRaw;
        long cornerRaw=checked((stage-terminal.Approach.CornerDepthSumRaw)/2);
        BigInteger dry=-(BigInteger)terminal.Approach.CornerDepthSumRaw;
        BigInteger den=3*(dry+terminal.Approach.CenterDepthSumRaw);
        BigInteger lambda=den-sample*dry;
        BigInteger target=lambda*vv;
        var origin=new Point(0,0,centerRaw);
        var hits=new SortedDictionary<long,long>{{0,0}};
        List<long>? faceHits=null;
        BigInteger scale=(BigInteger)480*SuefGeometricCrossing.Scale;
        BigInteger unit=(BigInteger)44*SuefGeometricProductiveArea.CoordinateScale;
        Point Project(V q,long h)=>new(Dot(v,q),c.Dot(v.Cross(q)),h);
        void Cut(Point a,Point b)
        {
            BigInteger x=target-den*a.X,y=den*(b.X-a.X);
            if(y.IsZero)
            {
                if(x.IsZero){Add(a.Y,a.Height,1);Add(b.Y,b.Height,1);}
                return;
            }
            if(y.Sign<0){x=-x;y=-y;}
            if(x<0||x>y)return;
            Add(a.Y*(y-x)+b.Y*x,(BigInteger)a.Height*(y-x)+(BigInteger)b.Height*x,y);
        }
        void Add(BigInteger transverse,BigInteger height,BigInteger d)
        {
            BigInteger square=transverse*transverse*scale*scale/(d*d*vv*unit*unit);
            long run=checked((long)Math.Sqrt((double)square));
            while((BigInteger)(run+1)*(run+1)<=square)run++;
            while((BigInteger)run*run>square)run--;
            run*=transverse.Sign;
            long rise=checked((long)((height*den-d*((BigInteger)centerRaw*(den-lambda)+(BigInteger)cornerRaw*lambda))/(d*den)));
            // Multiple faces share the exact same intersection. At
            // sub-micro coincidences retain the higher observed rise
            // conservatively; the ray origin is exactly zero.
            faceHits?.Add(run);
            if(run==0)return;
            hits[run]=hits.TryGetValue(run,out long old)?Math.Max(old,rise):rise;
        }
        var tile=world.Topology.Cells[checked((int)terminal.Water.Value-1)];
        foreach(var id in tile.IncidentEdgeIds)
        {
            var edge=world.Topology.Edges[checked((int)id.Value-1)];
            var u=V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position);
            var w=V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position);
            var bank=world.Relief.Bank(id,terminal.Water);
            var points=Enumerable.Range(0,5).Select(i=>Project(u*(4-i)+w*i-c*4,bank.At(i))).ToArray();
            if(slices is null)
            {
                for(int i=0;i<5;i++)Cut(origin,points[i]);
                for(int i=0;i<4;i++)Cut(points[i],points[i+1]);
            }
            else
            {
                var faces=world.WaterGeometry.Tiles[terminal.Water].Faces;
                for(int i=0;i<4;i++)
                {
                    faceHits=new List<long>(3);
                    Cut(origin,points[i]);Cut(origin,points[i+1]);Cut(points[i],points[i+1]);
                    if(faceHits.Count>1&&faceHits.Min()<faceHits.Max())
                        slices.Add(new(faces.Single(f=>f.Edge==id&&f.Quarter==i).Index,faceHits.Min(),faceHits.Max()));
                }
                faceHits=null;
            }
        }
        var first=hits.Where(p=>p.Key<=0).Reverse().Select(p=>new BankPoint(-p.Key,p.Value)).ToArray();
        var second=hits.Where(p=>p.Key>=0).Select(p=>new BankPoint(p.Key,p.Value)).ToArray();
        if(first.Length<2||second.Length<2)throw new InvalidOperationException("Incomplete transverse profile.");
        return new(Array.AsReadOnly(first),Array.AsReadOnly(second));
    }

    // Generalize the existing V-shaped closure to piecewise bank
    // slopes. For a single planar bank this is exactly the old
    // baseSlope + max(0,rise/run) law before integer flooring.
    // Negative relief does not erase the positive incision baseline.
    private readonly record struct BankLevel(decimal Run,decimal Height);
    private static BankLevel[] Levels(IReadOnlyList<BankPoint> points,decimal baseline)
    {
        if(points.Count<2||points[0]!=new BankPoint(0,0))throw new ArgumentException("Require ordered bank profile.");
        var levels=new BankLevel[points.Count];
        for(int i=1;i<points.Count;i++)
        {
            long run=checked(points[i].RunMicro-points[i-1].RunMicro);
            if(run<=0)throw new ArgumentException("Nonincreasing transverse coordinate.");
            decimal rise=Math.Max(0m,(decimal)points[i].RiseRaw-points[i-1].RiseRaw);
            levels[i]=new(points[i].RunMicro,levels[i-1].Height+baseline*run+rise);
        }
        return levels;
    }
    private static (decimal Area,decimal Width) Wet(BankLevel[] bank,decimal depth)
    {
        decimal area=0,width=0;
        for(int i=1;i<bank.Length;i++)
        {
            var a=bank[i-1];var b=bank[i];
            if(depth<=a.Height)break;
            decimal da=depth-a.Height,db=Math.Max(0m,depth-b.Height);
            decimal run=b.Run-a.Run;
            if(depth<b.Height)run*=da/(b.Height-a.Height);
            area+=run*(da+db)/2m;
            width+=run;
        }
        return (area,width);
    }
    private static SuefGeometricWater.Section Section(BankLevel[] bank,decimal depth,long depthReference)
    {
        var section=default(SuefGeometricWater.Section);
        long previous=0;
        for(int i=1;i<bank.Length;i++)
        {
            var a=bank[i-1];var b=bank[i];
            if(depth<=a.Height)break;
            decimal end=depth>=b.Height?b.Run:a.Run+(b.Run-a.Run)*(depth-a.Height)/(b.Height-a.Height);
            long next=checked((long)decimal.Floor(end));
            if(next<=previous)continue;
            long da=checked((long)decimal.Floor(2m*(depth-a.Height)));
            decimal height=a.Height+(b.Height-a.Height)*(next-a.Run)/(b.Run-a.Run);
            long db=checked((long)decimal.Floor(2m*Math.Max(0m,depth-height)));
            section+=SuefGeometricWater.MeasureEffective(next-previous,da,db,depthReference);
            previous=next;
        }
        return section;
    }

    // Same area closure as the calibrated V candidate. Return unresolved
    // if the required area cannot fit before reaching the actual tile
    // boundary; do not shrink discharge or clamp width to a mesh seam.
    public static Candidate? Solve(Profile profile,long flowRaw,SuefRiverTransverseGeometry.Reference reference)
    {
        if(flowRaw<=0||reference.WidthMicro<=0||reference.DepthMicro<=0||reference.NavigationDepthMicro<=0)
            throw new ArgumentException("Require positive calibrated flow and dimensions.");
        decimal baseline=2m*reference.DepthMicro/reference.WidthMicro;
        var a=Levels(profile.First,baseline);var b=Levels(profile.Second,baseline);
        decimal area=(decimal)reference.WidthMicro*reference.DepthMicro*
            ((decimal)flowRaw/FoundationSpillNavigation.NavigationReferenceFlowRaw)/2m;
        decimal low=0,high=Math.Min(a[^1].Height,b[^1].Height);
        decimal At(decimal depth)=>Wet(a,depth).Area+Wet(b,depth).Area;
        if(At(high)<area)return null;
        for(int i=0;i<128;i++)
        {
            decimal mid=low+(high-low)/2m;
            if(mid==low||mid==high)break;
            if(At(mid)<area)low=mid;else high=mid;
        }
        decimal d=high;
        var section=Section(a,d,reference.NavigationDepthMicro)+Section(b,d,reference.NavigationDepthMicro);
        if(section.EffectiveWidthPico is not >0)return null;
        return new(d,Wet(a,d).Width,Wet(b,d).Width,area/1_000_000m,section);
    }

    // Exact signed lateral footprint at the shoreline station, limited
    // to the solved candidate channel rather than the whole two faces.
    // Natural overlap is a separate diagnostic lower-envelope section;
    // zero overlap here is NOT proof of non-navigability of a carved bed.
    public static IReadOnlyList<FaceContact> ReadShorelineContacts(SuefPreparedFaultWorld world,
        SuefRiverMouthApproach.Terminal terminal,SuefRiverTransverseGeometry.Reference reference)
    {
        var slices=new List<FaceSlice>();
        var profile=ReadProfileCore(world,terminal,3,slices);
        var reach=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        var candidate=Solve(profile,reach.Flow.Raw,reference);
        if(candidate is null)return Array.Empty<FaceContact>();
        decimal baseline=2m*reference.DepthMicro/reference.WidthMicro;
        var first=Levels(profile.First,baseline);
        var second=Levels(profile.Second,baseline);
        (long Footprint,long Overlap) Side(IReadOnlyList<BankPoint> terrain,BankLevel[] bank,long lo,long hi,decimal width)
        {
            long endWidth=checked((long)decimal.Floor(width));
            lo=Math.Max(lo,0);hi=Math.Min(hi,endWidth);
            if(lo>=hi)return (0,0);
            long footprint=0,overlap=0;
            for(int i=1;i<bank.Length;i++)
            {
                var a=bank[i-1];var b=bank[i];
                long start=Math.Max(lo,(long)a.Run),end=Math.Min(hi,(long)b.Run);
                if(start>=end)continue;
                long D(long run)=>checked((long)decimal.Floor(2m*Math.Max(0m,candidate.DepthMicro-
                    (a.Height+(b.Height-a.Height)*(run-a.Run)/(b.Run-a.Run)))));
                // At the shoreline origin, natural water stage equals
                // terrain elevation. Positive lateral rise is dry.
                long N(long run)=>checked((long)decimal.Floor(-2m*(terrain[i-1].RiseRaw+
                    ((decimal)terrain[i].RiseRaw-terrain[i-1].RiseRaw)*(run-a.Run)/(b.Run-a.Run))));
                long d0=D(start),d1=D(end);
                footprint=checked(footprint+SuefGeometricWater.MeasureEffective(end-start,d0,d1,
                    reference.NavigationDepthMicro).EffectiveWidthPico!.Value);
                overlap=checked(overlap+SuefGeometricWater.MeasureEffective(end-start,d0,d1,N(start),N(end),
                    reference.NavigationDepthMicro).EffectiveWidthPico!.Value);
            }
            return (footprint,overlap);
        }
        var result=new List<FaceContact>();
        // At an exceptional collinear face boundary, assign a signed
        // interval once, in canonical face order. Never duplicate the
        // same geometric aperture into two independent source bounds.
        var cuts=slices.SelectMany(s=>new[]{s.First,s.Last}).Append(0L).Distinct().OrderBy(x=>x).ToArray();
        var totals=new Dictionary<int,(long Footprint,long Overlap)>();
        for(int i=1;i<cuts.Length;i++)
        {
            long lo=cuts[i-1],hi=cuts[i];
            var covering=slices.Where(s=>s.First<=lo&&s.Last>=hi).OrderBy(s=>s.Face).ToArray();
            if(covering.Length==0)continue;
            var part=hi<=0?Side(profile.First,first,-hi,-lo,candidate.FirstWidthMicro):
                Side(profile.Second,second,lo,hi,candidate.SecondWidthMicro);
            if(part.Footprint==0)continue;
            int face=covering[0].Face;
            var old=totals.GetValueOrDefault(face);
            totals[face]=(checked(old.Footprint+part.Footprint),checked(old.Overlap+part.Overlap));
        }
        foreach(var row in totals.OrderBy(p=>p.Key))
            result.Add(new(row.Key,row.Value.Footprint,row.Value.Overlap));
        return result.AsReadOnly();
    }

    public static IReadOnlyList<Station> Read(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,
        SuefRiverTransverseGeometry.Reference reference)
    {
        var reach=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        return Array.AsReadOnly(Enumerable.Range(1,3).Select(i=>{
            var profile=ReadProfile(world,terminal,i);
            return new Station(i,profile,Solve(profile,reach.Flow.Raw,reference));
        }).ToArray());
    }
}
