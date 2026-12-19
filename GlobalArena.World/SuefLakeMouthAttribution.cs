namespace GlobalArena.World;

/// <summary>Classification-only relation between a physical inlet and a
/// downstream outlet. No new flow edges or summed discharge are introduced.</summary>
public readonly record struct SuefLakeMouthConnection(StrategicCellId Lake,StrategicEdgeId Outlet,bool MainInlet);

public static class SuefLakeMouthAttribution
{
    public static IReadOnlyDictionary<StrategicEdgeId,SuefLakeMouthConnection> Compute(
        StrategicTopology topology,SuefRetentionTopologyAudit geometry,IReadOnlyList<SuefIntegratedRiverReading> edges)
    {
        ArgumentNullException.ThrowIfNull(topology);
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(edges);
        var vertexLake=UnambiguousLakeVertices(topology,geometry);
        var incoming=edges.ToLookup(e=>e.Residual.To);
        var result=new Dictionary<StrategicEdgeId,SuefLakeMouthConnection>();
        // Work backwards from actual outlets. Traverse only shore or
        // submerged reaches in the same unambiguous water component.
        // Different exits of the same mapped lake are separate groups;
        // never invent mixing or connect unrelated downstream basins.
        foreach(var outlet in edges.Where(e=>e.Role==SuefRetentionEdgeRole.LakeOutlet)
            .OrderBy(e=>e.Residual.Edge.Value))
        {
            if(!vertexLake.TryGetValue(outlet.Residual.From,out var lake))continue;
            var entries=new List<FoundationBoundaryHydrologyEdge>();
            var pending=new Queue<StrategicVertexId>();
            pending.Enqueue(outlet.Residual.From);
            while(pending.TryDequeue(out var at))
            {
                foreach(var row in incoming[at])
                {
                    var edge=row.Residual;
                    if(row.Role==SuefRetentionEdgeRole.LakeInlet)
                        entries.Add(edge);
                    else if((row.Role is SuefRetentionEdgeRole.Shore or SuefRetentionEdgeRole.Submerged)&&
                        vertexLake.TryGetValue(edge.From,out var sourceLake)&&sourceLake==lake)
                        pending.Enqueue(edge.From);
                }
            }
            var ordered=entries.OrderByDescending(e=>e.FlowRaw).ThenBy(e=>e.Edge.Value).ToArray();
            for(int i=0;i<ordered.Length;i++)
                if(!result.TryAdd(ordered[i].Edge,new(lake,outlet.Residual.Edge,i==0)))
                    throw new InvalidOperationException("Lake inlet assigned to multiple outlets.");
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<StrategicEdgeId,SuefLakeMouthConnection>(result);
    }

    // Only unambiguous, single-basin inland components qualify for
    // same-water-level return suppression. The legacy policy retains
    // its wider component membership via the default parameter.
    internal static Dictionary<StrategicVertexId,StrategicCellId> UnambiguousLakeVertices(
        StrategicTopology topology,SuefRetentionTopologyAudit geometry,bool singleBasinOnly=false)
    {
        int I(ulong id)=>checked((int)id-1);
        // Match the existing edge-connected retained-water components, not
        // basin labels or the original ocean. Corner contact is not a merge.
        var water=geometry.Geometry.Where(g=>SuefRetentionTopologyAudit.IsLake(g.RefinedTerrain))
            .Select(g=>g.Previous.Tile.FineStrategicCellId).ToHashSet();
        var component=new Dictionary<StrategicCellId,StrategicCellId>();
        foreach(var lake in geometry.Lakes)
        {
            var ready=new Queue<StrategicCellId>();
            if(!water.Contains(lake.Id)||!component.TryAdd(lake.Id,lake.Id))
                throw new InvalidOperationException("Invalid retained lake component.");
            ready.Enqueue(lake.Id);
            while(ready.TryDequeue(out var at))
                foreach(var next in topology.Cells[I(at.Value)].AdjacentCellIds)
                    if(water.Contains(next)&&component.TryAdd(next,lake.Id))ready.Enqueue(next);
        }
        if(component.Count!=water.Count)throw new InvalidOperationException("Incomplete retained lake membership.");
        // Exclude ambiguous corner contacts and coastal lake components.
        // The old DAG attribution remains the fallback for such reaches.
        var coastal=geometry.Lakes.Where(l=>l.TouchesOriginalWater||(singleBasinOnly&&l.BasinCount!=1)).Select(l=>l.Id).ToHashSet();
        var vertexLake=new Dictionary<StrategicVertexId,StrategicCellId>();
        foreach(var v in topology.Vertices)
        {
            var lakes=v.IncidentCellIds.Where(component.ContainsKey).Select(c=>component[c]).Distinct().ToArray();
            if(lakes.Length==1&&!coastal.Contains(lakes[0]))vertexLake.Add(v.Id,lakes[0]);
        }
        return vertexLake;
    }

}
