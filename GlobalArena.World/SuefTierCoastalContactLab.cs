namespace GlobalArena.World;

/// <summary>Detached adapter for split coastal junctions only. Keep the
/// ordinary coastal abstraction unchanged. A sea contact is a distinct
/// terminal link, not a new territorial edge or a waterfall by itself.</summary>
public static class SuefTierCoastalContactLab
{
    public static SuefSparseHydraulicJunctionLab.Graph Attach(
        SuefSparseHydraulicJunctionLab.Graph graph,
        IReadOnlyDictionary<StrategicVertexId,int> oceanBankNodes,long seaLevelRaw)
    {
        ArgumentNullException.ThrowIfNull(graph);ArgumentNullException.ThrowIfNull(oceanBankNodes);
        if(oceanBankNodes.Count==0)return graph;
        long sea=checked(2L*seaLevelRaw);
        var nodes=graph.Nodes.ToList();var links=graph.Links.ToList();var sources=graph.Sources.ToList();
        var groups=graph.Nodes.GroupBy(n=>n.Vertex).ToDictionary(g=>g.Key,g=>g.ToArray());
        int replacedElevated=0;
        foreach(var pair in oceanBankNodes.OrderBy(p=>p.Key.Value))
        {
            if(!groups.TryGetValue(pair.Key,out var group)||group.Length<2||
                !group.Any(n=>n.Index==pair.Value)||group.Count(n=>n.Coast)!=1)
                throw new ArgumentException("Require a split mixed junction with one legacy root.");
            var old=group.Single(n=>n.Coast);
            if(old.FloorSumRaw>sea)replacedElevated++;
            nodes[old.Index]=old with {Coast=false};
            int root=nodes.Count;
            nodes.Add(new(root,pair.Key,sea,true));sources.Add(0L);
            // The ocean-side radial fan from its submerged center to
            // its corner cannot connect below that corner's elevation.
            // A below-datum bank contacts sea at datum, not at its bed.
            long sill=Math.Max(sea,nodes[pair.Value].FloorSumRaw);
            links.Add(new(pair.Value,root,sill,null){SeaContact=true});
        }
        return graph with {Nodes=Array.AsReadOnly(nodes.ToArray()),Links=Array.AsReadOnly(links.ToArray()),
            Sources=Array.AsReadOnly(sources.ToArray()),ExtraNodes=graph.ExtraNodes+oceanBankNodes.Count,
            ElevatedCoastalRoots=graph.ElevatedCoastalRoots-replacedElevated};
    }

    public static SuefSparseHydraulicJunctionLab.Graph Attach(
        StrategicTopology topology,SuefSparseHydraulicJunctionLab.Graph graph,
        IReadOnlySet<StrategicCellId> ocean,long seaLevelRaw)
    {
        var corners=graph.CornerNodes??throw new ArgumentException("Require bank corner mapping.");
        var contacts=new Dictionary<StrategicVertexId,int>();
        foreach(var v in topology.Vertices)
        {
            if(!v.IncidentCellIds.Any(ocean.Contains)||v.IncidentCellIds.All(ocean.Contains))continue;
            if(v.IncidentCellIds.Select(c=>corners[(v.Id,c)]).Distinct().Count()<2)continue;
            int wet=v.IncidentCellIds.Where(ocean.Contains).Select(c=>corners[(v.Id,c)])
                .OrderBy(i=>graph.Nodes[i].FloorSumRaw).ThenBy(i=>i).First();
            contacts.Add(v.Id,wet);
        }
        return Attach(graph,contacts,seaLevelRaw);
    }

    public static IReadOnlySet<int> BelowDatumLandCorners(StrategicTopology topology,
        SuefSparseHydraulicJunctionLab.Graph graph,SuefFaultBankRelief relief,
        IReadOnlySet<StrategicCellId> ocean,long seaLevelRaw)
    {
        var corners=graph.CornerNodes??throw new ArgumentException("Require bank corner mapping.");
        return topology.Cells.Where(c=>!ocean.Contains(c.Id)&&relief.Center(c.Id)<seaLevelRaw)
            .SelectMany(c=>c.IncidentVertexIds.Select(v=>corners[(v,c.Id)])).ToHashSet();
    }
}
