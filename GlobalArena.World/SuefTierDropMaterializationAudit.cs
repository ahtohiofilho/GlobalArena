namespace GlobalArena.World;

/// <summary>Necessary local-discharge gate, not a new river policy.
/// A transfer below the configured local cutoff cannot qualify as
/// a materialized course under the same discharge convention.
/// A transfer above it still needs mouth, branch, lake and geometry checks.
/// </summary>
public static class SuefTierDropMaterializationAudit
{
    public sealed record Reading(int Link,StrategicVertexId Vertex,long FlowRaw,long ExposedHeadSumRaw,
        long LargestIncomingRaw,long OutgoingRaw,bool PassesLocalCutoff);
    public sealed record Audit(IReadOnlyList<Reading> Drops,int LocalEligible,int LocalEligibleWithIncomingReach,
        long MaximumDropRaw,int SplitPhysicalReachesAboveLocal,int DistinctSplitEdgesAboveLocal);

    public static Audit Read(SuefSparseHydraulicJunctionLab.Graph graph,
        SuefTierWaterBalanceLab.Result balance,long localCutoff,
        IReadOnlySet<StrategicEdgeId> splitEdges)
    {
        ArgumentNullException.ThrowIfNull(graph);ArgumentNullException.ThrowIfNull(balance);
        ArgumentNullException.ThrowIfNull(splitEdges);
        if(localCutoff<=0)throw new ArgumentOutOfRangeException(nameof(localCutoff));
        var byLink=balance.Flows.ToDictionary(f=>f.Link);
        var incoming=balance.Flows.ToLookup(f=>f.To);
        var outgoing=balance.Flows.ToDictionary(f=>f.From);
        var rows=new List<Reading>();
        foreach(var drop in balance.FreeDrops)
        {
            var f=byLink[drop.Link];
            if(!graph.Links[f.Link].Vertical||f.Raw!=drop.FlowRaw||f.Raw<=0||
                drop.LedgeSumRaw<=drop.TailwaterSumRaw)
                throw new InvalidOperationException("Inconsistent physical drop witness.");
            // The incoming terrestrial reach is only a witness, not a
            // requirement: a lake outlet can itself start a course.
            long inlet=incoming[f.From].Where(r=>graph.Links[r.Link].Edge.HasValue)
                .Select(r=>r.Raw).DefaultIfEmpty(0L).Max();
            long outlet=outgoing.TryGetValue(f.To,out var next)?next.Raw:0L;
            rows.Add(new(f.Link,drop.Vertex,f.Raw,checked(drop.LedgeSumRaw-drop.TailwaterSumRaw),
                inlet,outlet,f.Raw>=localCutoff));
        }
        var split=balance.Flows.Where(f=>f.Raw>=localCutoff&&
            graph.Links[f.Link].Edge is { } e&&splitEdges.Contains(e)).ToArray();
        return new(Array.AsReadOnly(rows.OrderByDescending(r=>r.FlowRaw).ThenBy(r=>r.Link).ToArray()),
            rows.Count(r=>r.PassesLocalCutoff),rows.Count(r=>r.PassesLocalCutoff&&r.LargestIncomingRaw>=localCutoff),
            rows.Select(r=>r.FlowRaw).DefaultIfEmpty(0L).Max(),split.Length,
            split.Select(f=>graph.Links[f.Link].Edge!.Value).Distinct().Count());
    }
}
