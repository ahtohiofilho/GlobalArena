namespace GlobalArena.World;

/// <summary>Detached tier basin routing and loss replay. Reuse the existing
/// lake balance equation; no canonical lake footprint or climate inputs.
/// Links retain their own identity even at a shared physical vertex.</summary>
public static class SuefTierWaterBalanceLab
{
    public sealed record Flow(int Link,int From,int To,long Raw);
    public sealed record BasinBalance(int Basin,SuefLakeBalance Balance);
    public sealed record Drop(int Link,StrategicVertexId Vertex,long LedgeSumRaw,long TailwaterSumRaw,long FlowRaw);
    public sealed record Result(IReadOnlyList<Flow> Flows,IReadOnlyList<BasinBalance> Basins,
        IReadOnlyList<Drop> FreeDrops,long InputRaw,long LossRaw,long CoastalRaw);

    public static Result Replay(SuefSparseHydraulicJunctionLab.Graph graph,
        SuefSparseHydraulicJunctionLab.Result solution,SuefTierBasinContractLab.Audit audit,
        IReadOnlyDictionary<int,IReadOnlyList<SuefLakeAreaBand>> bands)
    {
        ArgumentNullException.ThrowIfNull(audit);ArgumentNullException.ThrowIfNull(bands);
        var ids=audit.Basins.Select(b=>b.Id).ToHashSet();
        if(bands.Keys.Any(id=>!ids.Contains(id)))throw new ArgumentException("Unknown basin bands.");
        return Replay(graph,solution,audit,(basin,supply)=>
            SuefLakeEquilibrium.Solve(supply,basin.LevelSumRaw,
                bands.TryGetValue(basin.Id,out var supplied)?supplied:Array.Empty<SuefLakeAreaBand>()));
    }

    // Same oriented drainage and conservation; only the basin area/loss
    // evaluator varies in the detached hypsometry comparison.
    internal static Result Replay(SuefSparseHydraulicJunctionLab.Graph graph,
        SuefSparseHydraulicJunctionLab.Result solution,SuefTierBasinContractLab.Audit audit,
        Func<SuefTierBasinContractLab.Basin,long,SuefLakeBalance> solve)
    {
        ArgumentNullException.ThrowIfNull(graph);ArgumentNullException.ThrowIfNull(solution);
        ArgumentNullException.ThrowIfNull(audit);ArgumentNullException.ThrowIfNull(solve);
        var parent=solution.ParentLinks?.ToArray()??throw new ArgumentException("Missing initial escape paths.");
        int n=graph.Nodes.Count;
        var levels=solution.EscapeLevels;
        if(parent.Length!=n||levels.Count!=n||graph.Sources.Count!=n)throw new ArgumentException("Incomplete graph solution.");
        var adjacent=Enumerable.Range(0,n).Select(_=>new List<(int To,int Link)>()).ToArray();
        for(int i=0;i<graph.Links.Count;i++)
        {
            var e=graph.Links[i];
            adjacent[e.A].Add((e.B,i));adjacent[e.B].Add((e.A,i));
        }
        int Other(int link,int node)
        {
            var e=graph.Links[link];
            if(e.A==node)return e.B;
            if(e.B==node)return e.A;
            throw new InvalidOperationException("Link not incident to route node.");
        }
        var owner=Enumerable.Repeat(-1,n).ToArray();
        var outlets=new Dictionary<int,SuefTierBasinContractLab.Basin>();
        foreach(var b in audit.Basins)
        {
            foreach(int i in b.Nodes)
            {
                if(owner[i]!=-1||graph.Nodes[i].Coast||levels[i]!=b.LevelSumRaw)
                    throw new InvalidOperationException("Invalid or overlapping basin membership.");
                owner[i]=b.Id;
            }
            if(owner[b.OutletFrom]!=b.Id||Other(b.OutletLink,b.OutletFrom)!=b.OutletTo||
                (levels[b.OutletTo]>b.LevelSumRaw||levels[b.OutletTo]==b.LevelSumRaw&&!graph.Nodes[b.OutletTo].Coast)||
                graph.Links[b.OutletLink].SillSumRaw>b.LevelSumRaw)
                throw new InvalidOperationException("Invalid tier basin outlet.");
            outlets.Add(b.OutletFrom,b);
            parent[b.OutletFrom]=b.OutletLink;
            var visited=new HashSet<int>{b.OutletFrom};
            var queue=new Queue<int>();queue.Enqueue(b.OutletFrom);
            while(queue.TryDequeue(out int at))
                foreach(var (to,link) in adjacent[at].OrderBy(l=>graph.Links[l.Link].Edge?.Value??0UL).ThenBy(l=>l.Link))
                    if(owner[to]==b.Id&&graph.Links[link].SillSumRaw<=b.LevelSumRaw&&visited.Add(to))
                    {parent[to]=link;queue.Enqueue(to);}
            if(visited.Count!=b.Nodes.Count)throw new InvalidOperationException("Incomplete tier basin orientation.");
        }
        var indegree=new int[n];var target=new int[n];
        for(int i=0;i<n;i++)
        {
            target[i]=parent[i]<0?-1:Other(parent[i],i);
            if(graph.Nodes[i].Coast!=(target[i]<0))throw new InvalidOperationException("Unexpected terminal.");
            if(target[i]>=0)
            {
                if(levels[target[i]]>levels[i]||graph.Links[parent[i]].SillSumRaw>levels[i])
                    throw new InvalidOperationException("Route exceeds escape head.");
                indegree[target[i]]++;
            }
        }
        var ready=new PriorityQueue<int,int>();
        for(int i=0;i<n;i++)if(indegree[i]==0)ready.Enqueue(i,i);
        var water=graph.Sources.ToArray();
        var flows=new List<Flow>();var balances=new List<BasinBalance>();
        long coast=0,loss=0;int processed=0;
        while(ready.TryDequeue(out int at,out _))
        {
            processed++;
            long remaining=water[at];
            if(outlets.TryGetValue(at,out var basin))
            {
                var balance=solve(basin,remaining);
                if(balance.OutletRaw+balance.LossRaw!=remaining)throw new InvalidOperationException("Unbalanced basin.");
                balances.Add(new(basin.Id,balance));remaining=balance.OutletRaw;
                loss=checked(loss+balance.LossRaw);
            }
            int to=target[at];
            if(to<0){coast=checked(coast+remaining);continue;}
            flows.Add(new(parent[at],at,to,remaining));
            water[to]=checked(water[to]+remaining);
            if(--indegree[to]==0)ready.Enqueue(to,to);
        }
        long input=graph.Sources.Sum();
        if(processed!=n||checked(coast+loss)!=input||balances.Count!=audit.Basins.Count)
            throw new InvalidOperationException("Tier replay cycle or mass imbalance.");
        // Escape head remains a conservative upper bound for tailwater in
        // this static witness. Do not infer a new drop by lowering a lake
        // without solving the revised routing and local flow geometry.
        var drops=flows.Where(f=>f.Raw>0&&graph.Links[f.Link].Vertical&&
            graph.Nodes[f.From].FloorSumRaw>graph.Nodes[f.To].FloorSumRaw&&
            levels[f.From]==graph.Nodes[f.From].FloorSumRaw&&levels[f.To]<levels[f.From])
            .Select(f=>new Drop(f.Link,graph.Nodes[f.From].Vertex,levels[f.From],levels[f.To],f.Raw)).ToArray();
        return new(Array.AsReadOnly(flows.OrderBy(f=>f.From).ToArray()),
            Array.AsReadOnly(balances.OrderBy(b=>b.Basin).ToArray()),Array.AsReadOnly(drops),
            input,loss,coast);
    }

