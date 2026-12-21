namespace GlobalArena.World;

/// <summary>Detached compatibility audit of equal-escape basin components
/// on bank tiers. No basin orientation, evaporation or canonical activation.
/// An outlet is a graph link; a vertical outlet has no physical edge ID.</summary>
public static class SuefTierBasinContractLab
{
    public sealed record Basin(int Id,long LevelSumRaw,IReadOnlyList<int> Nodes,
        int OutletLink,int OutletFrom,int OutletTo);
    public sealed record Audit(IReadOnlyList<Basin> Basins,int MultipleBasinVertices,
        int VerticalOutlets,int RepeatedPhysicalOutletEdges);

    public static Audit Read(SuefSparseHydraulicJunctionLab.Graph graph,
        SuefSparseHydraulicJunctionLab.Result solution,long seaLevelRaw,IReadOnlySet<int>? belowDatumLandCorners=null)
    {
        ArgumentNullException.ThrowIfNull(graph);ArgumentNullException.ThrowIfNull(solution);
        int n=graph.Nodes.Count;
        var level=solution.EscapeLevels;
        if(level.Count!=n)throw new ArgumentException("Incomplete escape levels.");
        long sea=checked(2L*seaLevelRaw);
        var adjacent=Enumerable.Range(0,n).Select(_=>new List<(int To,int Link)>()).ToArray();
        for(int i=0;i<graph.Links.Count;i++)
        {
            var e=graph.Links[i];
            adjacent[e.A].Add((e.B,i));adjacent[e.B].Add((e.A,i));
        }
        var visited=new bool[n];var basins=new List<Basin>();
        for(int start=0;start<n;start++)
        {
            if(visited[start]||graph.Nodes[start].Coast)continue;
            long spill=level[start];
            var members=new List<int>();var pending=new Queue<int>();
            pending.Enqueue(start);visited[start]=true;
            while(pending.TryDequeue(out int at))
            {
                members.Add(at);
                foreach(var (to,link) in adjacent[at])
                    if(!visited[to]&&!graph.Nodes[to].Coast&&level[to]==spill&&graph.Links[link].SillSumRaw<=spill)
                    {visited[to]=true;pending.Enqueue(to);}
            }
            // Preserve the existing connected-ocean exception: a land
            // depression below sea datum can retain water at sea level.
            bool atSea=spill<=sea;
            if((atSea&&(belowDatumLandCorners is null||!members.Any(belowDatumLandCorners.Contains)))||
                !members.Any(i=>graph.Nodes[i].FloorSumRaw<spill))continue;
            var exits=members.SelectMany(from=>adjacent[from]
                .Where(l=>(level[l.To]<spill||atSea&&graph.Nodes[l.To].Coast&&level[l.To]==spill)&&graph.Links[l.Link].SillSumRaw<=spill)
                .Select(l=>(From:from,l.To,l.Link)))
                .OrderBy(l=>graph.Links[l.Link].SillSumRaw).ThenBy(l=>level[l.To])
                .ThenBy(l=>graph.Links[l.Link].Edge?.Value??0UL).ThenBy(l=>l.From).ThenBy(l=>l.Link).ToArray();
            if(exits.Length==0)throw new InvalidOperationException("Tier basin lacks an external spill outlet.");
            var exit=exits[0];
            basins.Add(new(start,spill,Array.AsReadOnly(members.OrderBy(i=>i).ToArray()),
                exit.Link,exit.From,exit.To));
        }
        int multi=basins.SelectMany(b=>b.Nodes.Select(i=>(graph.Nodes[i].Vertex,b.Id)))
            .GroupBy(x=>x.Vertex).Count(g=>g.Select(x=>x.Id).Distinct().Count()>1);
        var outlets=basins.Select(b=>graph.Links[b.OutletLink]).ToArray();
        int repeated=outlets.Where(l=>l.Edge.HasValue).GroupBy(l=>l.Edge!.Value).Count(g=>g.Count()>1);
        return new(Array.AsReadOnly(basins.ToArray()),multi,outlets.Count(l=>l.Vertical),repeated);
    }

    // The existing whole-tile criterion is retained, but each cell must
    // consult its own bank tier. A physical vertex alone is insufficient.
    // Fixed reference centers keep this a matched compatibility witness.
    public static IReadOnlyDictionary<int,IReadOnlyList<StrategicCellId>> WholeTileWitnesses(
        StrategicTopology topology,SuefPhysicalReliefProjection reference,
        SuefSparseHydraulicJunctionLab.Graph graph,Audit audit,long seaLevelRaw,
        IReadOnlySet<StrategicCellId>? oceanTiles=null,SuefFaultBankRelief? relief=null)
    {
        var corners=graph.CornerNodes??throw new ArgumentException("Require incident corner mapping.");
        if(reference.Tiles.Count!=topology.Cells.Count)throw new ArgumentException("Require matching reference.");
        var owners=new Dictionary<int,int>();
        foreach(var basin in audit.Basins)
            foreach(int node in basin.Nodes)owners.Add(node,basin.Id);
        var by=audit.Basins.ToDictionary(b=>b.Id);
        var result=audit.Basins.ToDictionary(b=>b.Id,_=>new List<StrategicCellId>());
        foreach(var cell in topology.Cells)
        {
            long h=relief?.Center(cell.Id)??reference.Tiles[checked((int)cell.Id.Value-1)].CenterRaw;
            if(oceanTiles is null?h<=seaLevelRaw:oceanTiles.Contains(cell.Id))continue;
            int? owner=null;bool all=true;
            foreach(var v in cell.IncidentVertexIds)
            {
                if(!corners.TryGetValue((v,cell.Id),out int node)||!owners.TryGetValue(node,out int id)||
                    owner.HasValue&&owner.Value!=id){all=false;break;}
                owner=id;
            }
            if(all&&owner.HasValue&&checked(2L*h)<by[owner.Value].LevelSumRaw)
                result[owner.Value].Add(cell.Id);
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<int,IReadOnlyList<StrategicCellId>>(
            result.ToDictionary(p=>p.Key,p=>(IReadOnlyList<StrategicCellId>)Array.AsReadOnly(p.Value.OrderBy(c=>c.Value).ToArray())));
    }
}
