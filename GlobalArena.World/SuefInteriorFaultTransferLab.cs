namespace GlobalArena.World;

/// <summary>Detached resolution sensitivity for faulted reaches only.
/// Retain existing endpoints and source allocation. Add physical bank
/// samples inside each split land edge, with vertical links at samples.
/// No new territorial IDs, no change to ordinary edges, no new water.
/// </summary>
public static class SuefInteriorFaultTransferLab
{
    public sealed record Reach(StrategicEdgeId Edge,int FirstStart,int FirstEnd,int SecondStart,int SecondEnd,
        SuefFaultBankRelief.Profile First,SuefFaultBankRelief.Profile Second);
    public sealed record Refinement(SuefSparseHydraulicJunctionLab.Graph Graph,int RefinedEdges,
        int InteriorNodes,int InteriorVerticalLinks,int BetweenSampleCrossings);

    public static Refinement Refine(StrategicTopology topology,SuefFaultBankRelief relief,
        SuefSparseHydraulicJunctionLab.Graph graph)
    {
        var corners=graph.CornerNodes??throw new ArgumentException("Require bank corner mapping.");
        var split=graph.Links.Where(l=>l.Edge.HasValue&&relief.IsSplit(l.Edge.Value))
            .ToLookup(l=>l.Edge!.Value);
        var reaches=new List<Reach>();
        foreach(var group in split.OrderBy(g=>g.Key.Value))
        {
            var e=topology.Edges[checked((int)group.Key.Value-1)];
            if(group.Count()!=2)throw new InvalidOperationException("Expected two bank paths on a split land reach.");
            var a=e.IncidentCellIds[0];var b=e.IncidentCellIds[1];
            var u=e.IncidentVertexIds[0];var v=e.IncidentVertexIds[1];
            reaches.Add(new(e.Id,corners[(u,a)],corners[(v,a)],corners[(u,b)],corners[(v,b)],
                relief.Bank(e.Id,a),relief.Bank(e.Id,b)));
        }
        return Refine(graph,reaches);
    }

    public static Refinement Refine(SuefSparseHydraulicJunctionLab.Graph graph,IReadOnlyList<Reach> reaches)
    {
        ArgumentNullException.ThrowIfNull(graph);ArgumentNullException.ThrowIfNull(reaches);
        if(reaches.Count==0)return new(graph,0,0,0,0);
        var ids=reaches.Select(r=>r.Edge).ToHashSet();
        if(ids.Count!=reaches.Count)throw new ArgumentException("Repeated split reach.");
        var original=graph.Links.Where(l=>l.Edge.HasValue&&ids.Contains(l.Edge.Value)).ToLookup(l=>l.Edge!.Value);
        var links=graph.Links.Where(l=>!l.Edge.HasValue||!ids.Contains(l.Edge.Value)).ToList();
        var nodes=graph.Nodes.ToList();var sources=graph.Sources.ToList();
        int vertical=0,crossing=0;
        foreach(var r in reaches.OrderBy(r=>r.Edge.Value))
        {
            var old=original[r.Edge].ToArray();
            bool Match(SuefSparseHydraulicJunctionLab.Link l,int a,int b,SuefFaultBankRelief.Profile p)=>
                ((l.A==a&&l.B==b)||(l.A==b&&l.B==a))&&l.SillSumRaw==checked(2L*Enumerable.Range(0,5).Max(p.At));
            if(old.Length!=2||!((Match(old[0],r.FirstStart,r.FirstEnd,r.First)&&Match(old[1],r.SecondStart,r.SecondEnd,r.Second))||
                (Match(old[1],r.FirstStart,r.FirstEnd,r.First)&&Match(old[0],r.SecondStart,r.SecondEnd,r.Second))))
                throw new ArgumentException("Split reach does not match original bank paths.");
            int[] a={r.FirstStart,0,0,0,r.FirstEnd};int[] b={r.SecondStart,0,0,0,r.SecondEnd};
            for(int i=0;i<5;i++)
            {
                long ha=checked(2L*r.First.At(i)),hb=checked(2L*r.Second.At(i));
                if(i==0||i==4)
                {
                    if(nodes[a[i]].FloorSumRaw!=ha||nodes[b[i]].FloorSumRaw!=hb)
                        throw new ArgumentException("Bank endpoint does not match physical floor.");
                    continue;
                }
                int Add(long h)
                {
                    int index=nodes.Count;
                    nodes.Add(new(index,default,h,false){InteriorEdge=r.Edge,InteriorSample=i});
                    sources.Add(0L);return index;
                }
                a[i]=Add(ha);
                b[i]=ha==hb?a[i]:Add(hb);
                if(a[i]!=b[i])
                {links.Add(new(a[i],b[i],Math.Max(ha,hb),null));vertical++;}
            }
            for(int i=0;i<4;i++)
            {
                long sa=checked(2L*Math.Max(r.First.At(i),r.First.At(i+1)));
                long sb=checked(2L*Math.Max(r.Second.At(i),r.Second.At(i+1)));
                links.Add(new(a[i],a[i+1],sa,r.Edge));
                if(a[i]!=b[i]||a[i+1]!=b[i+1]||sa!=sb)
                    links.Add(new(b[i],b[i+1],sb,r.Edge));
                int d0=r.First.At(i).CompareTo(r.Second.At(i));
                int d1=r.First.At(i+1).CompareTo(r.Second.At(i+1));
                if(d0!=0&&d1!=0&&d0!=d1)crossing++;
            }
        }
        // A between-sample sign reversal is reported, not treated as a
        // sampled contact. Equal measured heights share one exact node.
        int added=nodes.Count-graph.Nodes.Count;
        var refined=graph with {Nodes=Array.AsReadOnly(nodes.ToArray()),Links=Array.AsReadOnly(links.ToArray()),
            Sources=Array.AsReadOnly(sources.ToArray()),ExtraNodes=graph.ExtraNodes+added};
        return new(refined,reaches.Count,added,vertical,crossing);
    }
}
