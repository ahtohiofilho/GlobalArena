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
    private readonly record struct RayStation(BigInteger Lambda,BigInteger Den,BigInteger Height);
    public enum SubmergedStatus { ResolvedStation,ShorelineUnresolved,NoDeeperPointInRay,BoundaryUnresolved }
    public sealed record SubmergedReading(SubmergedStatus Status,long TargetDepthSumRaw,
        long CenterDepthSumRaw,long? BoundaryDepthSumRaw,long? SubmergedRunMicro,
        Candidate? CenterSection,Candidate? EndSection,IReadOnlyList<FaceContact> EndContacts)
    {
        internal BigInteger EndLambda {get;init;}
        internal BigInteger EndDenominator {get;init;}
    }

    // Intersect the transverse line with ALL radial seams and outer
    // quarter edges. Project exactly in the center tangent plane using
    // the same coordinate quantization and radius as existing geometry.
    public static Profile ReadProfile(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,int sample)
        =>ReadProfileCore(world,terminal,sample,null);

    private static Profile ReadProfileCore(SuefPreparedFaultWorld world,SuefRiverMouthApproach.Terminal terminal,
        int sample,List<FaceSlice>? slices,RayStation? station=null,V? axis=null,
        SuefRiverTransverseGeometry.Reference? connectedReference=null)
    {
        if(sample is <1 or >3||!terminal.Approach.RequiresContinuation||!terminal.Approach.HasPositiveWater)
            throw new ArgumentException("Require an exposed terminal station.");
        var c=V.From(world.Geometry.GetCell(terminal.Water).Center);
        var v=axis??(V.From(world.Geometry.GetVertex(terminal.Vertex).Position)-c)*4;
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
        BigInteger heightAtRay=(BigInteger)centerRaw*(den-lambda)+(BigInteger)cornerRaw*lambda;
        if(station is { } s){lambda=s.Lambda;den=s.Den;heightAtRay=s.Height;}
        BigInteger target=lambda*vv;
        var origin=new Point(0,0,centerRaw);
        var hits=new SortedDictionary<long,long>{{0,0}};
        var activeHits=hits;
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
            long rise=checked((long)((height*den-d*heightAtRay)/(d*den)));
            // Multiple faces share the exact same intersection. At
            // sub-micro coincidences retain the higher observed rise
            // conservatively; the ray origin is exactly zero.
            faceHits?.Add(run);
            if(run==0)return;
            activeHits[run]=activeHits.TryGetValue(run,out long old)?Math.Max(old,rise):rise;
        }
        StrategicCell Cell(StrategicCellId id)=>world.Topology.Cells[checked((int)id.Value-1)];
        StrategicEdge Edge(StrategicEdgeId id)=>world.Topology.Edges[checked((int)id.Value-1)];
        Point[] Points(StrategicEdgeId id,StrategicCellId cell)
        {
            var edge=Edge(id);
            var u=V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position);
            var w=V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position);
            var bank=world.Relief.Bank(id,cell);
            return Enumerable.Range(0,5).Select(i=>Project(u*(4-i)+w*i-c*4,bank.At(i))).ToArray();
        }
        void ReadCell(StrategicCellId cell,List<FaceSlice>? contactSlices)
        {
            var center=cell==terminal.Water?origin:Project((V.From(world.Geometry.GetCell(cell).Center)-c)*4,
                world.Relief.Center(cell));
            foreach(var id in Cell(cell).IncidentEdgeIds)
            {
                var points=Points(id,cell);
                if(contactSlices is null)
                {
                    for(int i=0;i<5;i++)Cut(center,points[i]);
                    for(int i=0;i<4;i++)Cut(points[i],points[i+1]);
                }
                else
                {
                    var faces=world.WaterGeometry.Tiles[cell].Faces;
                    for(int i=0;i<4;i++)
                    {
                        faceHits=new List<long>(3);
                        Cut(center,points[i]);Cut(center,points[i+1]);Cut(points[i],points[i+1]);
                        if(faceHits.Count>1&&faceHits.Min()<faceHits.Max())
                            contactSlices.Add(new(faces.Single(f=>f.Edge==id&&f.Quarter==i).Index,faceHits.Min(),faceHits.Max()));
                    }
                    faceHits=null;
                }
            }
        }
        Profile ProfileFromHits()
        {
            var first=hits.Where(p=>p.Key<=0).Reverse().Select(p=>new BankPoint(-p.Key,p.Value)).ToArray();
            var second=hits.Where(p=>p.Key>=0).Select(p=>new BankPoint(p.Key,p.Value)).ToArray();
            if(first.Length<2||second.Length<2)throw new InvalidOperationException("Incomplete transverse profile.");
            return new(Array.AsReadOnly(first),Array.AsReadOnly(second));
        }
        ReadCell(terminal.Water,slices);
        if(connectedReference is { } reference)
        {
            if(station.HasValue||axis.HasValue||slices is not null)
                throw new ArgumentException("Connected banks are a separate exposed-section experiment.");
            long flow=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link).Flow.Raw;
            var firstCell=terminal.Water;var secondCell=terminal.Water;
            var visitedFirst=new HashSet<StrategicCellId>{terminal.Water};
            var visitedSecond=new HashSet<StrategicCellId>{terminal.Water};
            // Extend only when the unchanged physical area cannot fit.
            // At each end, require an actual shared, unsplit edge at the
            // terminal cross-section coordinate and matching bank height.
            // Stop at a fault, ambiguous corner, projection overlap or
            // exhaustion of connected terrain, never extrapolate a bank.
            bool Extend(ref StrategicCellId at,HashSet<StrategicCellId> visited,bool negative)
            {
                var boundary=negative?hits.First():hits.Last();
                var current=at;
                var candidates=new List<(StrategicCellId Cell,SortedDictionary<long,long> Profile)>();
                foreach(var id in Cell(current).IncidentEdgeIds)
                {
                    if(world.Relief.IsSplit(id))continue;
                    var next=Edge(id).IncidentCellIds.Single(cell=>cell!=current);
                    if(visited.Contains(next))continue;
                    activeHits=new();
                    var shared=Points(id,at);
                    for(int i=0;i<4;i++)Cut(shared[i],shared[i+1]);
                    // A collinear boundary has no unique crossing.
                    if(activeHits.Count!=1||!activeHits.TryGetValue(boundary.Key,out long rise)||rise!=boundary.Value)
                        continue;
                    activeHits=new();
                    ReadCell(next,null);
                    if(activeHits.Count<2)continue;
                    var entry=negative?activeHits.Last():activeHits.First();
                    if(entry.Key!=boundary.Key||entry.Value!=boundary.Value)continue;
                    if(negative?activeHits.First().Key>=boundary.Key:activeHits.Last().Key<=boundary.Key)continue;
                    candidates.Add((next,activeHits));
                }
                activeHits=hits;
                if(candidates.Count!=1)return false;
                var selected=candidates[0];
                foreach(var point in selected.Profile)
                    if(negative?point.Key<boundary.Key:point.Key>boundary.Key)
                        hits.Add(point.Key,point.Value);
                at=selected.Cell;
                visited.Add(at);
                return true;
            }
            while(Solve(ProfileFromHits(),flow,reference) is null)
            {
                bool left=Extend(ref firstCell,visitedFirst,true);
                bool right=Extend(ref secondCell,visitedSecond,false);
                if(!left&&!right)break;
            }
        }
        return ProfileFromHits();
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
        return ReadContacts(profile,slices,candidate,reference,0m);
    }

    private static IReadOnlyList<FaceContact> ReadContacts(Profile profile,List<FaceSlice> slices,
        Candidate candidate,SuefRiverTransverseGeometry.Reference reference,decimal originDepthSumRaw)
    {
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
                // Natural depth uses the actual ray station stage,
                // not the candidate's proposed incised depth.
                long N(long run)=>checked((long)decimal.Floor(originDepthSumRaw-2m*(terrain[i-1].RiseRaw+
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

    // Follow the existing downstream ray without selecting an outlet
    // by trade cost. Locate the first point where natural centerline
    // depth meets the shoreline candidate depth. Within this tile the
    // two longitudinal legs are planar and the search is analytic.
    // This is a candidate endpoint, NOT proof of a continuous bed or
    // permission to excavate the whole route to that point.
    public static SubmergedReading ReadSubmerged(SuefPreparedFaultWorld world,
        SuefRiverMouthApproach.Terminal terminal,SuefRiverTransverseGeometry.Reference reference)
    {
        var approach=terminal.Approach;
        if(!approach.RequiresContinuation||!approach.HasPositiveWater)
            throw new ArgumentException("Require exposed mouth and positive wet interval.");
        var reach=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        long stage=world.WaterGeometry.Tiles[terminal.Water].LevelSumRaw;
        long centerDepth=approach.CenterDepthSumRaw;
        var shoreline=Solve(ReadProfile(world,terminal,3),reach.Flow.Raw,reference);
        SubmergedReading Missing(SubmergedStatus status,long target=0,long? boundary=null,Candidate? center=null)
            =>new(status,target,centerDepth,boundary,null,center,null,Array.Empty<FaceContact>());
        if(shoreline is null)return Missing(SubmergedStatus.ShorelineUnresolved);
        long target=checked((long)decimal.Ceiling(2m*shoreline.DepthMicro));
        BigInteger dry=-(BigInteger)approach.CornerDepthSumRaw;
        BigInteger radialDen=dry+centerDepth;
        BigInteger lambda,den;
        long? boundaryDepth=null;Candidate? centerSection=null;
        if(centerDepth>=target)
        {
            lambda=centerDepth-target;den=radialDen;
        }
        else
        {
            // Continue in the same tangent-plane direction beyond the
            // center to the first opposite outer quarter edge. Do not
            // turn toward a profitable or arbitrarily selected outlet.
            var c=V.From(world.Geometry.GetCell(terminal.Water).Center);
            var v=(V.From(world.Geometry.GetVertex(terminal.Vertex).Position)-c)*4;
            BigInteger norm=c.Dot(c);
            BigInteger Dot(V a,V b)=>a.Dot(b)*norm-a.Dot(c)*b.Dot(c);
            BigInteger vv=Dot(v,v);
            BigInteger bx=0,bh=0,bd=1;
            Point Project(V q,long h)=>new(Dot(v,q),c.Dot(v.Cross(q)),h);
            void Hit(Point a,Point b)
            {
                if(a.Y.IsZero)Take(a.X,a.Height,1);
                if(b.Y.IsZero)Take(b.X,b.Height,1);
                if(a.Y.Sign*b.Y.Sign>=0)return;
                BigInteger d=BigInteger.Abs(a.Y)+BigInteger.Abs(b.Y);
                BigInteger t=BigInteger.Abs(a.Y);
                Take(a.X*(d-t)+b.X*t,(BigInteger)a.Height*(d-t)+(BigInteger)b.Height*t,d);
            }
            void Take(BigInteger x,BigInteger h,BigInteger d)
            {
                if(x>=0)return;
                if(bx.IsZero||x*bd>bx*d){bx=x;bh=h;bd=d;}
            }
            var tile=world.Topology.Cells[checked((int)terminal.Water.Value-1)];
            foreach(var id in tile.IncidentEdgeIds)
            {
                var e=world.Topology.Edges[checked((int)id.Value-1)];
                var u=V.From(world.Geometry.GetVertex(e.IncidentVertexIds[0]).Position);
                var w=V.From(world.Geometry.GetVertex(e.IncidentVertexIds[1]).Position);
                var bank=world.Relief.Bank(id,terminal.Water);
                var points=Enumerable.Range(0,5).Select(i=>Project(u*(4-i)+w*i-c*4,bank.At(i))).ToArray();
                for(int i=0;i<4;i++)Hit(points[i],points[i+1]);
            }
            if(bx.IsZero)return Missing(SubmergedStatus.BoundaryUnresolved,target);
            BigInteger depthNumerator=(BigInteger)stage*bd-2*bh;
            boundaryDepth=checked((long)(depthNumerator/bd));
            var centerStation=new RayStation(0,1,world.Relief.Center(terminal.Water));
            centerSection=Solve(ReadProfileCore(world,terminal,3,null,centerStation),reach.Flow.Raw,reference);
            if(depthNumerator<=(BigInteger)target*bd)
                return Missing(SubmergedStatus.NoDeeperPointInRay,target,boundaryDepth,centerSection);
            lambda=bx*(target-centerDepth);
            den=vv*(depthNumerator-(BigInteger)centerDepth*bd);
        }
        // Preserve exact stage even for half-raw depth targets.
        var station=new RayStation(2*lambda,2*den,(stage-(BigInteger)target)*den);
        var slices=new List<FaceSlice>();
        var profile=ReadProfileCore(world,terminal,3,slices,station);
        var end=Solve(profile,reach.Flow.Raw,reference);
        if(end is null)return Missing(SubmergedStatus.BoundaryUnresolved,target,boundaryDepth,centerSection);
        var contacts=ReadContacts(profile,slices,end,reference,target);
        BigInteger run=(BigInteger)approach.RadialRunMicro*(centerDepth*den-lambda*radialDen)/(radialDen*den);
        return new(SubmergedStatus.ResolvedStation,target,centerDepth,boundaryDepth,checked((long)run),
            centerSection,end,contacts){EndLambda=lambda,EndDenominator=den};
    }

    public readonly record struct DescentRay(StrategicEdgeId Edge,int Sample,long RunMicro,long DepthSumRaw);
    public enum DescentStatus { ResolvedStation,NoDescendingRay,DepthNotReached,SectionUnresolved }
    public sealed record DescentReading(DescentStatus Status,DescentRay? Ray,long? SubmergedRunMicro,
        Candidate? TurnSection,Candidate? EndSection,IReadOnlyList<FaceContact> EndContacts);

    // Discrete natural slope on the existing center-to-quarter rays.
    // Do not filter on target depth, water-border admission or price.
    // The steepest sampled downhill direction may itself be insufficient.
    public static DescentRay? SteepestDescent(long centerDepthSumRaw,IEnumerable<DescentRay> rays)
    {
        DescentRay? best=null;
        foreach(var ray in rays.OrderBy(r=>r.Edge.Value).ThenBy(r=>r.Sample))
        {
            if(!ray.Edge.IsValid||ray.Sample is <0 or >4||ray.RunMicro<=0)
                throw new ArgumentException("Invalid sampled radial leg.");
            BigInteger drop=(BigInteger)ray.DepthSumRaw-centerDepthSumRaw;
            if(drop<=0)continue;
            if(best is not { } old||drop*old.RunMicro>((BigInteger)old.DepthSumRaw-centerDepthSumRaw)*ray.RunMicro)
                best=ray;
        }
        return best;
    }

    public static DescentReading ReadDescent(SuefPreparedFaultWorld world,
        SuefRiverMouthApproach.Terminal terminal,SuefRiverTransverseGeometry.Reference reference,
        SubmergedReading straight)
    {
        if(straight.Status!=SubmergedStatus.NoDeeperPointInRay)
            throw new ArgumentException("Only evaluate fallback after the straight ray fails its depth target.");
        long stage=world.WaterGeometry.Tiles[terminal.Water].LevelSumRaw;
        long centerDepth=terminal.Approach.CenterDepthSumRaw;
        long target=straight.TargetDepthSumRaw;
        if(centerDepth<=0||target<=centerDepth||straight.CenterDepthSumRaw!=centerDepth)
            throw new ArgumentException("Require actual shallow submerged center.");
        var center=world.Geometry.GetCell(terminal.Water).Center;
        var tile=world.Topology.Cells[checked((int)terminal.Water.Value-1)];
        var rays=new List<DescentRay>();
        foreach(var id in tile.IncidentEdgeIds)
        {
            var e=world.Topology.Edges[checked((int)id.Value-1)];
            var u=world.Geometry.GetVertex(e.IncidentVertexIds[0]).Position;
            var v=world.Geometry.GetVertex(e.IncidentVertexIds[1]).Position;
            var bank=world.Relief.Bank(id,terminal.Water);
            for(int i=0;i<=4;i++)
                rays.Add(new(id,i,SuefGeometricCrossing.RadialRunMicro(center,u,v,i),checked(stage-2L*bank.At(i))));
        }
        DescentReading Missing(DescentStatus status,DescentRay? ray=null,Candidate? turn=null)
            =>new(status,ray,null,turn,null,Array.Empty<FaceContact>());
        var selected=SteepestDescent(centerDepth,rays);
        if(selected is not { } chosen)return Missing(DescentStatus.NoDescendingRay);
        if(chosen.DepthSumRaw<=target)return Missing(DescentStatus.DepthNotReached,chosen);
        var edge=world.Topology.Edges[checked((int)chosen.Edge.Value-1)];
        var axis=V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position)*(4-chosen.Sample)+
            V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position)*chosen.Sample-V.From(center)*4;
        var flow=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link).Flow.Raw;
        var turn=Solve(ReadProfileCore(world,terminal,3,null,new RayStation(0,1,world.Relief.Center(terminal.Water)),axis),flow,reference);
        if(turn is null)return Missing(DescentStatus.SectionUnresolved,chosen);
        BigInteger numerator=(BigInteger)target-centerDepth,denominator=(BigInteger)chosen.DepthSumRaw-centerDepth;
        var station=new RayStation(2*numerator,2*denominator,(stage-(BigInteger)target)*denominator);
        var slices=new List<FaceSlice>();
        var profile=ReadProfileCore(world,terminal,3,slices,station,axis);
        var end=Solve(profile,flow,reference);
        if(end is null)return Missing(DescentStatus.SectionUnresolved,chosen,turn);
        BigInteger radialDen=-(BigInteger)terminal.Approach.CornerDepthSumRaw+centerDepth;
        BigInteger run=((BigInteger)terminal.Approach.RadialRunMicro*centerDepth*denominator+
            (BigInteger)chosen.RunMicro*numerator*radialDen)/(radialDen*denominator);
        return new(DescentStatus.ResolvedStation,chosen,checked((long)run),turn,end,
            ReadContacts(profile,slices,end,reference,target));
    }

    public enum StripStatus { Resolved,OutsidePilot,EndpointNotMerged,BoundaryContact,SectionUnresolved }
    public sealed record StripReading(StripStatus Status,SuefGeometricWater.Tile? Tile,
        long? AdditionalEffectivePico,int ChangedSeams,long? CandidateWidthPico);

    // Extend the constant shoreline profile over the already resolved
    // natural path. Straight segments may cross the center; a turn uses
    // two intersecting strips whose depth union is measured once.
    // This is a conditional overlay, not a certified bend aperture.
    public static StripReading ReadStraightStrip(SuefPreparedFaultWorld world,
        SuefRiverMouthApproach.Terminal terminal,SuefRiverTransverseGeometry.Reference reference,
        SubmergedReading submerged)
        =>ReadChannelStrip(world,terminal,reference,submerged,null);

    public static StripReading ReadChannelStrip(SuefPreparedFaultWorld world,
        SuefRiverMouthApproach.Terminal terminal,SuefRiverTransverseGeometry.Reference reference,
        SubmergedReading submerged,DescentReading? descent)
    {
        StripReading Missing(StripStatus status,long? width=null)=>new(status,null,null,0,width);
        var approach=terminal.Approach;
        bool turning=submerged.Status==SubmergedStatus.NoDeeperPointInRay&&
            descent?.Status==DescentStatus.ResolvedStation;
        if(!turning&&(submerged.Status!=SubmergedStatus.ResolvedStation||
            submerged.SubmergedRunMicro is not >0))
            return Missing(StripStatus.OutsidePilot);
        var tile=world.WaterGeometry.Tiles[terminal.Water];
        if(!tile.Open)return Missing(StripStatus.OutsidePilot);
        var profile=ReadProfile(world,terminal,3);
        var flow=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link).Flow.Raw;
        var candidate=Solve(profile,flow,reference);
        if(candidate is null)return Missing(StripStatus.SectionUnresolved);
        decimal baseline=2m*reference.DepthMicro/reference.WidthMicro;
        var knots=new List<SuefSubmergedChannelCut.Knot>();
        long D(decimal height)=>checked((long)decimal.Floor(2m*Math.Max(0m,candidate.DepthMicro-height)));
        void Side(IReadOnlyList<BankPoint> terrain,decimal width,int sign)
        {
            long limit=checked((long)decimal.Floor(width));
            if(limit<=0)return;
            foreach(var p in Levels(terrain,baseline))
                if(p.Run>0&&p.Run<limit)
                    knots.Add(new(sign*(long)p.Run,D(p.Height)));
            // Inward quantization by less than one existing width unit.
            knots.Add(new(sign*limit,0));
        }
        Side(profile.First,candidate.FirstWidthMicro,-1);
        Side(profile.Second,candidate.SecondWidthMicro,1);
        knots.Add(new(0,D(0)));
        var ordered=knots.OrderBy(k=>k.OffsetMicro).ToArray();
        if(ordered.Length<3||ordered[0].OffsetMicro>=0||ordered[^1].OffsetMicro<=0)
            return Missing(StripStatus.SectionUnresolved);
        BigInteger dry=-(BigInteger)approach.CornerDepthSumRaw;
        BigInteger den=dry+approach.CenterDepthSumRaw;
        long stage=tile.LevelSumRaw;
        var c=V.From(world.Geometry.GetCell(terminal.Water).Center);
        var v=(V.From(world.Geometry.GetVertex(terminal.Vertex).Position)-c)*4;
        // Ratio is bounded in a single tile; fixed-point division
        // avoids overflow converting the unbounded rational operands.
        static decimal Ratio(BigInteger n,BigInteger d)
        {
            BigInteger precision=1_000_000_000;
            return (decimal)(n*precision/d)/(decimal)precision;
        }
        decimal shore=(decimal)approach.RadialRunMicro*approach.CenterDepthSumRaw/(decimal)den;
        var segments=new List<(V Axis,long Run,SuefSubmergedChannelCut.Strip Strip)>();
        Profile endpoint;
        SuefSubmergedChannelCut.Strip endpointStrip;
        if(turning)
        {
            var ray=descent!.Ray!.Value;
            var edge=world.Topology.Edges[checked((int)ray.Edge.Value-1)];
            var outgoing=V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position)*(4-ray.Sample)+
                V.From(world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position)*ray.Sample-c*4;
            BigInteger n=(BigInteger)submerged.TargetDepthSumRaw-approach.CenterDepthSumRaw;
            BigInteger d=(BigInteger)ray.DepthSumRaw-approach.CenterDepthSumRaw;
            if(n<=0||n>=d||descent.TurnSection is null||submerged.CenterSection is null)
                return Missing(StripStatus.SectionUnresolved);
            // The incoming axis points upstream, the outgoing axis
            // downstream. Reflect offsets to preserve the same banks
            // relative to direction of flow.
            var reflected=ordered.Reverse().Select(k=>k with {OffsetMicro=-k.OffsetMicro}).ToArray();
            endpoint=ReadProfileCore(world,terminal,3,null,
                new RayStation(2*n,2*d,(stage-(BigInteger)submerged.TargetDepthSumRaw)*d),outgoing);
            endpointStrip=new(0,Ratio((BigInteger)ray.RunMicro*n,d),Array.AsReadOnly(reflected));
            segments.Add((v,approach.RadialRunMicro,new(0,shore,Array.AsReadOnly(ordered))));
            segments.Add((outgoing,ray.RunMicro,endpointStrip));
        }
        else
        {
            BigInteger n=submerged.EndLambda,d=submerged.EndDenominator;
            if(d<=0||(n<0&&submerged.CenterSection is null))return Missing(StripStatus.SectionUnresolved);
            endpoint=ReadProfileCore(world,terminal,3,null,
                new RayStation(2*n,2*d,(stage-(BigInteger)submerged.TargetDepthSumRaw)*d));
            // Retain exact original first-leg decimal convention.
            decimal start=n>=0?(decimal)approach.RadialRunMicro*(decimal)n/(decimal)d:
                Ratio((BigInteger)approach.RadialRunMicro*n,d);
            endpointStrip=new(start,shore,Array.AsReadOnly(ordered));
            segments.Add((v,approach.RadialRunMicro,endpointStrip));
        }
        foreach(var segment in segments)segment.Strip.Validate();
        var endKnots=endpointStrip.Profile;
        // At the downstream end the *same* strip must fit the natural
        // water pointwise, not merely have an equal integrated width.
        bool Merges(IReadOnlyList<BankPoint> terrain,long width,int sign)
        {
            if(terrain[^1].RunMicro<width)return false;
            var checks=terrain.Select(p=>p.RunMicro).Concat(endKnots.Select(k=>sign*k.OffsetMicro))
                .Where(x=>x>=0&&x<=width).Append(width).Distinct();
            foreach(long x in checks)
            {
                int i=1;while(terrain[i].RunMicro<x)i++;
                var a=terrain[i-1];var b=terrain[i];
                decimal rise=a.RiseRaw+((decimal)b.RiseRaw-a.RiseRaw)*(x-a.RunMicro)/(b.RunMicro-a.RunMicro);
                if(submerged.TargetDepthSumRaw-2m*rise<endpointStrip.Depth(sign*x))return false;
            }
            return true;
        }
        long stripWidth=0;
        for(int i=1;i<ordered.Length;i++)
            stripWidth=checked(stripWidth+SuefGeometricWater.MeasureEffective(
                ordered[i].OffsetMicro-ordered[i-1].OffsetMicro,ordered[i-1].DepthSumRaw,
                ordered[i].DepthSumRaw,reference.NavigationDepthMicro).EffectiveWidthPico!.Value);
        long widthPico=Math.Min(stripWidth,candidate.Section.EffectiveWidthPico!.Value);
        if(widthPico<=0)return Missing(StripStatus.SectionUnresolved);
        if(!Merges(endpoint.First,-endKnots[0].OffsetMicro,-1)||
            !Merges(endpoint.Second,endKnots[^1].OffsetMicro,1))
            return Missing(StripStatus.EndpointNotMerged,widthPico);

        if(submerged.CenterSection is { } incoming)
            widthPico=Math.Min(widthPico,incoming.Section.EffectiveWidthPico!.Value);
        if(turning)
            widthPico=Math.Min(widthPico,descent!.TurnSection!.Section.EffectiveWidthPico!.Value);
        BigInteger norm=c.Dot(c);
        BigInteger Dot(V a,V b)=>a.Dot(b)*norm-a.Dot(c)*b.Dot(c);
        BigInteger scale=(BigInteger)480*SuefGeometricCrossing.Scale;
        BigInteger unit=(BigInteger)44*SuefGeometricProductiveArea.CoordinateScale;
        SuefSubmergedChannelCut.Point Project(V q,long height,V axis,long run)
        {
            BigInteger vv=Dot(axis,axis);
            BigInteger y=c.Dot(axis.Cross(q));
            BigInteger square=y*y*scale*scale/(vv*unit*unit);
            long offset=checked((long)Math.Sqrt((double)square));
            while((BigInteger)(offset+1)*(offset+1)<=square)offset++;
            while((BigInteger)offset*offset>square)offset--;
            decimal along=Ratio(Dot(axis,q)*run,vv);
            return new(along,offset*y.Sign,checked(stage-2L*height));
        }
        SuefSubmergedChannelCut.Reading Measure(V a,long ha,V b,long hb,long run)
        {
            var projections=segments.Select(s=>new SuefSubmergedChannelCut.Projection(s.Strip,
                Project(a,ha,s.Axis,s.Run),Project(b,hb,s.Axis,s.Run))).ToArray();
            return SuefSubmergedChannelCut.MeasureUnion(projections,run,reference.NavigationDepthMicro);
        }
        var byFaces=new Dictionary<(int,int),long>();
        var pending=new Dictionary<(ulong,ulong,int),(int Face,long Gain)>();
        var geometry=world.Topology.Cells[checked((int)terminal.Water.Value-1)];
        foreach(var id in geometry.IncidentEdgeIds)
        {
            var edge=world.Topology.Edges[checked((int)id.Value-1)];
            var u=world.Geometry.GetVertex(edge.IncidentVertexIds[0]).Position;
            var w=world.Geometry.GetVertex(edge.IncidentVertexIds[1]).Position;
            var qu=V.From(u);var qw=V.From(w);
            var bank=world.Relief.Bank(id,terminal.Water);
            var points=Enumerable.Range(0,5).Select(i=>qu*(4-i)+qw*i-c*4).ToArray();
            long chord=SuefGeometricCrossing.EdgeChordMicro(u,w);
            var gains=new long[5];
            for(int i=0;i<5;i++)
                gains[i]=Measure(c-c,world.Relief.Center(terminal.Water),points[i],bank.At(i),
                    SuefGeometricCrossing.RadialRunMicro(world.Geometry.GetCell(terminal.Water).Center,u,w,i)).AdditionalEffectivePico;
            for(int i=0;i<4;i++)
            {
                // This pilot cannot modify an outer edge, even where
                // it is already wet; no unpaired cross-tile incision.
                long quarter=chord*(i+1)/4-chord*i/4;
                if(Measure(points[i],bank.At(i),points[i+1],bank.At(i+1),quarter).IntersectsChannel)
                    return Missing(StripStatus.BoundaryContact,widthPico);
                int face=tile.Faces.Single(f=>f.Edge==id&&f.Quarter==i).Index;
                void Link(int j)
                {
                    (ulong,ulong,int) key=j==0?(edge.IncidentVertexIds[0].Value,0UL,0):
                        j==4?(edge.IncidentVertexIds[1].Value,0UL,0):(0UL,id.Value,j);
                    if(pending.Remove(key,out var previous))
                        byFaces.Add((Math.Min(previous.Face,face),Math.Max(previous.Face,face)),
                            Math.Min(previous.Gain,gains[j]));
                    else pending.Add(key,(face,gains[j]));
                }
                Link(i);Link(i+1);
            }
        }
        if(pending.Count!=0||byFaces.Count!=tile.Seams.Count)
            throw new InvalidOperationException("Incomplete submerged strip seam projection.");
        long total=0;int changed=0;
        var seams=tile.Seams.Select(s=>{
            long gain=byFaces[(Math.Min(s.First,s.Second),Math.Max(s.First,s.Second))];
            if(gain==0)return s;
            changed++;total=checked(total+gain);
            long effective=checked(s.Cut.EffectiveWidthPico!.Value+gain);
            // Only this detached effective-width overlay is consumed.
            // Width/area/depth remain the original natural measurements.
            return s with {Cut=s.Cut with {EffectiveWidthPico=effective}};
        }).ToArray();
        return new(StripStatus.Resolved,tile with {Seams=Array.AsReadOnly(seams)},total,changed,widthPico);
    }

    // Detached cross-tile bank experiment. Preserve every original
    // station and its calibration; only unresolved sections can expand.
    // No changes to operational river profiles or natural ocean contacts.
    public static IReadOnlyList<Station> ReadConnectedBanks(SuefPreparedFaultWorld world,
        SuefRiverMouthApproach.Terminal terminal,SuefRiverTransverseGeometry.Reference reference)
    {
        var reach=world.Rivers.Rivers.Single(r=>r.Flow.Link==terminal.Link);
        return Array.AsReadOnly(Read(world,terminal,reference).Select(station=>{
            if(station.Incision is not null)return station;
            var profile=ReadProfileCore(world,terminal,station.Index,null,connectedReference:reference);
            return new Station(station.Index,profile,Solve(profile,reach.Flow.Raw,reference));
        }).ToArray());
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
