namespace GlobalArena.World;

/// <summary>Detached graph feasibility: preserve separate elevations only
/// at split physical junctions. Same-height corners share a node. A vertical
/// connection is an explicit spill path, not an automatic navigable reach.
/// This does not replace basin consolidation, retention or canonical drainage.</summary>
public static class SuefSparseHydraulicJunctionLab
{
    public sealed record Node(int Index,StrategicVertexId Vertex,long FloorSumRaw,bool Coast)
    {
        // Interior hydraulic samples deliberately have no physical vertex
        // identity. Their explicit edge/sample address is diagnostic only.
        public StrategicEdgeId? InteriorEdge {get;init;}
        public int InteriorSample {get;init;}
    }
    public sealed record Link(int A,int B,long SillSumRaw,StrategicEdgeId? Edge)
    {
        public bool SeaContact {get;init;}
        // Null on a genuinely shared longitudinal link; explicit cell on a separate bank path.
        public StrategicCellId? Bank {get;init;}
        public bool Vertical=>Edge is null&&!SeaContact;
    }
    public sealed record Graph(IReadOnlyList<Node> Nodes,IReadOnlyList<Link> Links,
        IReadOnlyList<long> Sources,int ExtraNodes,int ExtraLongitudinalLinks,int SplitCoastalJunctions,
        int CrossingProfiles,int ElevatedCoastalRoots)
    {
        public IReadOnlyDictionary<(StrategicVertexId Vertex,StrategicCellId Cell),int>? CornerNodes {get;init;}
    }
    public sealed record Transfer(StrategicVertexId Vertex,long UpperFloorSumRaw,long LowerFloorSumRaw,
        long UpperSpillSumRaw,long LowerSpillSumRaw,long FlowRaw);
    public sealed record Result(IReadOnlyList<long> EscapeLevels,IReadOnlyList<Transfer> FreeDropCandidates,
        long InputRaw,long CoastalRaw,int VerticalRoutes,int UpwardSpillRoutes,int ReachedNodes)
    {
        public IReadOnlyList<int>? ParentLinks {get;init;}
    }

