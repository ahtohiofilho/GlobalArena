using System.Collections.ObjectModel;

namespace GlobalArena.World;

/// <summary>Hydraulic geometry of the displayed piecewise planar fan.
/// Lengths are micro GA units; depth is in doubled raw height units
/// (preserves half-raw lake stages). AreaMicro is section area in
/// millionths of a square GA unit. Not a vessel or cargo capacity law.</summary>
public static class SuefGeometricWater
{
    public readonly record struct Section(long WidthMicro,long MaximumDepthSumRaw,long AreaMicro)
    {
        public static Section operator +(Section a,Section b)=>new(checked(a.WidthMicro+b.WidthMicro),
            Math.Max(a.MaximumDepthSumRaw,b.MaximumDepthSumRaw),checked(a.AreaMicro+b.AreaMicro));
    }

    // Integrate the positive part of the lower envelope of the two
    // linear depth profiles. Single-bank cuts use the same profile twice.
    // Breakpoints include the bank intersection and both waterline
    // crossings. An isolated point at datum has zero passage width.
    public static Section Measure(long lengthMicro,long a0,long a1,long b0,long b1)
    {
        if(lengthMicro<=0)throw new ArgumentOutOfRangeException(nameof(lengthMicro));
        var cuts=new SortedSet<decimal>{0m,1m};
        void Zero(decimal x,decimal y)
        {
            if((x<0m&&y>0m)||(x>0m&&y<0m))cuts.Add(x/(x-y));
        }
        Zero(a0,a1);Zero(b0,b1);Zero((decimal)a0-b0,(decimal)a1-b1);
        decimal D(decimal t)=>Math.Max(0m,Math.Min(a0+((decimal)a1-a0)*t,b0+((decimal)b1-b0)*t));
        var fs=cuts.ToArray();
        decimal width=0m,integral=0m,maximum=0m;
        for(int i=0;i+1<fs.Length;i++)
        {
            decimal f=fs[i],g=fs[i+1],l=D(f),h=D(g);
            if(D((f+g)/2m)<=0m)continue;
            width+=g-f;integral+=(g-f)*(l+h)/2m;
            maximum=Math.Max(maximum,Math.Max(l,h));
        }
        return new(checked((long)decimal.Floor(lengthMicro*width)),
            checked((long)decimal.Floor(maximum)),
            checked((long)decimal.Floor(lengthMicro*integral/(2m*SuefGeometricTerrain.HeightRawPerUnit))));
    }

