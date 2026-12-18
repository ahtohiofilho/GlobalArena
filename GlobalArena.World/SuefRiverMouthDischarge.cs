namespace GlobalArena.World;

/// <summary>Generation-time terminal discharge attribution on the full
/// residual directed drainage graph. A mouth is the last directed reach
/// entering an original coastal terminal, not a retained lake contact or
/// the sum of unrelated local coastal receipts. No flow redistribution.</summary>
internal static class SuefRiverMouthDischarge
{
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
