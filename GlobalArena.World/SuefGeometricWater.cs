using System.Collections.ObjectModel;

namespace GlobalArena.World;

/// <summary>Hydraulic geometry of the displayed piecewise planar fan.
/// Lengths are micro GA units; depth is in doubled raw height units
/// (preserves half-raw lake stages). AreaMicro is section area in
/// millionths of a square GA unit. Not a vessel or cargo capacity law.</summary>
public static class SuefGeometricWater
{
    public const long EffectiveScale=1_000_000_000_000L;
    public const long PicoPerMicro=1_000_000L;

    public readonly record struct Section(long WidthMicro,long MaximumDepthSumRaw,long AreaMicro)
    {
        // Only populated by an explicitly calibrated depth-weighted
        // reading. Physical width, depth and area remain independent.
        public long? EffectiveWidthMicro {get;init;}
        // Preserve the integral before micro-width flooring. Legacy
        // micro evidence stays available; never infer pico from it.
        public long? EffectiveWidthPico {get;init;}
        public static Section operator +(Section a,Section b)=>new(checked(a.WidthMicro+b.WidthMicro),
            Math.Max(a.MaximumDepthSumRaw,b.MaximumDepthSumRaw),checked(a.AreaMicro+b.AreaMicro))
            {EffectiveWidthMicro=a.EffectiveWidthMicro.HasValue||b.EffectiveWidthMicro.HasValue?
                checked((a.EffectiveWidthMicro??0L)+(b.EffectiveWidthMicro??0L)):null,
                EffectiveWidthPico=a.EffectiveWidthPico.HasValue||b.EffectiveWidthPico.HasValue?
                    checked((a.EffectiveWidthPico??0L)+(b.EffectiveWidthPico??0L)):null};
    }

    // Deterministic decimal logarithm for the analytic integral of the
    // depth response along a linear segment. Range reduction ensures
    // |t|<=1/3 in the atanh series, with no platform Math.Log dependency.
    private static decimal LogSeries(decimal x,bool optimize=false)
    {
        decimal t=(x-1m)/(x+1m),square=t*t,term=t,sum=t;
        for(int i=3;i<=61;i+=2)
        {
            term*=square;
            // Once the rounded decimal term is zero, all subsequent
            // products are exactly zero in the original arithmetic.
            if(optimize&&term==0m)break;
            sum+=term/i;
        }
        return 2m*sum;
    }
    private static readonly decimal Ln2=LogSeries(2m);
    private static decimal LogRatio(decimal ratio,bool optimize)
    {
        int powers=0;
        while(ratio>2m){ratio/=2m;powers++;}
        return powers*Ln2+LogSeries(ratio,optimize);
    }

    // Average of d/(d+d0) on a linear wet interval. Depths and d0
    // use the same doubled raw units. For shallow sections use the
    // midpoint series to avoid subtracting nearly equal logarithms.
    private static decimal MeanDepthResponse(decimal a,decimal b,decimal d0,bool optimize)
    {
        decimal lo=Math.Min(a,b),hi=Math.Max(a,b);
        if(lo==hi)return lo/(lo+d0);
        decimal mean=(lo+hi)/2m;
        decimal t=(hi-lo)/(lo+hi+2m*d0);
        if(t<=0.25m)
        {
            decimal square=t*t,term=square,excess=0m;
            for(int i=3;i<=49;i+=2)
            {
                if(optimize&&term==0m)break;
                excess+=term/i;term*=square;
            }
            return Math.Clamp((mean-d0*excess)/(mean+d0),0m,1m);
        }
        return Math.Clamp(1m-d0*LogRatio((hi+d0)/(lo+d0),optimize)/(hi-lo),0m,1m);
    }

    // Integrate the positive part of the lower envelope of the two
    // linear depth profiles. Single-bank cuts use the same profile twice.
    // Breakpoints include the bank intersection and both waterline
    // crossings. An isolated point at datum has zero passage width.
    public static Section Measure(long lengthMicro,long a0,long a1,long b0,long b1)
        =>MeasureCore(lengthMicro,a0,a1,b0,b1,null);