    public static Section Measure(long lengthMicro,long depth0,long depth1)
        =>Measure(lengthMicro,depth0,depth1,depth0,depth1);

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
        // Pair-specific width proxy: max flow through positive-width
        // radial cuts, not a route across the entire nominal tile.
        // Disjoint paths can contribute in parallel; a dry seam or
        // point contact cannot carry width. The caller supplies actual
        // shared entrance/exit apertures, not unrelated tile edges.
        public long CorridorWidthMicro(StrategicEdgeId entry,IReadOnlyList<Section> entrance,
            StrategicEdgeId exit,IReadOnlyList<Section> departure)
        {
            if(entry==exit||entrance.Count!=4||departure.Count!=4)throw new ArgumentException("Require distinct four-quarter contacts.");
            if(!Open)return 0;
            int n=Faces.Count+2,source=n-2,sink=n-1;
            var residual=new long[n,n];
            foreach(var s in Seams)
                residual[s.First,s.Second]=residual[s.Second,s.First]=s.Cut.WidthMicro;
            foreach(var f in Faces)
            {
                if(f.Edge==entry)residual[source,f.Index]=Math.Min(f.Outer.WidthMicro,entrance[f.Quarter].WidthMicro);
                if(f.Edge==exit)residual[f.Index,sink]=Math.Min(f.Outer.WidthMicro,departure[f.Quarter].WidthMicro);
            }
            long total=0;
            var parent=new int[n];
            while(true)
            {
                Array.Fill(parent,-1);parent[source]=source;
                var queue=new Queue<int>();queue.Enqueue(source);
                while(queue.TryDequeue(out int u)&&parent[sink]<0)
                    for(int v=0;v<n;v++)
                        if(parent[v]<0&&residual[u,v]>0)
                        {parent[v]=u;queue.Enqueue(v);}
                if(parent[sink]<0)return total;
                long flow=long.MaxValue;
                for(int v=sink;v!=source;v=parent[v])flow=Math.Min(flow,residual[parent[v],v]);
                for(int v=sink;v!=source;v=parent[v])
                {int u=parent[v];residual[u,v]-=flow;residual[v,u]=checked(residual[v,u]+flow);}
                total=checked(total+flow);
            }
        }
    }

    public sealed record Reading(IReadOnlyDictionary<StrategicCellId,Tile> Tiles,
        IReadOnlyDictionary<StrategicEdgeId,Border> Borders);

    public static Reading Read(StrategicTopology topology,StrategicSphericalGeometry geometry,
        SuefFaultBankRelief relief,SuefRecomposedFaultGeographyLab.Reading geography,
        SuefTierRetentionFootprintLab.Result retention,IReadOnlyList<SuefTierEffectiveMoistureLab.Tile> soil)
    {
        var lakes=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var levels=retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var tiles=new Dictionary<StrategicCellId,Tile>();
        var borders=new Dictionary<StrategicEdgeId,Border>();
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
        foreach(var c in topology.Cells)
        {
            var terrain=soil[I(c.Id.Value)].Terrain;
            if(terrain is not (SuefTerrainKind.OpenWater or SuefTerrainKind.FrozenWater))continue;
            long level=geography.Ocean.Contains(c.Id)?checked(2L*geography.SeaLevelRaw):levels[lakes[c.Id].Basin];
            long centerDepth=checked(level-2L*relief.Center(c.Id));
            var faces=new List<Face>();var seams=new List<Seam>();
            var endpoints=new Dictionary<(ulong Vertex,ulong Edge,int Sample),(int Face,Section Cut)>();
            foreach(var eid in c.IncidentEdgeIds.OrderBy(e=>e.Value))
            {
                var e=topology.Edges[I(eid.Value)];var u=e.IncidentVertexIds[0];var v=e.IncidentVertexIds[1];
                var a=geometry.GetVertex(u).Position;var b=geometry.GetVertex(v).Position;
                var center=geometry.GetCell(c.Id).Center;var bank=relief.Bank(eid,c.Id);
                var depth=Enumerable.Range(0,5).Select(i=>checked(level-2L*bank.At(i))).ToArray();
                var cuts=Enumerable.Range(0,5).Select(i=>Measure(
                    SuefGeometricCrossing.RadialRunMicro(center,a,b,i),centerDepth,depth[i])).ToArray();
                (ulong,ulong,int) Key(int i)=>i==0?(u.Value,0UL,0):i==4?(v.Value,0UL,0):(0UL,eid.Value,i);
                for(int q=0;q<4;q++)
                {
                    int index=faces.Count;
                    faces.Add(new(index,eid,q,Measure(QuarterWidth(eid,q),depth[q],depth[q+1])));
                    void Link(int i)
                    {
                        if(endpoints.Remove(Key(i),out var old))
                        {
                            // Same physical ray at a shared corner, with
                            // no communication through an isolated wet point.
                            var cut=new Section(Math.Min(old.Cut.WidthMicro,cuts[i].WidthMicro),
                                Math.Min(old.Cut.MaximumDepthSumRaw,cuts[i].MaximumDepthSumRaw),
                                Math.Min(old.Cut.AreaMicro,cuts[i].AreaMicro));
                            seams.Add(new(old.Face,index,cut));
                        }
                        else endpoints.Add(Key(i),(index,cuts[i]));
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
            var pa=relief.Bank(e.Id,a);var pb=relief.Bank(e.Id,b);
            long Depth(long level,long height)=>checked(level-2L*height);
            var parts=new Section[4];
            for(int q=0;q<4;q++)
                parts[q]=Measure(QuarterWidth(e.Id,q),Depth(ta.LevelSumRaw,pa.At(q)),Depth(ta.LevelSumRaw,pa.At(q+1)),
                    Depth(tb.LevelSumRaw,pb.At(q)),Depth(tb.LevelSumRaw,pb.At(q+1)));
            borders.Add(e.Id,new(e.Id,a,b,ta.LevelSumRaw==tb.LevelSumRaw,ta.Open&&tb.Open,Width(e.Id),Array.AsReadOnly(parts)));
        }
        return new(new ReadOnlyDictionary<StrategicCellId,Tile>(tiles),new ReadOnlyDictionary<StrategicEdgeId,Border>(borders));
    }
}
