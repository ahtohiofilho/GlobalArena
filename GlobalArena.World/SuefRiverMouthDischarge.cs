namespace GlobalArena.World;

/// <summary>Generation-time terminal discharge attribution on the full
/// residual directed drainage graph. A mouth is the last directed reach
/// entering an original coastal terminal, not a retained lake contact or
/// the sum of unrelated local coastal receipts. No flow redistribution.</summary>
public static class SuefRiverMouthDischarge
{
    // Follow the largest residual incoming reach at each junction as the
    // continuation of the current course. Other reaches begin tributaries.
    // Inherit the weakest mouth on the downstream chain of tributaries so
    // an excluded parent branch cannot regain upstream canonical reaches.
    public static IReadOnlyDictionary<StrategicEdgeId,long> ComputeBranchMouths(
        IReadOnlyList<FoundationBoundaryHydrologyEdge> edges,IEnumerable<StrategicVertexId> terminals,
        IReadOnlyDictionary<StrategicEdgeId,SuefLakeMouthConnection>? lakeConnections=null)
    {
        var incoming=edges.ToLookup(e=>e.To);
        var result=new Dictionary<StrategicEdgeId,long>(edges.Count);
        var pending=new Queue<(FoundationBoundaryHydrologyEdge Edge,long MinimumMouth)>();
        foreach(var terminal in terminals)
            foreach(var edge in incoming[terminal])
                pending.Enqueue((edge,edge.FlowRaw));
        while(pending.TryDequeue(out var row))
        {
            long mouth=row.MinimumMouth;
            if(lakeConnections is not null&&lakeConnections.TryGetValue(row.Edge.Edge,out var connection))
            {
                // The outlet is strictly downstream in the conserved DAG,
                // hence already visited. Hidden internal junctions do not
                // determine the identity of an entering terrestrial course.
                long outletMouth=result[connection.Outlet];
                mouth=connection.MainInlet?outletMouth:Math.Min(outletMouth,row.Edge.FlowRaw);
            }
            if(!result.TryAdd(row.Edge.Edge,mouth))
                throw new InvalidOperationException("Repeated tributary reach.");
            var upstream=incoming[row.Edge.From].OrderByDescending(e=>e.FlowRaw)
                .ThenBy(e=>e.Edge.Value).ToArray();
            for(int i=0;i<upstream.Length;i++)
                pending.Enqueue((upstream[i],i==0?mouth:
                    Math.Min(mouth,upstream[i].FlowRaw)));
        }
        if(result.Count!=edges.Count)throw new InvalidOperationException("Incomplete tributary attribution.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,long>(result);
    }

    internal static IReadOnlyDictionary<StrategicEdgeId,long> Compute(SuefConservativeFlowCandidate flow)
    {
        ArgumentNullException.ThrowIfNull(flow);
        var incoming=flow.Edges.ToLookup(e=>e.To);
        var result=new Dictionary<StrategicEdgeId,long>(flow.Edges.Count);
        var pending=new Queue<(FoundationBoundaryHydrologyEdge Edge,long Mouth)>();
        foreach(var terminal in flow.Vertices.Where(v=>v.IsCoastalTerminal))
            foreach(var edge in incoming[terminal.Vertex])
                pending.Enqueue((edge,edge.FlowRaw));
        while(pending.TryDequeue(out var row))
        {
            if(!result.TryAdd(row.Edge.Edge,row.Mouth))
                throw new InvalidOperationException("Drainage mouth attribution encountered a repeated edge.");
            foreach(var upstream in incoming[row.Edge.From])
                pending.Enqueue((upstream,row.Mouth));
        }
        if(result.Count!=flow.Edges.Count)
            throw new InvalidOperationException("A physical drainage reach has no original coastal terminal.");
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,long>(result);
    }
}