    public static Section MeasureEffective(long lengthMicro,long a0,long a1,long b0,long b1,long depthReferenceMicro)
    {
        if(depthReferenceMicro<=0)throw new ArgumentOutOfRangeException(nameof(depthReferenceMicro));
        return MeasureCore(lengthMicro,a0,a1,b0,b1,depthReferenceMicro);
    }

    // At most three interior roots plus the two endpoints. Insert
    // in ascending decimal order, exactly matching SortedSet's
    // comparison/deduplication without nodes or a copied array.
    private static void InsertZero(Span<decimal> cuts,ref int count,decimal x,decimal y)
    {
        if(!((x<0m&&y>0m)||(x>0m&&y<0m)))return;
        decimal root=x/(x-y);
        int i=0;
        while(i<count&&cuts[i]<root)i++;
        if(i<count&&cuts[i]==root)return;
        for(int j=count;j>i;j--)cuts[j]=cuts[j-1];
        cuts[i]=root;count++;
    }

    private static Section MeasureCore(long lengthMicro,long a0,long a1,long b0,long b1,long? depthReferenceMicro,bool optimize=true)
    {
        if(lengthMicro<=0)throw new ArgumentOutOfRangeException(nameof(lengthMicro));
        Span<decimal> fs=stackalloc decimal[5];
        fs[0]=0m;fs[1]=1m;int count=2;
        InsertZero(fs,ref count,a0,a1);InsertZero(fs,ref count,b0,b1);
        InsertZero(fs,ref count,(decimal)a0-b0,(decimal)a1-b1);
        decimal D(decimal t)=>Math.Max(0m,Math.Min(a0+((decimal)a1-a0)*t,b0+((decimal)b1-b0)*t));
        decimal width=0m,integral=0m,maximum=0m,effective=0m;
        for(int i=0;i+1<count;i++)
        {
            decimal f=fs[i],g=fs[i+1],l=D(f),h=D(g);
            if(D((f+g)/2m)<=0m)continue;
            width+=g-f;integral+=(g-f)*(l+h)/2m;
            if(depthReferenceMicro is { } d0)effective+=(g-f)*MeanDepthResponse(l,h,2m*d0,optimize);
            maximum=Math.Max(maximum,Math.Max(l,h));
        }
        return new(checked((long)decimal.Floor(lengthMicro*width)),
            checked((long)decimal.Floor(maximum)),
            checked((long)decimal.Floor(lengthMicro*integral/(2m*SuefGeometricTerrain.HeightRawPerUnit))))
            {EffectiveWidthMicro=depthReferenceMicro.HasValue?
                checked((long)decimal.Floor(lengthMicro*Math.Min(width,effective))):null,
                EffectiveWidthPico=depthReferenceMicro.HasValue?
                    checked((long)decimal.Floor(lengthMicro*Math.Min(width,effective)*PicoPerMicro)):null};
    }

    public static Section Measure(long lengthMicro,long depth0,long depth1)
        =>Measure(lengthMicro,depth0,depth1,depth0,depth1);

    public static Section MeasureEffective(long lengthMicro,long depth0,long depth1,long depthReferenceMicro)
        =>MeasureEffective(lengthMicro,depth0,depth1,depth0,depth1,depthReferenceMicro);

    public sealed record Face(int Index,StrategicEdgeId Edge,int Quarter,Section Outer);
    public sealed record Seam(int First,int Second,Section Cut);
    public sealed record Border(StrategicEdgeId Edge,StrategicCellId First,StrategicCellId Second,
        bool EqualDatum,bool BothOpen,long FullWidthMicro,IReadOnlyList<Section> Quarters)
    {
        public Section Wet=>Quarters.Aggregate(default(Section),(sum,s)=>sum+s);
        public bool DirectPassage=>EqualDatum&&BothOpen&&Wet.WidthMicro>0;
    }

