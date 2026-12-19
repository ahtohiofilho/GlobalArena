using System.Collections.Frozen;

namespace GlobalArena.World;

/// <summary>Ocean-connected lakes in the potential canonical river network.
/// Reverse reachability is seeded only by actual ocean mouths. Connected
/// retained water is traversable within one verified component, never via
/// implicit terrestrial discharge. Cycles cannot establish ocean access.</summary>
public static class SuefLakeOceanConnectionPolicy
{
    public static IReadOnlySet<StrategicCellId> Compute(StrategicTopology topology,
        SuefRetentionTopologyAudit geometry,IReadOnlyList<SuefIntegratedRiverReading> potentialRivers,
        IEnumerable<StrategicVertexId> oceanTerminals)
        =>Resolve(potentialRivers,SuefLakeMouthAttribution.UnambiguousLakeVertices(topology,geometry),oceanTerminals);

    public static IReadOnlySet<StrategicCellId> Resolve(IReadOnlyList<SuefIntegratedRiverReading> potentialRivers,
        IReadOnlyDictionary<StrategicVertexId,StrategicCellId> vertexLake,
        IEnumerable<StrategicVertexId> oceanTerminals)
    {
        var incoming=potentialRivers.ToLookup(r=>r.Residual.To);
        var members=vertexLake.ToLookup(p=>p.Value,p=>p.Key);
        var connected=new HashSet<StrategicCellId>();
        var visited=new HashSet<StrategicVertexId>();
        var pending=new Queue<StrategicVertexId>();
        void Add(StrategicVertexId v)
        {
            if(visited.Add(v))pending.Enqueue(v);
        }
        // Start at a qualifying river's ocean mouth, not merely an
        // adjacent water vertex. A lake cannot qualify by proximity alone.
        foreach(var terminal in oceanTerminals)
            foreach(var row in incoming[terminal])
                Add(row.Residual.From);
        while(pending.TryDequeue(out var at))
        {
            if(vertexLake.TryGetValue(at,out var lake)&&connected.Add(lake))
                foreach(var v in members[lake])Add(v);
            foreach(var row in incoming[at])Add(row.Residual.From);
        }
        return connected.ToFrozenSet();
    }

    public static IReadOnlySet<StrategicEdgeId> ConnectedInlets(StrategicTopology topology,
        SuefRetentionTopologyAudit geometry,IReadOnlyList<SuefIntegratedRiverReading> potentialRivers,
        IReadOnlySet<StrategicEdgeId> inlets,IEnumerable<StrategicVertexId> oceanTerminals)
    {
        var vertices=SuefLakeMouthAttribution.UnambiguousLakeVertices(topology,geometry);
        var connected=Resolve(potentialRivers,vertices,oceanTerminals);
        // Include every inlet to a connected lake, not only those which
        // already pass the local threshold. Ambiguous receiving bodies
        // conservatively retain the principal mouth threshold.
        return potentialRivers.Where(r=>inlets.Contains(r.Residual.Edge)&&
            vertices.TryGetValue(r.Residual.To,out var lake)&&connected.Contains(lake))
            .Select(r=>r.Residual.Edge).ToFrozenSet();
    }
}
