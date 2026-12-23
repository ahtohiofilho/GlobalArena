namespace GlobalArena.World;

/// <summary>Detached receiving-mouth selection on the tier DAG.
/// Link identity remains local; only longitudinal links have a physical
/// edge. No summing parallel banks or inventing edges for vertical steps.</summary>
public static class SuefTierRiverMaterializationLab
{
    public sealed record Reach(SuefTierWaterBalanceLab.Flow Flow,StrategicEdgeId? Edge,SuefRetentionEdgeRole Role)
    {
        public bool IsRiver=>Role is not (SuefRetentionEdgeRole.Shore or SuefRetentionEdgeRole.Submerged);
    }
    public sealed record Mouth(int Link,long TerminalRaw,long BranchRaw,bool Lake);
    public sealed record Result(IReadOnlyList<Reach> Rivers,IReadOnlyList<Reach> VerticalWitnesses,
        IReadOnlyDictionary<int,Mouth> Mouths,int ConnectedLakes,int SameLakeReturns,int ParallelPhysicalEdges);

    // A unique selected longitudinal reach on a split edge can retain
    // the existing edge ID, provided its actual bank and both hydraulic
    // endpoints are witnessed. No alias between two selected courses.
    public static StrategicCellId? VerifiedOwnBank(StrategicEdge edge,Reach reach,
        SuefSparseHydraulicJunctionLab.Graph graph)
    {
        if(reach.Edge!=edge.Id)return null;
        var flow=reach.Flow;
        var link=graph.Links[flow.Link];
        if(link.Edge!=edge.Id||link.Bank is not { } bank||!edge.IncidentCellIds.Contains(bank)||
            flow.Raw<=0||!((link.A==flow.From&&link.B==flow.To)||(link.B==flow.From&&link.A==flow.To)))
            return null;
        var from=graph.Nodes[flow.From];var to=graph.Nodes[flow.To];
        if(from.Vertex==to.Vertex||!edge.IncidentVertexIds.Contains(from.Vertex)||
            !edge.IncidentVertexIds.Contains(to.Vertex)||graph.CornerNodes is not { } corners||
            !corners.TryGetValue((from.Vertex,bank),out int a)||a!=flow.From||
            !corners.TryGetValue((to.Vertex,bank),out int b)||b!=flow.To)return null;
        return bank;
    }