    public sealed record Tile(StrategicCellId Cell,long LevelSumRaw,bool Open,
        IReadOnlyList<Face> Faces,IReadOnlyList<Seam> Seams)
    {
        // The existing pair-specific max-flow width now has a physical
        // decomposition. A channel is an ordered path of actual faces,
        // with a positive flow of width and no repeated face or seam.
        public long CorridorWidthMicro(StrategicEdgeId entry,IReadOnlyList<Section> entrance,
            StrategicEdgeId exit,IReadOnlyList<Section> departure)
            =>Corridor(entry,entrance,exit,departure).WidthMicro;

        public Transit Corridor(StrategicEdgeId entry,IReadOnlyList<Section> entrance,
            StrategicEdgeId exit,IReadOnlyList<Section> departure)
            =>CorridorCore(entry,entrance,exit,departure,0);

        // Same physical graph; capacities now represent effective width,
        // and the returned WidthMicro is its max-flow/min-cut value.
        public Transit EffectiveCorridor(StrategicEdgeId entry,IReadOnlyList<Section> entrance,
            StrategicEdgeId exit,IReadOnlyList<Section> departure)
            =>CorridorCore(entry,entrance,exit,departure,1);

        public Transit PreciseEffectiveCorridor(StrategicEdgeId entry,IReadOnlyList<Section> entrance,
            StrategicEdgeId exit,IReadOnlyList<Section> departure)
            =>CorridorCore(entry,entrance,exit,departure,2);

        private Transit CorridorCore(StrategicEdgeId entry,IReadOnlyList<Section> entrance,
            StrategicEdgeId exit,IReadOnlyList<Section> departure,int precision)
        {
            long scale=precision==2?EffectiveScale:1_000_000L;
            long Width(Section s)=>precision switch
            {
                0=>s.WidthMicro,
                1=>s.EffectiveWidthMicro??throw new ArgumentException("Require calibrated cut."),
                2=>s.EffectiveWidthPico??throw new ArgumentException("Require precise calibrated cut."),
                _=>throw new ArgumentOutOfRangeException(nameof(precision))
            };
            if(!entry.IsValid||!exit.IsValid||entry==exit||entrance.Count!=4||departure.Count!=4)
                throw new ArgumentException("Require distinct four-quarter contacts.");
            if(!Faces.Any(f=>f.Edge==entry)||!Faces.Any(f=>f.Edge==exit))
                throw new ArgumentException("Require incident contacts.");
            // Solve once in canonical border order. Reverse exactly the
            // same paths for counterflow, not an independent tie break.
            if(entry.Value>exit.Value)
                return CorridorCore(exit,departure,entry,entrance,precision).Reverse();
            if(!Open)return new(Cell,entry,exit,0,Array.Empty<Channel>()){WidthScale=scale};
            int n=Faces.Count+2,source=n-2,sink=n-1;
            var initial=new long[n,n];
            foreach(var s in Seams)
                initial[s.First,s.Second]=initial[s.Second,s.First]=Width(s.Cut);
            foreach(var f in Faces)
            {
                if(f.Edge==entry)initial[source,f.Index]=Math.Min(Width(f.Outer),Width(entrance[f.Quarter]));
                if(f.Edge==exit)initial[f.Index,sink]=Math.Min(Width(f.Outer),Width(departure[f.Quarter]));
            }
            var residual=(long[,])initial.Clone();
            var parent=new int[n];
            bool Path(long[,] capacities)
            {
                Array.Fill(parent,-1);parent[source]=source;
                var queue=new Queue<int>();queue.Enqueue(source);
                while(queue.TryDequeue(out int u)&&parent[sink]<0)
                    for(int v=0;v<n;v++)
                        if(parent[v]<0&&capacities[u,v]>0)
                        {parent[v]=u;queue.Enqueue(v);}
                return parent[sink]>=0;
            }
            long Bottleneck(long[,] capacities)
            {
                long flow=long.MaxValue;
                for(int v=sink;v!=source;v=parent[v])flow=Math.Min(flow,capacities[parent[v],v]);
                return flow;
            }
            long total=0;
            while(Path(residual))
            {
                long flow=Bottleneck(residual);
                for(int v=sink;v!=source;v=parent[v])
                {int u=parent[v];residual[u,v]-=flow;residual[v,u]=checked(residual[v,u]+flow);}
                total=checked(total+flow);
            }

            // Cancel opposing flow on each undirected seam before
            // decomposing the remaining directed source/sink flow.
            // Any pure circulation is discarded, never billed as cargo.
            var net=new long[n,n];
            for(int i=0;i<n;i++)for(int j=0;j<n;j++)
                net[i,j]=Math.Max(0L,initial[i,j]-residual[i,j]);
            var channels=new List<Channel>();
            long accounted=0;
            while(Path(net))
            {
                long width=Bottleneck(net);
                var faces=new List<int>();
                for(int v=sink;v!=source;v=parent[v])
                {
                    net[parent[v],v]-=width;
                    if(v!=sink)faces.Add(v);
                }
                faces.Reverse();
                if(faces.Count<2)throw new InvalidOperationException("Missing physical interior path.");
                channels.Add(new(width,faces.AsReadOnly()){WidthScale=scale});
                accounted=checked(accounted+width);
            }
            if(accounted!=total)throw new InvalidOperationException("Incomplete interior flow decomposition.");
            return new(Cell,entry,exit,total,channels.AsReadOnly()){WidthScale=scale};
        }
    }

