using System.Collections.Frozen;

namespace GlobalArena.World;

public sealed record SuefLakeOceanConnectionResult(
    IReadOnlySet<StrategicCellId> ConnectedLakes,
    IReadOnlySet<StrategicEdgeId> ConnectedInlets,
    IReadOnlyList<SuefIntegratedRiverReading> Rivers);

/// <summary>Ocean-rooted materialized river connectivity. Start with the
/// principal threshold for all lakes, then admit the tributary threshold
/// only for proven connected bodies. No circular self-qualification.
/// All raw flows and the retained-water footprint remain untouched.</summary>
public static class SuefLakeOceanConnectionPolicy
{
    public static SuefLakeOceanConnectionResult Compute(StrategicTopology topology,
        SuefRetentionTopologyAudit geometry,IReadOnlyList<SuefIntegratedRiverReading> edges,
        SuefLakeCourseBoundaries boundaries,IReadOnlyDictionary<StrategicEdgeId,SuefRiverReceivingMouth> mouths,
        IEnumerable<StrategicVertexId> oceanTerminals,long localCutoff,long tributaryCutoff,long principalCutoff)
        =>Select(edges,boundaries,mouths,SuefLakeMouthAttribution.UnambiguousLakeVertices(topology,geometry),
            oceanTerminals,localCutoff,tributaryCutoff,principalCutoff);

    public static SuefLakeOceanConnectionResult Select(IReadOnlyList<SuefIntegratedRiverReading> edges,
        SuefLakeCourseBoundaries boundaries,IReadOnlyDictionary<StrategicEdgeId,SuefRiverReceivingMouth> mouths,
        IReadOnlyDictionary<StrategicVertexId,StrategicCellId> vertexLake,
        IEnumerable<StrategicVertexId> oceanTerminals,long localCutoff,long tributaryCutoff,long principalCutoff)
    {
        if(localCutoff<=0||tributaryCutoff<localCutoff||principalCutoff<tributaryCutoff)
            throw new ArgumentOutOfRangeException(nameof(localCutoff));
        var terminals=oceanTerminals.Distinct().ToArray();
        var receivers=edges.Where(r=>boundaries.Inlets.Contains(r.Residual.Edge)&&vertexLake.ContainsKey(r.Residual.To))
            .ToLookup(r=>vertexLake[r.Residual.To],r=>r.Residual.Edge);
        var connected=new HashSet<StrategicCellId>();
        var inlets=new HashSet<StrategicEdgeId>();
        // Prefilter invariant conditions once; only the receiving-mouth
        // threshold changes across this bounded monotone closure.
        var eligible=edges.Where(r=>r.IsRiver&&!boundaries.SameLakeReturns.Contains(r.Residual.Edge)&&
            r.Residual.FlowRaw>=localCutoff&&mouths[r.Residual.Edge].BranchFlowRaw>=tributaryCutoff)
            .ToArray();
        while(true)
        {
            var rivers=eligible.Where(r=>{
                var m=mouths[r.Residual.Edge];
                return m.TerminalFlowRaw>=(m.Lake&&inlets.Contains(m.TerminalEdge)?tributaryCutoff:principalCutoff);
            }).ToArray();
            var reached=Resolve(rivers,vertexLake,terminals);
            int before=connected.Count;
            foreach(var lake in reached)
            {
                if(!connected.Add(lake))continue;
                inlets.UnionWith(receivers[lake]);
            }
            if(connected.Count==before)
                return new(connected.ToFrozenSet(),inlets.ToFrozenSet(),Array.AsReadOnly(rivers));
        }
    }

    // Directed river reaches plus internal connectivity of one verified
    // water body. No implied terrestrial links, no cross-component jump.
    public static IReadOnlySet<StrategicCellId> Resolve(IReadOnlyList<SuefIntegratedRiverReading> rivers,
        IReadOnlyDictionary<StrategicVertexId,StrategicCellId> vertexLake,
        IEnumerable<StrategicVertexId> oceanTerminals)
    {
        var incoming=rivers.ToLookup(r=>r.Residual.To);
        var members=vertexLake.ToLookup(p=>p.Value,p=>p.Key);
        var connected=new HashSet<StrategicCellId>();
        var visited=new HashSet<StrategicVertexId>();
        var pending=new Queue<StrategicVertexId>();
        void Add(StrategicVertexId v)
        {
            if(visited.Add(v))pending.Enqueue(v);
        }
        // Seed only actual qualifying ocean-bound river edges, not
        // isolated water vertices. A lake cannot qualify by proximity.
        foreach(var terminal in oceanTerminals)
            foreach(var row in incoming[terminal])
                if(row.Role is SuefRetentionEdgeRole.TerrestrialRiver or SuefRetentionEdgeRole.LakeOutlet)
                    Add(row.Residual.From);
        while(pending.TryDequeue(out var at))
        {
            if(vertexLake.TryGetValue(at,out var lake)&&connected.Add(lake))
                foreach(var v in members[lake])Add(v);
            foreach(var row in incoming[at])Add(row.Residual.From);
        }
        return connected.ToFrozenSet();
    }
}
