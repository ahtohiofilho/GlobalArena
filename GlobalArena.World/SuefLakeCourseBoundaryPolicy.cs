using System.Collections.Frozen;

namespace GlobalArena.World;

public sealed record SuefLakeCourseBoundaries(
    IReadOnlySet<StrategicEdgeId> Inlets,IReadOnlySet<StrategicEdgeId> SameLakeReturns);

/// <summary>Receiving-body boundaries for river classification only.
/// The physical residual drainage and lake water balance remain intact.</summary>
public static class SuefLakeCourseBoundaryPolicy
{
    public static SuefLakeCourseBoundaries Compute(StrategicTopology topology,
        SuefRetentionTopologyAudit geometry,IReadOnlyList<SuefIntegratedRiverReading> edges,long localCutoff)
    {
        var vertices=SuefLakeMouthAttribution.UnambiguousLakeVertices(topology,geometry);
        var singleBasin=geometry.Lakes.Where(l=>l.BasinCount==1&&!l.TouchesOriginalWater)
            .Select(l=>l.Id).ToHashSet();
        return Resolve(edges,vertices,singleBasin,localCutoff);
    }

    // A return is a witnessed directed excursion from and back to the
    // same inland, single-basin lake. Preserve a potentially independent
    // terrestrial course if a visible-scale lateral feeder joins it.
    public static SuefLakeCourseBoundaries Resolve(IReadOnlyList<SuefIntegratedRiverReading> edges,
        IReadOnlyDictionary<StrategicVertexId,StrategicCellId> vertices,
        IReadOnlySet<StrategicCellId> singleBasin,long localCutoff)
    {
        if(localCutoff<=0)throw new ArgumentOutOfRangeException(nameof(localCutoff));
        var inlets=edges.Where(e=>e.Role==SuefRetentionEdgeRole.LakeInlet)
            .Select(e=>e.Residual.Edge).ToHashSet();
        var returns=new HashSet<StrategicEdgeId>();
        var outgoing=edges.ToDictionary(e=>e.Residual.From);
        var incoming=edges.ToLookup(e=>e.Residual.To);
        foreach(var row in edges.Where(e=>e.Role==SuefRetentionEdgeRole.LakeToLakeContact))
        {
            var e=row.Residual;
            if(!vertices.TryGetValue(e.From,out var a)||!vertices.TryGetValue(e.To,out var b))continue;
            if(a!=b)inlets.Add(e.Edge);
            else if(singleBasin.Contains(a))returns.Add(e.Edge);
        }
        foreach(var start in edges.Where(e=>e.Role==SuefRetentionEdgeRole.LakeOutlet))
        {
            if(!vertices.TryGetValue(start.Residual.From,out var lake)||!singleBasin.Contains(lake))continue;
            var path=new List<StrategicEdgeId>{start.Residual.Edge};
            var current=start;
            while(outgoing.TryGetValue(current.Residual.To,out var next))
            {
                // A separate visible-scale feeder may establish a real
                // stream here. Do not erase it or its downstream route.
                if(incoming[current.Residual.To].Any(e=>e.Residual.Edge!=current.Residual.Edge&&
                    e.Residual.FlowRaw>=localCutoff))break;
                if(next.Role is not (SuefRetentionEdgeRole.TerrestrialRiver or SuefRetentionEdgeRole.LakeInlet))break;
                path.Add(next.Residual.Edge);
                if(path.Count>edges.Count)throw new InvalidOperationException("Cycle in residual lake course.");
                if(next.Role==SuefRetentionEdgeRole.LakeInlet)
                {
                    if(vertices.TryGetValue(next.Residual.To,out var target)&&target==lake)
                        returns.UnionWith(path);
                    break;
                }
                current=next;
            }
        }
        return new(inlets.ToFrozenSet(),returns.ToFrozenSet());
    }
}