    public sealed record Channel(long WidthQuanta,IReadOnlyList<int> Faces)
    {
        public long WidthScale {get;init;}=1_000_000L;
        public long WidthMicro=>WidthQuanta/(WidthScale/1_000_000L);
    }

    public sealed record Transit(StrategicCellId Cell,StrategicEdgeId Entry,StrategicEdgeId Exit,
        long WidthQuanta,IReadOnlyList<Channel> Channels)
    {
        public long WidthScale {get;init;}=1_000_000L;
        public long WidthMicro=>WidthQuanta/(WidthScale/1_000_000L);
        public Transit Reverse()=>new(Cell,Exit,Entry,WidthQuanta,Array.AsReadOnly(Channels.Select(c=>
            new Channel(c.WidthQuanta,Array.AsReadOnly(c.Faces.Reverse().ToArray())){WidthScale=c.WidthScale}).ToArray()))
            {WidthScale=WidthScale};
    }

    public sealed record Reading(IReadOnlyDictionary<StrategicCellId,Tile> Tiles,
        IReadOnlyDictionary<StrategicEdgeId,Border> Borders);

    public static Reading Read(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief,SuefRecomposedFaultGeographyLab.Reading geography,
        SuefTierRetentionFootprintLab.Result retention,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,
        long? depthReferenceMicro=null)
        =>ReadForAudit(topology,geometry,relief,geography,retention,soil,depthReferenceMicro,true);

    // Matched reference path: same fan and cuts, without reuse or
    // termination of exactly zero decimal terms.
    public static Reading ReadForAudit(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief,SuefRecomposedFaultGeographyLab.Reading geography,
        SuefTierRetentionFootprintLab.Result retention,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,
        long? depthReferenceMicro,bool optimize,bool reuseRadialCuts=true)
        =>ReadCore(topology,geometry,relief,geography,retention,soil,depthReferenceMicro,optimize,reuseRadialCuts:reuseRadialCuts);

