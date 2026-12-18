using System.Xml.Linq;

namespace GlobalArena.World;

/// <summary>Detached comparison of drainage graph freedom on the identical
/// continuous field. No canonical edge IDs for interior paths, lake
/// consolidation, navigation, or gameplay authority.</summary>
public sealed class SuefDrainageTopologyAudit
{
    public enum Mode { BoundaryOnly, InteriorPaths, InteriorSources }
    public sealed record Segment(int From,int To,long FlowRaw,long SillRaw,
        StrategicCellId FirstBank,StrategicCellId? SecondBank);
    private sealed record Link(int A,int B,long Sill,StrategicCellId First,StrategicCellId? Second);
    public IReadOnlyList<SphericalPoint3> Positions {get;}
    public IReadOnlyList<long> EscapeLevelsRaw {get;}
    public IReadOnlyList<long> LocalRunoffRaw {get;}
    public IReadOnlyList<long> CoastalReceiptsRaw {get;}
    public IReadOnlyList<Segment> Segments {get;}
    public long CoastalRunoffRaw=>CoastalReceiptsRaw.Sum();
    public int VertexCount {get;}
    public Mode GraphMode {get;}
    private readonly SuefFineTerrainCandidate _world;
    private readonly StrategicSphericalGeometry _geometry;

    private SuefDrainageTopologyAudit(SuefFineTerrainCandidate world,StrategicSphericalGeometry geometry,
        Mode mode,SphericalPoint3[] positions,long[] levels,long[] local,long[] receipts,Segment[] segments)
    {
        _world=world;_geometry=geometry;GraphMode=mode;VertexCount=geometry.Vertices.Count;
        Positions=Array.AsReadOnly(positions);EscapeLevelsRaw=Array.AsReadOnly(levels);
        LocalRunoffRaw=Array.AsReadOnly(local);CoastalReceiptsRaw=Array.AsReadOnly(receipts);
        Segments=Array.AsReadOnly(segments);
    }

    public static SuefDrainageTopologyAudit Generate(SuefEdgeDrainageCandidate source,Mode mode)
    {
        ArgumentNullException.ThrowIfNull(source);
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        var world=source.World;var topology=world.PhysicalTopology;
        var field=source.SharedRelief??throw new ArgumentException("Shared relief required.");
        var geometry=StrategicSphericalGeometryGenerator.Generate(topology);
        var sample=TacticalIndependentScaleGenerator.CreateSampler(1.5,2,3,world.Seed,true,true);
        if(!geometry.Cells.Select(c=>sample(c.Center)).SequenceEqual(world.Tiles.Select(t=>t.ElevationRaw))||
            !geometry.Vertices.Select(v=>sample(v.Position)).SequenceEqual(field.VertexElevationRaw))
            throw new ArgumentException("Topology audit requires the same unmodified continuous reference.");
        int I(ulong id)=>checked((int)id-1);
        bool Land(StrategicCellId id)=>world.Tiles[I(id.Value)].SurfaceCandidate==FoundationFineSurfaceKind.Land;
        int nv=geometry.Vertices.Count;
        bool interior=mode!=Mode.BoundaryOnly;
        int n=nv+(interior?topology.Cells.Count:0);
        var positions=geometry.Vertices.Select(v=>v.Position)
            .Concat(interior?geometry.Cells.Select(c=>c.Center):Enumerable.Empty<SphericalPoint3>()).ToArray();
        var active=new bool[n];var terminal=new bool[n];
        var levels=Enumerable.Repeat(long.MaxValue,n).ToArray();
        var rank=Enumerable.Repeat(-1,n).ToArray();
        var parent=Enumerable.Repeat(-1,n).ToArray();
        var adjacency=Enumerable.Range(0,n).Select(_=>new List<int>()).ToArray();
        var links=new List<Link>();
        void Add(int a,int b,long sill,StrategicCellId first,StrategicCellId? second)
        {
            int i=links.Count;links.Add(new(a,b,sill,first,second));adjacency[a].Add(i);adjacency[b].Add(i);
        }
        var queue=new PriorityQueue<int,(long Level,int Index)>();
        long coast=checked(2L*world.SeaLevelRaw);
        foreach(var v in topology.Vertices)
        {
            int i=I(v.Id.Value);int count=v.IncidentCellIds.Count(Land);
            active[i]=count>0;terminal[i]=count>0&&count<v.IncidentCellIds.Count;
            if(terminal[i]){levels[i]=coast;queue.Enqueue(i,(coast,i));}
        }
        foreach(var e in topology.Edges)
        {
            if(!e.IncidentCellIds.All(Land))continue;
            Add(I(e.IncidentVertexIds[0].Value),I(e.IncidentVertexIds[1].Value),source.SillSumRaw(e.Id),
                e.IncidentCellIds[0],e.IncidentCellIds[1]);
        }
        if(interior)
        {
            foreach(var cell in topology.Cells)
            {
                if(!Land(cell.Id))continue;
                int c=I(cell.Id.Value),a=nv+c;active[a]=true;
                var p=positions[a];
                foreach(var id in cell.IncidentVertexIds)
                {
                    int b=I(id.Value);var q=positions[b];
                    long sill=Math.Max(world.Tiles[c].ElevationRaw,field.VertexElevationRaw[b]);
                    foreach(double t in new[]{0.25,0.5,0.75})
                        sill=Math.Max(sill,sample(new SphericalPoint3((1-t)*p.X+t*q.X,(1-t)*p.Y+t*q.Y,(1-t)*p.Z+t*q.Z)));
                    Add(a,b,checked(2L*sill),cell.Id,null);
                }
            }
        }

        // Identical minimax objective and stable tie order across graph arms.
        // The original boundary-only control omits basin consolidation just
        // as the interior graph does; it must reproduce original escape levels.
        var order=new List<int>();
        while(queue.TryDequeue(out int at,out var key))
        {
            if(rank[at]>=0||levels[at]!=key.Level)continue;
            rank[at]=order.Count;order.Add(at);
            foreach(int j in adjacency[at])
            {
                var link=links[j];int to=link.A==at?link.B:link.A;
                if(terminal[to]||rank[to]>=0)continue;
                long candidate=Math.Max(levels[at],link.Sill);
                if(candidate>=levels[to])continue;
                levels[to]=candidate;parent[to]=j;queue.Enqueue(to,(candidate,to));
            }
        }
        for(int i=0;i<n;i++)
            if(active[i]!=(rank[i]>=0))throw new InvalidOperationException("Incomplete active drainage graph.");
        var local=new long[n];
        if(mode==Mode.InteriorSources)
        {
            for(int i=0;i<topology.Cells.Count;i++)local[nv+i]=source.TileLiquidRunoffRaw[i];
        }
        else
        {
            for(int i=0;i<nv;i++)local[i]=source.VertexLocalRunoffRaw[i];
        }
        if(local.Sum()!=source.TotalLiquidRunoffRaw)throw new InvalidOperationException("Source ledger mismatch.");
        var accumulated=(long[])local.Clone();var receipts=new long[n];var segments=new List<Segment>();
        for(int k=order.Count-1;k>=0;k--)
        {
            int i=order[k];int j=parent[i];
            if(j<0)
            {
                if(!terminal[i])throw new InvalidOperationException("Noncoastal terminal.");
                receipts[i]=accumulated[i];continue;
            }
            var link=links[j];int to=link.A==i?link.B:link.A;
            if(rank[to]>=rank[i])throw new InvalidOperationException("Drainage cycle.");
            accumulated[to]=checked(accumulated[to]+accumulated[i]);
            segments.Add(new(i,to,accumulated[i],link.Sill,link.First,link.Second));
        }
        if(receipts.Sum()!=source.TotalLiquidRunoffRaw)throw new InvalidOperationException("Lost runoff.");
        return new(world,geometry,mode,positions,levels,local,receipts,segments.OrderBy(s=>s.From).ToArray());
    }