    public static Result Read(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefRecomposedFaultGeographyLab.Reading geography,SuefTierRetentionFootprintLab.Result retention,
        long local,long tributary,long principal)
    {
        var graph=geography.Graph;
        var corners=graph.CornerNodes??throw new ArgumentException("Require own-bank corners.");
        int I(ulong id)=>checked((int)id-1);
        var lakes=retention.Retained.Where(r=>SuefRetentionTopologyAudit.IsLake(r.Terrain)).ToDictionary(r=>r.Cell);
        var level=retention.Balance.Basins.ToDictionary(b=>b.Basin,b=>b.Balance.LevelSumRaw);
        var component=new Dictionary<StrategicCellId,StrategicCellId>();
        var single=new HashSet<StrategicCellId>();var coastal=new HashSet<StrategicCellId>();
        foreach(var start in lakes.Keys.OrderBy(c=>c.Value))
        {
            if(!component.TryAdd(start,start))continue;
            var basins=new HashSet<int>();var queue=new Queue<StrategicCellId>();queue.Enqueue(start);
            while(queue.TryDequeue(out var at))
            {
                basins.Add(lakes[at].Basin);
                foreach(var eid in topology.Cells[I(at.Value)].IncidentEdgeIds)
                {
                    var edge=topology.Edges[I(eid.Value)];
                    var next=edge.IncidentCellIds.Single(c=>c!=at);
                    if(geography.Ocean.Contains(next))coastal.Add(start);
                    if(!lakes.ContainsKey(next)||component.ContainsKey(next))continue;
                    // Preserve ordinary adjacency policy. At a split
                    // shore require a shared submerged bank contact at
                    // one equal solved level before joining components.
                    if(relief.IsSplit(eid))
                    {
                        long a=level[lakes[at].Basin],b=level[lakes[next].Basin];
                        if(a!=b||!Enumerable.Range(0,5).Any(i=>
                            checked(2L*Math.Max(relief.Bank(eid,at).At(i),relief.Bank(eid,next).At(i)))<a))continue;
                    }
                    component.Add(next,start);queue.Enqueue(next);
                }
            }
            if(basins.Count==1&&!coastal.Contains(start))single.Add(start);
        }
        var touching=new Dictionary<int,HashSet<StrategicCellId>>();
        foreach(var pair in component)
            foreach(var v in topology.Cells[I(pair.Key.Value)].IncidentVertexIds)
            {
                int node=corners[(v,pair.Key)];
                if(!touching.TryGetValue(node,out var set))touching.Add(node,set=new());
                set.Add(pair.Value);
            }
        var nodeLake=touching.Where(p=>p.Value.Count==1&&!coastal.Contains(p.Value.Single()))
            .ToDictionary(p=>p.Key,p=>p.Value.Single());
        var terminals=graph.Nodes.Where(n=>n.Coast).Select(n=>n.Index).ToHashSet();
        var reaches=new List<Reach>();
        foreach(var flow in retention.Balance.Flows)
        {
            var link=graph.Links[flow.Link];
            // A sea-contact link only exposes the ocean-side tier.
            // Do not pool its independent upstream mouths.
            if(link.SeaContact){terminals.Add(flow.From);continue;}
            int waterBanks=0;
            if(link.Edge is { } eid)
            {
                var e=topology.Edges[I(eid.Value)];
                var u=e.IncidentVertexIds[0];var v=e.IncidentVertexIds[1];
                foreach(var c in e.IncidentCellIds.Where(c=>lakes.ContainsKey(c)&&(!link.Bank.HasValue||link.Bank.Value==c)))
                {
                    int a=corners[(u,c)],b=corners[(v,c)];
                    if((link.A==a&&link.B==b)||(link.A==b&&link.B==a))waterBanks++;
                }
            }
            var role=SuefRetentionIntegratedCandidate.Classify(new SuefRetentionEdgeReading(
                link.Edge.GetValueOrDefault(),waterBanks,touching.ContainsKey(flow.From),touching.ContainsKey(flow.To),flow.Raw));
            reaches.Add(new(flow,link.Edge,role));
        }
        return Select(reaches,terminals,nodeLake,single,local,tributary,principal);
    }