    // Detached nominal-water projection. Preserve existing ocean geometry
    // and canonical full fan indices; no land tile becomes a water location.
    public static Reading ReadCandidateNominal(SuefPreparedFaultWorld world,
        SuefLakeFaceHypsometry.Comparison candidate,SuefLakeWetFaceGeometry.Reading wet)
    {
        var modeled=candidate.Connectivity.Select(b=>b.Basin).ToHashSet();
        var owners=candidate.Consumers.Retention.Retained.Where(r=>
            SuefRetentionTopologyAudit.IsLake(r.Terrain)&&modeled.Contains(r.Basin)).ToDictionary(r=>r.Cell,r=>r.Basin);
        var cells=owners.Keys.ToHashSet();
        // A nominal lake only projects its own retained body. Another
        // body's face must not introduce a seam or border into it.
        var faces=wet.Faces.Where(p=>owners.TryGetValue(p.Key.Cell,out int owner)&&
            candidate.Support.WetFaces[p.Key].Basin==owner).ToDictionary(p=>p.Key,p=>p.Value);
        var contacts=wet.Contacts.Where(c=>faces.ContainsKey(new(c.First,c.Edge,c.Quarter))&&
            faces.ContainsKey(new(c.Second,c.Edge,c.Quarter))).ToArray();
        var ownWet=new SuefLakeWetFaceGeometry.Reading(
            new ReadOnlyDictionary<SuefRetainedLakeFringe.LakeFace,SuefLakeWetFaceGeometry.Face>(faces),
            Array.AsReadOnly(contacts));
        return ReadCore(world.Topology,world.Geometry,world.Relief,world.Geography,
            candidate.Consumers.Retention,candidate.Consumers.Soil,
            world.CalibratedAquatic?.Dimensions.NavigationDepthMicro,true,world.WaterGeometry,cells,ownWet);
    }