    public string Render(StrategicCellId focus,int radius,long cutoffRaw)
    {
        if(cutoffRaw<=0)throw new ArgumentOutOfRangeException(nameof(cutoffRaw));
        var document=XDocument.Parse(SuefTerrainPreview.Render(_world,focus,radius));
        var root=document.Root!;XNamespace ns=root.Name.Namespace;
        var polygons=root.Elements(ns+"polygon").ToArray();
        var seen=polygons.Select(p=>new StrategicCellId((ulong)p.Attribute("data-tile-id")!)).ToHashSet();
        var camera=TacticalCameraFrame.Create(_geometry,focus);
        double span=seen.SelectMany(id=>_geometry.GetCell(id).BoundaryVertexIds)
            .Select(id=>TacticalSurfaceProjection.Project(camera,_geometry.GetVertex(id).Position))
            .Max(p=>Math.Max(Math.Abs(p.X),Math.Abs(p.Y)));
        var group=new XElement(ns+"g",new XAttribute("data-drainage-mode",GraphMode));
        foreach(var s in Segments)
        {
            if(s.FlowRaw<cutoffRaw||(!seen.Contains(s.FirstBank)&&!(s.SecondBank is { } b&&seen.Contains(b))))continue;
            var a=TacticalSurfaceProjection.Project(camera,Positions[s.From]);
            var c=TacticalSurfaceProjection.Project(camera,Positions[s.To]);
            group.Add(XElement.Parse(FormattableString.Invariant(
                $"<line xmlns=\"{ns}\" x1=\"{480+420*a.X/span:F4}\" y1=\"{480-420*a.Y/span:F4}\" x2=\"{480+420*c.X/span:F4}\" y2=\"{480-420*c.Y/span:F4}\" stroke=\"#48c5f5\" stroke-width=\"3\" stroke-linecap=\"round\" data-flow=\"{s.FlowRaw}\"/>")));
        }
        polygons.Last().AddAfterSelf(group);
        root.Add(new XElement(ns+"text",new XAttribute("x",24),new XAttribute("y",52),
            new XAttribute("fill","#48c5f5"),new XAttribute("font-size",16),$"Pre-retention comparison | {GraphMode} | cutoff {cutoffRaw}"));
        return document.ToString(SaveOptions.DisableFormatting);
    }
}
