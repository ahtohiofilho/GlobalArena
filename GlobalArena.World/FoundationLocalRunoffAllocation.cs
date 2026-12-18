namespace GlobalArena.World;

/// <summary>Generation-time source allocation on canonical vertices.
/// No river classification, cutoff, or subsequent path selection.</summary>
internal static class FoundationLocalRunoffAllocation
{
    internal static long[] Generate(StrategicTopology topology,IReadOnlyList<long> tileRunoff,
        IReadOnlyList<long>? centers=null,IReadOnlyList<long>? corners=null)
    {
        ArgumentNullException.ThrowIfNull(topology);
        if(tileRunoff.Count!=topology.Cells.Count || (centers is null)!=(corners is null) ||
            (centers is not null && (centers.Count!=topology.Cells.Count || corners!.Count!=topology.Vertices.Count)))
            throw new ArgumentException("Runoff allocation requires complete matching fields.");
        int I(ulong id)=>checked((int)id-1);
        var local=new long[topology.Vertices.Count];
        foreach(var cell in topology.Cells)
        {
            int i=I(cell.Id.Value);
            long water=tileRunoff[i];
            if(water<0)throw new ArgumentOutOfRangeException(nameof(tileRunoff));
            if(water==0)continue;
            if(centers is null)
            {
                // Preserve the historical edge/end-point quotient and remainder exactly.
                var edges=cell.IncidentEdgeIds;
                long quotient=water/edges.Count,remainder=water%edges.Count;
                for(int j=0;j<edges.Count;j++)
                {
                    long share=quotient+(j<remainder?1L:0L);
                    var ends=topology.Edges[I(edges[j].Value)].IncidentVertexIds;
                    int a=I(ends[0].Value),b=I(ends[1].Value);
                    local[a]=checked(local[a]+share/2+share%2);
                    local[b]=checked(local[b]+share/2);
                }
                continue;
            }

            // Experimental radial descent proxy. Each corner receives a
            // share proportional to the positive drop from the tile center.
            // In a sampled depression, retain the least-rise escape corners
            // (the existing spill solver still resolves basin overflow).
            // No absolute elevation threshold or separate random input.
            var ids=cell.IncidentVertexIds.OrderBy(v=>v.Value).ToArray();
            var heights=ids.Select(v=>corners![I(v.Value)]).ToArray();
            var weights=heights.Select(h=>Math.Max(0L,centers[i]-h)).ToArray();
            long total=weights.Sum();
            if(total==0)
            {
                long minimum=heights.Min();
                for(int j=0;j<weights.Length;j++)weights[j]=heights[j]==minimum?1L:0L;
                total=weights.Sum();
            }
            long distributed=0;
            var remainders=new (int Index,long Remainder)[ids.Length];
            for(int j=0;j<ids.Length;j++)
            {
                Int128 numerator=(Int128)water*weights[j];
                long share=checked((long)(numerator/total));
                int vertex=I(ids[j].Value);
                local[vertex]=checked(local[vertex]+share);
                distributed=checked(distributed+share);
                remainders[j]=(j,checked((long)(numerator%total)));
            }
            foreach(var row in remainders.OrderByDescending(r=>r.Remainder)
                .ThenBy(r=>ids[r.Index].Value).Take(checked((int)(water-distributed))))
            {
                int vertex=I(ids[row.Index].Value);
                local[vertex]=checked(local[vertex]+1);
            }
        }
        if(local.Sum()!=tileRunoff.Sum())throw new InvalidOperationException("Local runoff allocation lost water.");
        return local;
    }
}