    private static Reading ReadCore(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief,SuefRecomposedFaultGeographyLab.Reading geography,
        SuefTierRetentionFootprintLab.Result retention,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil,
        long? depthReferenceMicro,bool optimize,Reading? accepted=null,
        IReadOnlySet<StrategicCellId>? modeled=null,SuefLakeWetFaceGeometry.Reading? wet=null,bool reuseRadialCuts=true)
    {
        if(depthReferenceMicro.HasValue&&depthReferenceMicro.Value<=0)throw new ArgumentOutOfRangeException(nameof(depthReferenceMicro));
        Section Cut(long length,long a0,long a1,long b0,long b1)=>
            MeasureCore(length,a0,a1,b0,b1,depthReferenceMicro,optimize);
        Section OwnCut(long length,long a0,long a1)=>Cut(length,a0,a1,a0,a1);
        var lakes=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var levels=retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var tiles=new Dictionary<StrategicCellId,Tile>();
        var borders=new Dictionary<StrategicEdgeId,Border>();
        bool Modeled(StrategicCellId cell)=>modeled?.Contains(cell)==true;
        var certified=wet?.Contacts.ToDictionary(c=>(c.Edge,c.Quarter),c=>c.Cut);
        var zero=new Section(0,0,0){EffectiveWidthMicro=depthReferenceMicro.HasValue?0L:null,
            EffectiveWidthPico=depthReferenceMicro.HasValue?0L:null};
        int I(ulong id)=>checked((int)id-1);
        var widths=new Dictionary<StrategicEdgeId,long>();
        long Width(StrategicEdgeId id)
        {
            if(widths.TryGetValue(id,out long length))return length;
            var e=topology.Edges[I(id.Value)];
            length=SuefGeometricCrossing.EdgeChordMicro(geometry.GetVertex(e.IncidentVertexIds[0]).Position,
                geometry.GetVertex(e.IncidentVertexIds[1]).Position);
            widths.Add(id,length);return length;
        }
        long QuarterWidth(StrategicEdgeId id,int q)=>Width(id)*(q+1)/4-Width(id)*q/4;
        static int FirstQuarter(Tile tile,StrategicEdgeId edge)
        {
            // Face order is canonical edge order followed by quarters 0..3.
            for(int i=0;i<tile.Faces.Count;i+=4)
                if(tile.Faces[i].Edge==edge)return i;
            throw new InvalidOperationException("Missing water fan edge.");
        }
        // A tile's radial corner is the identical quantized ray from
        // its center to 4*vertex, regardless of the incident edge or
        // endpoint orientation. Reuse only within this tile and only
        // with the identical bank depth; a split bank may differ.
        bool reuse=optimize&&reuseRadialCuts;
        var corners=new Dictionary<StrategicVertexId,(long Length,long Depth,Section Cut)>();
        var depthScratch=new long[5];
        var cutScratch=new Section[5];
        foreach(var c in topology.Cells)
        {
            var terrain=soil[I(c.Id.Value)].Terrain;
            if(terrain is not (SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater))continue;
            long level=geography.Ocean.Contains(c.Id)?checked(2L*geography.SeaLevelRaw):levels[lakes[c.Id].Basin];
            bool open=terrain==SuefTerrainKind.OpenWater;
            if(accepted is not null&&!Modeled(c.Id)&&accepted.Tiles.TryGetValue(c.Id,out var unchanged)&&
                unchanged.LevelSumRaw==level&&unchanged.Open==open)
            {tiles.Add(c.Id,unchanged);continue;}
            long centerDepth=checked(level-2L*relief.Center(c.Id));
            corners.Clear();
            int fanSize=4*c.IncidentEdgeIds.Count;
            var faces=new List<Face>(reuse?fanSize:0);var seams=new List<Seam>(reuse?fanSize:0);
            var endpoints=new Dictionary<(ulong Vertex,ulong Edge,int Sample),(int Face,Section Cut)>(reuse?fanSize:0);
            foreach(var eid in c.IncidentEdgeIds.OrderBy(e=>e.Value))
            {
                var e=topology.Edges[I(eid.Value)];var u=e.IncidentVertexIds[0];var v=e.IncidentVertexIds[1];
                var a=geometry.GetVertex(u).Position;var b=geometry.GetVertex(v).Position;
                var center=geometry.GetCell(c.Id).Center;var bank=relief.Bank(eid,c.Id);
                long[] depth;
                Section[] cuts;
                if(reuse)
                {
                    depth=depthScratch;cuts=cutScratch;
                    for(int i=0;i<5;i++)depth[i]=checked(level-2L*bank.At(i));
                    if(!Modeled(c.Id))
                    {
                        for(int i=0;i<5;i++)
                        {
                            if(i is not (0 or 4))
                            {
                                cuts[i]=OwnCut(SuefGeometricCrossing.RadialRunMicro(center,a,b,i),centerDepth,depth[i]);
                                continue;
                            }
                            var vertex=i==0?u:v;
                            if(corners.TryGetValue(vertex,out var prior))
                            {
                                cuts[i]=prior.Depth==depth[i]?prior.Cut:OwnCut(prior.Length,centerDepth,depth[i]);
                            }
                            else
                            {
                                long length=SuefGeometricCrossing.RadialRunMicro(center,a,b,i);
                                cuts[i]=OwnCut(length,centerDepth,depth[i]);
                                corners.Add(vertex,(length,depth[i],cuts[i]));
                            }
                        }
                    }
                }
                else
                {
                    depth=Enumerable.Range(0,5).Select(i=>checked(level-2L*bank.At(i))).ToArray();
                    cuts=Modeled(c.Id)?Array.Empty<Section>():Enumerable.Range(0,5).Select(i=>OwnCut(
                        SuefGeometricCrossing.RadialRunMicro(center,a,b,i),centerDepth,depth[i])).ToArray();
                }
                (ulong,ulong,int) Key(int i)=>i==0?(u.Value,0UL,0):i==4?(v.Value,0UL,0):(0UL,eid.Value,i);
                Tile? sharedTile=null;int sharedStart=0;
                var other=e.IncidentCellIds[0]==c.Id?e.IncidentCellIds[1]:e.IncidentCellIds[0];
                if(optimize&&!Modeled(c.Id)&&!Modeled(other)&&!relief.IsSplit(eid)&&tiles.TryGetValue(other,out var previous)&&previous.LevelSumRaw==level)
                {
                    sharedTile=previous;sharedStart=FirstQuarter(previous,eid);
                }
                for(int q=0;q<4;q++)
                {
                    int index=faces.Count;
                    // Same physical quarter, same five bank samples and
                    // same water datum: the integral is exactly identical.
                    SuefLakeWetFaceGeometry.Face? admitted=null;
                    if(Modeled(c.Id)&&wet!.Faces.TryGetValue(new(c.Id,eid,q),out var face)&&(!open||!face.Frozen))
                        admitted=face;
                    var outer=Modeled(c.Id)?admitted?.Outer??zero:
                        sharedTile is null?OwnCut(QuarterWidth(eid,q),depth[q],depth[q+1]):
                        sharedTile.Faces[sharedStart+q].Outer;
                    faces.Add(new(index,eid,q,outer));
                    void Link(int i)
                    {
                        var radial=Modeled(c.Id)?(i==q?admitted?.RadialStart:admitted?.RadialEnd)??zero:cuts[i];
                        if(endpoints.Remove(Key(i),out var old))
                        {
                            // Same physical ray at a shared corner, with
                            // no communication through an isolated wet point.
                            var cut=new Section(Math.Min(old.Cut.WidthMicro,radial.WidthMicro),
                                Math.Min(old.Cut.MaximumDepthSumRaw,radial.MaximumDepthSumRaw),
                                Math.Min(old.Cut.AreaMicro,radial.AreaMicro))
                            {EffectiveWidthMicro=depthReferenceMicro.HasValue?
                                Math.Min(old.Cut.EffectiveWidthMicro!.Value,radial.EffectiveWidthMicro!.Value):null,
                                EffectiveWidthPico=depthReferenceMicro.HasValue?
                                    Math.Min(old.Cut.EffectiveWidthPico!.Value,radial.EffectiveWidthPico!.Value):null};
                            seams.Add(new(old.Face,index,cut));
                        }
                        else endpoints.Add(Key(i),(index,radial));
                    }
                    Link(q);Link(q+1);
                }
            }
            if(endpoints.Count!=0||seams.Count!=faces.Count)throw new InvalidOperationException("Incomplete water fan cut cycle.");
            tiles.Add(c.Id,new(c.Id,level,terrain==SuefTerrainKind.OpenWater,faces.AsReadOnly(),seams.AsReadOnly()));
        }
        foreach(var e in topology.Edges)
        {
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            if(!tiles.TryGetValue(a,out var ta)||!tiles.TryGetValue(b,out var tb))continue;
            if(accepted is not null&&!Modeled(a)&&!Modeled(b)&&
                accepted.Tiles.TryGetValue(a,out var oldA)&&ReferenceEquals(oldA,ta)&&
                accepted.Tiles.TryGetValue(b,out var oldB)&&ReferenceEquals(oldB,tb)&&
                accepted.Borders.TryGetValue(e.Id,out var oldBorder))
            {borders.Add(e.Id,oldBorder);continue;}
            var pa=relief.Bank(e.Id,a);var pb=relief.Bank(e.Id,b);
            long Depth(long level,long height)=>checked(level-2L*height);
            var parts=new Section[4];
            if(Modeled(a)||Modeled(b))
            {
                // A modeled basin must have a shared physical certificate.
                // Do not extend its new domain into legacy or ocean water.
                for(int q=0;q<4;q++)parts[q]=Modeled(a)&&Modeled(b)&&
                    certified!.TryGetValue((e.Id,q),out var cut)&&
                    (!ta.Open||!wet!.Faces[new(a,e.Id,q)].Frozen)&&
                    (!tb.Open||!wet!.Faces[new(b,e.Id,q)].Frozen)?cut:zero;
            }
            else if(optimize&&ta.LevelSumRaw==tb.LevelSumRaw&&pa==pb)
            {
                // The lower envelope of identical profiles is that
                // profile itself, including every original cut boundary.
                int start=FirstQuarter(ta,e.Id);
                for(int q=0;q<4;q++)parts[q]=ta.Faces[start+q].Outer;
            }
            else
                for(int q=0;q<4;q++)
                    parts[q]=Cut(QuarterWidth(e.Id,q),Depth(ta.LevelSumRaw,pa.At(q)),Depth(ta.LevelSumRaw,pa.At(q+1)),
                        Depth(tb.LevelSumRaw,pb.At(q)),Depth(tb.LevelSumRaw,pb.At(q+1)));
            borders.Add(e.Id,new(e.Id,a,b,ta.LevelSumRaw==tb.LevelSumRaw,ta.Open&&tb.Open,Width(e.Id),Array.AsReadOnly(parts)));
        }
        return new(new ReadOnlyDictionary<StrategicCellId,Tile>(tiles),new ReadOnlyDictionary<StrategicEdgeId,Border>(borders));
    }
}