    public static Result Select(IReadOnlyList<Reach> reaches,IReadOnlySet<int> terminals,
        IReadOnlyDictionary<int,StrategicCellId> nodeLake,IReadOnlySet<StrategicCellId> singleBasin,
        long local,long tributary,long principal)
    {
        if(local<=0||tributary<local||principal<tributary)throw new ArgumentOutOfRangeException(nameof(local));
        var incoming=reaches.ToLookup(r=>r.Flow.To);
        var outgoing=reaches.ToDictionary(r=>r.Flow.From);
        var inlets=reaches.Where(r=>r.Role==SuefRetentionEdgeRole.LakeInlet).Select(r=>r.Flow.Link).ToHashSet();
        var returns=new HashSet<int>();
        foreach(var r in reaches.Where(r=>r.Role==SuefRetentionEdgeRole.LakeToLakeContact))
            if(nodeLake.TryGetValue(r.Flow.From,out var a)&&nodeLake.TryGetValue(r.Flow.To,out var b))
            {if(a!=b)inlets.Add(r.Flow.Link);else if(singleBasin.Contains(a))returns.Add(r.Flow.Link);}
        foreach(var start in reaches.Where(r=>r.Role==SuefRetentionEdgeRole.LakeOutlet))
        {
            if(!nodeLake.TryGetValue(start.Flow.From,out var lake)||!singleBasin.Contains(lake))continue;
            var path=new List<int>{start.Flow.Link};var current=start;
            while(outgoing.TryGetValue(current.Flow.To,out var next))
            {
                if(incoming[current.Flow.To].Any(r=>r.Flow.Link!=current.Flow.Link&&r.Flow.Raw>=local))break;
                if(next.Role is not (SuefRetentionEdgeRole.TerrestrialRiver or SuefRetentionEdgeRole.LakeInlet))break;
                path.Add(next.Flow.Link);
                if(path.Count>reaches.Count)throw new InvalidOperationException("Tier lake course cycle.");
                if(next.Role==SuefRetentionEdgeRole.LakeInlet)
                {
                    if(nodeLake.TryGetValue(next.Flow.To,out var target)&&target==lake)returns.UnionWith(path);
                    break;
                }
                current=next;
            }
        }
        var mouths=new Dictionary<int,Mouth>();
        var pending=new Queue<(Reach Reach,Mouth Mouth)>();
        foreach(int terminal in terminals.OrderBy(i=>i))
            foreach(var r in incoming[terminal])pending.Enqueue((r,new(r.Flow.Link,r.Flow.Raw,r.Flow.Raw,false)));
        while(pending.TryDequeue(out var row))
        {
            var r=row.Reach;
            var m=inlets.Contains(r.Flow.Link)?new Mouth(r.Flow.Link,r.Flow.Raw,r.Flow.Raw,true):row.Mouth;
            if(!mouths.TryAdd(r.Flow.Link,m))throw new InvalidOperationException("Repeated tier reach.");
            var upstream=incoming[r.Flow.From].OrderByDescending(x=>x.Flow.Raw)
                .ThenBy(x=>x.Edge?.Value??0UL).ThenBy(x=>x.Flow.Link).ToArray();
            for(int i=0;i<upstream.Length;i++)
                pending.Enqueue((upstream[i],i==0?m:m with {BranchRaw=Math.Min(m.BranchRaw,upstream[i].Flow.Raw)}));
        }
        if(mouths.Count!=reaches.Count)throw new InvalidOperationException("Incomplete tier mouth attribution.");

        var eligible=reaches.Where(r=>r.IsRiver&&!returns.Contains(r.Flow.Link)&&r.Flow.Raw>=local&&
            mouths[r.Flow.Link].BranchRaw>=tributary).ToArray();
        var receiver=reaches.Where(r=>inlets.Contains(r.Flow.Link)&&nodeLake.ContainsKey(r.Flow.To))
            .ToLookup(r=>nodeLake[r.Flow.To],r=>r.Flow.Link);
        var members=nodeLake.ToLookup(p=>p.Value,p=>p.Key);
        var connected=new HashSet<StrategicCellId>();var connectedInlets=new HashSet<int>();
        Reach[] selected;
        while(true)
        {
            selected=eligible.Where(r=>{
                var m=mouths[r.Flow.Link];
                return m.TerminalRaw>=(m.Lake&&connectedInlets.Contains(m.Link)?tributary:principal);
            }).ToArray();
            var upstream=selected.ToLookup(r=>r.Flow.To);
            var seen=new HashSet<int>();var queue=new Queue<int>();
            void Add(int n){if(seen.Add(n))queue.Enqueue(n);}
            foreach(int terminal in terminals)
                foreach(var r in upstream[terminal])
                    if(r.Role is SuefRetentionEdgeRole.TerrestrialRiver or SuefRetentionEdgeRole.LakeOutlet)Add(r.Flow.From);
            int before=connected.Count;
            // Separate per-round lake expansion from the monotone global
            // set, so newly admitted reaches may traverse prior lakes.
            var expanded=new HashSet<StrategicCellId>();
            while(queue.TryDequeue(out int at))
            {
                if(nodeLake.TryGetValue(at,out var lake)&&expanded.Add(lake))
                {
                    connected.Add(lake);connectedInlets.UnionWith(receiver[lake]);
                    foreach(var n in members[lake])Add(n);
                }
                foreach(var r in upstream[at])Add(r.Flow.From);
            }
            if(connected.Count==before)break;
        }
        var physical=selected.Where(r=>r.Edge.HasValue).ToArray();
        return new(Array.AsReadOnly(physical),Array.AsReadOnly(selected.Where(r=>!r.Edge.HasValue).ToArray()),
            new System.Collections.ObjectModel.ReadOnlyDictionary<int,Mouth>(mouths),connected.Count,returns.Count,
            physical.GroupBy(r=>r.Edge).Count(g=>g.Count()>1));
    }
}