    public static Graph Build(StrategicTopology topology,SuefPhysicalReliefProjection reference,
        SuefFaultBankRelief relief,long seaLevelRaw,IReadOnlyList<long> fixedTileRunoff,
        IReadOnlySet<StrategicCellId>? oceanTiles=null,bool gradientRunoff=false)
    {
        ArgumentNullException.ThrowIfNull(topology);ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(relief);ArgumentNullException.ThrowIfNull(fixedTileRunoff);
        if(reference.Tiles.Count!=topology.Cells.Count||fixedTileRunoff.Count!=topology.Cells.Count)
            throw new ArgumentException("Require matching reference and supply.");
        int I(ulong id)=>checked((int)id-1);
        if(oceanTiles is not null&&(oceanTiles.Count==0||oceanTiles.Count>=topology.Cells.Count||
            oceanTiles.Any(id=>id.Value==0||id.Value>(ulong)topology.Cells.Count)))
            throw new ArgumentException("Require a valid mixed connected-ocean mask.");
        bool Land(StrategicCellId id)=>oceanTiles is null?reference.Tiles[I(id.Value)].CenterRaw>seaLevelRaw:!oceanTiles.Contains(id);
        long sea=checked(2L*seaLevelRaw);
        var nodes=new List<Node>();var links=new List<Link>();
        var corner=new Dictionary<(StrategicVertexId,StrategicCellId),int>();
        int extras=0,parallel=0,splitCoast=0,crossing=0,elevatedRoots=0;
        foreach(var v in topology.Vertices)
        {
            var banks=new Dictionary<StrategicCellId,long>();
            foreach(var eid in v.IncidentEdgeIds)
            {
                var e=topology.Edges[I(eid.Value)];
                int sample=e.IncidentVertexIds[0]==v.Id?0:4;
                foreach(var cell in e.IncidentCellIds)
                {
                    long h=relief.Bank(eid,cell).At(sample);
                    if(banks.TryGetValue(cell,out long prior)&&prior!=h)
                        throw new InvalidOperationException("Inconsistent bank corner.");
                    banks[cell]=h;
                }
            }
            if(!banks.Keys.Any(Land))continue;
            bool coast=banks.Keys.Any(c=>!Land(c));
            var groups=banks.GroupBy(p=>p.Value).OrderBy(g=>g.Key).ToArray();
            extras+=groups.Length-1;
            if(coast&&groups.Length>1)splitCoast++;
            int previous=-1;
            foreach(var group in groups)
            {
                int index=nodes.Count;long floor=checked(2L*group.Key);
                // Preserve legacy mixed-vertex sea terminal on the lowest
                // tier only; actual contact still needs its own audit.
                bool root=coast&&previous<0;
                if(root&&floor>sea)elevatedRoots++;
                nodes.Add(new(index,v.Id,floor,root));
                foreach(var bank in group)corner.Add((v.Id,bank.Key),index);
                if(previous>=0)links.Add(new(previous,index,floor,null));
                previous=index;
            }
        }
        foreach(var e in topology.Edges)
        {
            if(!e.IncidentCellIds.All(Land))continue;
            var u=e.IncidentVertexIds[0];var v=e.IncidentVertexIds[1];
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            var pa=relief.Bank(e.Id,a);var pb=relief.Bank(e.Id,b);
            long Sill(SuefFaultBankRelief.Profile p)=>checked(2L*Enumerable.Range(0,5).Max(p.At));
            int aa=corner[(u,a)],ab=corner[(v,a)],ba=corner[(u,b)],bb=corner[(v,b)];
            bool separate=aa!=ba||ab!=bb||pa!=pb;
            links.Add(new(aa,ab,Sill(pa),e.Id){Bank=separate?a:null});
            if(separate)
            {links.Add(new(ba,bb,Sill(pb),e.Id){Bank=b});parallel++;}
            // Crossings inside a reach are deliberately not linked yet.
            // Report them as a model limitation, never silently interpolate
            // a transfer to another bank in the middle of the edge.
            if(Enumerable.Range(0,5).Any(i=>pa.At(i)<pb.At(i))&&
                Enumerable.Range(0,5).Any(i=>pa.At(i)>pb.At(i)))crossing++;
        }
        var sources=new long[nodes.Count];
        foreach(var c in topology.Cells)
        {
            long water=fixedTileRunoff[I(c.Id.Value)];
            if(water<0||(!Land(c.Id)&&water!=0))throw new ArgumentException("Require land-only nonnegative supply.");
            if(water==0)continue;
            // Identical deterministic equal-corner supply in both arms,
            // assigned to the incident cell's own physical corner tier.
            var vertices=c.IncidentVertexIds.OrderBy(v=>v.Value).ToArray();
            var ids=vertices.Select(v=>corner[(v,c.Id)]).ToArray();
            if(!gradientRunoff)
            {
                long q=water/vertices.Length,r=water%vertices.Length;
                for(int j=0;j<ids.Length;j++)sources[ids[j]]=checked(sources[ids[j]]+q+(j<r?1L:0L));
                continue;
            }
            // Same positive-drop / least-rise rule and largest-remainder
            // rounding as FoundationLocalRunoffAllocation. Each tile uses
            // its own physical bank heights, not a collapsed shared corner.
            var heights=ids.Select(n=>nodes[n].FloorSumRaw/2).ToArray();
            var weights=heights.Select(h=>Math.Max(0L,checked(relief.Center(c.Id)-h))).ToArray();
            long total=weights.Sum();
            if(total==0)
            {
                long minimum=heights.Min();
                for(int j=0;j<weights.Length;j++)weights[j]=heights[j]==minimum?1L:0L;
                total=weights.Sum();
            }
            var remainders=new (int Index,long Remainder)[ids.Length];
            long distributed=0;
            for(int j=0;j<ids.Length;j++)
            {
                Int128 numerator=(Int128)water*weights[j];
                long q=checked((long)(numerator/total));
                sources[ids[j]]=checked(sources[ids[j]]+q);
                distributed=checked(distributed+q);
                remainders[j]=(j,checked((long)(numerator%total)));
            }
            foreach(var row in remainders.OrderByDescending(r=>r.Remainder).ThenBy(r=>vertices[r.Index].Value)
                .Take(checked((int)(water-distributed))))
                sources[ids[row.Index]]=checked(sources[ids[row.Index]]+1);
        }
        return new(Array.AsReadOnly(nodes.ToArray()),Array.AsReadOnly(links.ToArray()),
            Array.AsReadOnly(sources),extras,parallel,splitCoast,crossing,elevatedRoots)
        {CornerNodes=new System.Collections.ObjectModel.ReadOnlyDictionary<(StrategicVertexId,StrategicCellId),int>(corner)};
    }