    // Conservative whole-tile witness only. Use actual bank samples and
    // center height for each assigned tile. The caller supplies loss
    // demand in runoff units; no climate calibration is implied.
    public static IReadOnlyDictionary<int,IReadOnlyList<SuefLakeAreaBand>> WholeTileBands(
        StrategicTopology topology,SuefFaultBankRelief relief,
        IReadOnlyDictionary<int,IReadOnlyList<StrategicCellId>> tiles,long fullLossRaw)
    {
        if(fullLossRaw<0)throw new ArgumentOutOfRangeException(nameof(fullLossRaw));
        return WholeTileBands(topology,relief,tiles,_=>fullLossRaw);
    }

    public static IReadOnlyDictionary<int,IReadOnlyList<SuefLakeAreaBand>> WholeTileBands(
        StrategicTopology topology,SuefFaultBankRelief relief,
        IReadOnlyDictionary<int,IReadOnlyList<StrategicCellId>> tiles,Func<StrategicCellId,long> lossAt)
    {
        ArgumentNullException.ThrowIfNull(lossAt);
        var assigned=new HashSet<StrategicCellId>();
        var result=new Dictionary<int,IReadOnlyList<SuefLakeAreaBand>>();
        foreach(var pair in tiles)
        {
            var rows=new List<SuefLakeAreaBand>();
            foreach(var id in pair.Value)
            {
                if(!assigned.Add(id))throw new ArgumentException("Duplicate basin tile.");
                long lo=relief.Center(id),hi=lo;
                foreach(var edge in topology.Cells[checked((int)id.Value-1)].IncidentEdgeIds)
                {
                    var p=relief.Bank(edge,id);
                    for(int j=0;j<5;j++){lo=Math.Min(lo,p.At(j));hi=Math.Max(hi,p.At(j));}
                }
                long floor=checked(2*lo),full=Math.Max(checked(floor+1),checked(2*hi));
                long loss=lossAt(id);
                if(loss<0)throw new ArgumentOutOfRangeException(nameof(lossAt));
                rows.Add(new(floor,full,1_000_000L,loss));
            }
            result.Add(pair.Key,Array.AsReadOnly(rows.ToArray()));
        }
        return new System.Collections.ObjectModel.ReadOnlyDictionary<int,IReadOnlyList<SuefLakeAreaBand>>(result);
    }
}