    public static Result Solve(Graph graph,long seaLevelRaw)
    {
        ArgumentNullException.ThrowIfNull(graph);
        int count=graph.Nodes.Count;
        if(graph.Sources.Count!=count||graph.Sources.Any(v=>v<0))
            throw new ArgumentException("Invalid source field.");
        var adjacent=Enumerable.Range(0,count).Select(_=>new List<(int To,int Link)>()).ToArray();
        for(int i=0;i<count;i++)if(graph.Nodes[i].Index!=i)throw new ArgumentException("Invalid node identity.");
        for(int i=0;i<graph.Links.Count;i++)
        {
            var e=graph.Links[i];
            if(e.A<0||e.B<0||e.A>=count||e.B>=count||e.A==e.B)throw new ArgumentException("Invalid link.");
            adjacent[e.A].Add((e.B,i));adjacent[e.B].Add((e.A,i));
        }
        long sea=checked(2L*seaLevelRaw);
        var levels=Enumerable.Repeat(long.MaxValue,count).ToArray();
        var parent=Enumerable.Repeat(-1,count).ToArray();
        var parentLink=Enumerable.Repeat(-1,count).ToArray();
        var settled=new bool[count];var order=new List<int>();
        var queue=new PriorityQueue<int,(long Level,int Index)>();
        foreach(var node in graph.Nodes)
            if(node.Coast){levels[node.Index]=sea;queue.Enqueue(node.Index,(sea,node.Index));}
        while(queue.TryDequeue(out int at,out var priority))
        {
            if(settled[at]||levels[at]!=priority.Level)continue;
            settled[at]=true;order.Add(at);
            foreach(var row in adjacent[at])
            {
                int to=row.To;
                if(settled[to]||graph.Nodes[to].Coast)continue;
                long candidate=Math.Max(levels[at],graph.Links[row.Link].SillSumRaw);
                if(candidate>=levels[to])continue;
                levels[to]=candidate;parent[to]=at;parentLink[to]=row.Link;
                queue.Enqueue(to,(candidate,to));
            }
        }
        if(order.Count!=count)throw new InvalidOperationException("Detached expanded graph has a stranded tier.");
        var flow=graph.Sources.ToArray();long coastal=0;
        int vertical=0,upward=0;var drops=new List<Transfer>();
        for(int j=order.Count-1;j>=0;j--)
        {
            int from=order[j],to=parent[from];
            if(to<0){coastal=checked(coastal+flow[from]);continue;}
            flow[to]=checked(flow[to]+flow[from]);
            var link=graph.Links[parentLink[from]];
            if(!link.Vertical||flow[from]<=0)continue;
            vertical++;
            var upper=graph.Nodes[from];var lower=graph.Nodes[to];
            if(upper.FloorSumRaw<lower.FloorSumRaw)upward++;
            // No free-fall claim for a drowned step or a path requiring
            // an upstream filled depression to rise above the ledge.
            if(upper.FloorSumRaw>lower.FloorSumRaw&&levels[from]==upper.FloorSumRaw&&
                levels[to]<upper.FloorSumRaw)
                drops.Add(new(upper.Vertex,upper.FloorSumRaw,lower.FloorSumRaw,
                    levels[from],levels[to],flow[from]));
        }
        long input=graph.Sources.Sum();
        if(input!=coastal)throw new InvalidOperationException("Expanded graph lost runoff.");
        return new(Array.AsReadOnly(levels),Array.AsReadOnly(drops.ToArray()),input,coastal,vertical,upward,order.Count)
        {ParentLinks=Array.AsReadOnly(parentLink)};
    }
}
