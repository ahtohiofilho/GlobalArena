using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal readonly record struct FoundationElectricalEndpoint(CivilizationId Owner,PhysicalTacticalTileId Node);
internal sealed record FoundationElectricalSupply(FoundationElectricalEndpoint Site,ulong AvailableMicro);
internal sealed record FoundationElectricalDemand(FoundationElectricalEndpoint Site,ulong RequestedMicro);
internal sealed record FoundationElectricalDispatch(FoundationElectricalEndpoint Seller,FoundationElectricalEndpoint Buyer,
    FoundationElectricalTransferQuote Transfer);
internal sealed record FoundationElectricalSupplyBalance(FoundationElectricalSupply Supply,ulong InjectedMicro)
{
    internal ulong UnusedMicro=>Supply.AvailableMicro-InjectedMicro;
}
internal sealed record FoundationElectricalDemandBalance(FoundationElectricalDemand Demand,ulong DeliveredMicro)
{
    internal ulong UnservedMicro=>Demand.RequestedMicro-DeliveredMicro;
}
internal sealed record FoundationElectricalLineBalance(FoundationElectricalLine Line,ulong UsedMicro)
{
    internal ulong RemainingMicro=>Line.CapacityMicroPerTurn-UsedMicro;
}
internal sealed record FoundationElectricalBalance(
    IReadOnlyList<FoundationElectricalDispatch> Dispatch,
    IReadOnlyList<FoundationElectricalSupplyBalance> Supply,
    IReadOnlyList<FoundationElectricalDemandBalance> Demand,
    IReadOnlyList<FoundationElectricalLineBalance> Lines,int Rounds,long PairChecks)
{
    // PairChecks retains its original logical all-pairs count for
    // canonical replay/digests. These diagnostics measure actual work.
    internal long EvaluatedPairs {get;init;}
    internal long RouteSearches {get;init;}
    internal long TreeReuses {get;init;}
    internal BigInteger InjectedMicro=>Supply.Aggregate(BigInteger.Zero,(s,r)=>s+r.InjectedMicro);
    internal BigInteger DeliveredMicro=>Demand.Aggregate(BigInteger.Zero,(s,r)=>s+r.DeliveredMicro);
    internal BigInteger LossMicro=>Dispatch.Aggregate(BigInteger.Zero,(s,r)=>s+r.Transfer.LossMicro);
}

// Detached physical dispatch reference, not an economic price solver.
// Each round derives all pair requests against the SAME opening residual
// resources. Oversubscribed supplies, demands and lines share integer
// quotas proportionally to claims. Only after all quotas are computed
// does the batch consume resources. A bounded residual pass can recover
// unused quotas and use alternative routes around saturated lines.
// No guaranteed optimum or monetary settlement.
internal static class FoundationElectricalBalancing
{
    private sealed record Proposal(int Seller,int Buyer,FoundationElectricalRoute Route,
        FoundationElectricalTransferQuote Quote);

    internal static FoundationElectricalBalance Dispatch(FoundationElectricalNetwork network,
        IEnumerable<FoundationElectricalSupply> supply,IEnumerable<FoundationElectricalDemand> demand,
        int maxRounds,long maxPairChecks)
        =>DispatchCore(network,supply,demand,maxRounds,maxPairChecks,false);

    // Matched qualification arm. Only the routing enumeration differs;
    // the allocation, rounding and settlement algorithm is shared.
    internal static FoundationElectricalBalance DispatchPairwiseReference(FoundationElectricalNetwork network,
        IEnumerable<FoundationElectricalSupply> supply,IEnumerable<FoundationElectricalDemand> demand,
        int maxRounds,long maxPairChecks)
        =>DispatchCore(network,supply,demand,maxRounds,maxPairChecks,true);

    private static FoundationElectricalBalance DispatchCore(FoundationElectricalNetwork network,
        IEnumerable<FoundationElectricalSupply> supply,IEnumerable<FoundationElectricalDemand> demand,
        int maxRounds,long maxPairChecks,bool pairwiseReference)
    {
        ArgumentNullException.ThrowIfNull(network);
        ArgumentNullException.ThrowIfNull(supply);
        ArgumentNullException.ThrowIfNull(demand);
        if(maxRounds is <1 or >8 || maxPairChecks<0)
            throw new ArgumentOutOfRangeException(nameof(maxRounds));
        var supplyRows=supply.ToArray();var demandRows=demand.ToArray();
        if(supplyRows.Any(r=>r is null) || demandRows.Any(r=>r is null) ||
            supplyRows.Select(r=>r.Site).Distinct().Count()!=supplyRows.Length ||
            demandRows.Select(r=>r.Site).Distinct().Count()!=demandRows.Length)
            throw new ArgumentException("Require unique owner/site offers and requests.");
        foreach(var row in supplyRows)network.RequireEndpoint(row.Site.Owner,row.Site.Node);
        foreach(var row in demandRows)network.RequireEndpoint(row.Site.Owner,row.Site.Node);
        var sellers=supplyRows.OrderBy(r=>r.Site.Owner.Value).ThenBy(r=>r.Site.Node.FineStrategicCellId.Value).ToArray();
        var buyers=demandRows.OrderBy(r=>r.Site.Owner.Value).ThenBy(r=>r.Site.Node.FineStrategicCellId.Value).ToArray();
        // The graph is undirected for each operator's permitted lines.
        // Share a candidate list across generators in the same actual
        // component. An isolated node can still serve its local demand.
        var positiveBuyers=Enumerable.Range(0,buyers.Length).Where(j=>buyers[j].RequestedMicro>0UL).ToArray();
        var buyersByNode=positiveBuyers.ToLookup(j=>buyers[j].Site.Node);
        var components=new Dictionary<(CivilizationId,PhysicalTacticalTileId),int[]>();
        var admitted=Enumerable.Repeat(Array.Empty<int>(),sellers.Length).ToArray();
        var trees=new Dictionary<int,FoundationElectricalNetwork.RouteTree>();
        // Cache only bounded predecessor storage, never truncate routing
        // or allocation because a tree does not fit the cache.
        const int cacheEdgeBudget=65_536;
        int cachedEdges=0;
        long routeSearches=0,treeReuses=0,evaluatedPairs=0;
        void Cache(int i,FoundationElectricalNetwork.RouteTree tree)
        {
            if(tree.EdgeCount>cacheEdgeBudget-cachedEdges)return;
            trees.Add(i,tree);cachedEdges+=tree.EdgeCount;
        }
        BigInteger pairBound=BigInteger.Zero;
        for(int i=0;i<sellers.Length;i++)
        {
            if(sellers[i].AvailableMicro==0UL||positiveBuyers.Length==0)continue;
            var site=sellers[i].Site;
            if(pairwiseReference)admitted[i]=positiveBuyers;
            else
            {
                if(!components.TryGetValue((site.Owner,site.Node),out var candidates))
                {
                    var tree=network.BuildRouteTree(site.Owner,site.Node);
                    routeSearches++;
                    var nodes=tree.Nodes.ToArray();
                    candidates=nodes.SelectMany(n=>buyersByNode[n]).OrderBy(j=>j).ToArray();
                    foreach(var node in nodes)components.Add((site.Owner,node),candidates);
                    if(candidates.Length>0)Cache(i,tree);
                }
                admitted[i]=candidates;
            }
            pairBound+=admitted[i].Length;
            if(pairBound*maxRounds>maxPairChecks)
                throw new InvalidOperationException("Electrical dispatch pair-check budget exceeded.");
        }
        var leftSupply=sellers.Select(r=>r.AvailableMicro).ToArray();
        var leftDemand=buyers.Select(r=>r.RequestedMicro).ToArray();
        var leftLines=network.Lines.ToDictionary(l=>l.Edge,l=>l.CapacityMicroPerTurn);
        var dispatch=new List<FoundationElectricalDispatch>();
        int rounds=0;
        long pairChecks=0;
        while(rounds<maxRounds && leftSupply.Any(q=>q>0UL) && leftDemand.Any(q=>q>0UL))
        {
            rounds++;
            var proposals=new List<Proposal>();
            var supplyClaims=new BigInteger[sellers.Length];
            var demandClaims=new BigInteger[buyers.Length];
            var lineClaims=new Dictionary<PhysicalTacticalEdgeId,BigInteger>();
            // Preserve the legacy logical count without enumerating
            // disconnected pairs; it is included in the canonical digest.
            pairChecks=checked(pairChecks+(long)leftSupply.Count(q=>q>0UL)*leftDemand.Count(q=>q>0UL));
            for(int i=0;i<sellers.Length;i++)
            {
                if(leftSupply[i]==0UL||admitted[i].Length==0)continue;
                var seller=sellers[i].Site;
                FoundationElectricalNetwork.RouteTree? tree=null;
                if(!pairwiseReference)
                {
                    if(!admitted[i].Any(j=>leftDemand[j]>0UL))continue;
                    if(trees.TryGetValue(i,out tree))treeReuses++;
                    else
                    {
                        tree=network.BuildRouteTree(seller.Owner,seller.Node,l=>leftLines[l.Edge]>0UL,
                            admitted[i].Where(j=>leftDemand[j]>0UL).Select(j=>buyers[j].Site.Node));
                        routeSearches++;
                        Cache(i,tree);
                    }
                }
                foreach(int j in admitted[i])
                {
                    if(leftDemand[j]==0UL)continue;
                    evaluatedPairs++;
                    var buyer=buyers[j].Site;
                    // Same seller/operator-specific canonical minimum-hop
                    // witness and exact Fit; no geographical aggregation.
                    if(pairwiseReference)routeSearches++;
                    var route=pairwiseReference?
                        network.FindRoute(seller.Owner,seller.Node,buyer.Node,l=>leftLines[l.Edge]>0UL):
                        tree!.RouteTo(buyer.Node);
                    if(route is null)continue;
                    var quote=Fit(route,leftSupply[i],leftDemand[j],e=>leftLines[e]);
                    if(quote is null)continue;
                    proposals.Add(new(i,j,route,quote));
                    supplyClaims[i]+=quote.InjectedMicro;
                    demandClaims[j]+=quote.DeliveredMicro;
                    foreach(var leg in quote.Legs)
                    {
                        var edge=leg.Crossing.Line.Edge;
                        lineClaims[edge]=lineClaims.GetValueOrDefault(edge)+leg.InputMicro;
                    }
                }
            }
            if(proposals.Count==0)break;
            var batch=new List<Proposal>();
            foreach(var p in proposals)
            {
                int i=p.Seller,j=p.Buyer;
                var lineQuota=p.Quote.Legs.ToDictionary(l=>l.Crossing.Line.Edge,
                    l=>Share(leftLines[l.Crossing.Line.Edge],l.InputMicro,lineClaims[l.Crossing.Line.Edge]));
                var quote=Fit(p.Route,Share(leftSupply[i],p.Quote.InjectedMicro,supplyClaims[i]),
                    Share(leftDemand[j],p.Quote.DeliveredMicro,demandClaims[j]),e=>lineQuota[e]);
                if(quote is not null)batch.Add(p with {Quote=quote});
            }
            // No arbitrary priority on the last indivisible micro-unit.
            // If floor quotas make no progress, report the remaining gap.
            if(batch.Count==0)break;
            bool saturated=false;
            foreach(var p in batch)
            {
                var q=p.Quote;
                leftSupply[p.Seller]=checked(leftSupply[p.Seller]-q.InjectedMicro);
                leftDemand[p.Buyer]=checked(leftDemand[p.Buyer]-q.DeliveredMicro);
                foreach(var leg in q.Legs)
                {
                    var edge=leg.Crossing.Line.Edge;
                    leftLines[edge]=checked(leftLines[edge]-leg.InputMicro);
                    saturated|=leftLines[edge]==0UL;
                }
                dispatch.Add(new(sellers[p.Seller].Site,buyers[p.Buyer].Site,q));
            }
            // Within a close, adjacency can only shrink when a line
            // saturates. Positive capacity changes do not alter BFS.
            // Rebuild trees on saturation; never reuse across rights,
            // construction, degradation or turn boundaries.
            if(saturated){trees.Clear();cachedEdges=0;}
        }
        var result=new FoundationElectricalBalance(Array.AsReadOnly(dispatch.ToArray()),
            Array.AsReadOnly(sellers.Select((r,i)=>new FoundationElectricalSupplyBalance(r,r.AvailableMicro-leftSupply[i])).ToArray()),
            Array.AsReadOnly(buyers.Select((r,i)=>new FoundationElectricalDemandBalance(r,r.RequestedMicro-leftDemand[i])).ToArray()),
            Array.AsReadOnly(network.Lines.Select(l=>new FoundationElectricalLineBalance(l,l.CapacityMicroPerTurn-leftLines[l.Edge])).ToArray()),
            rounds,pairChecks){EvaluatedPairs=evaluatedPairs,RouteSearches=routeSearches,TreeReuses=treeReuses};
        if(result.InjectedMicro!=result.DeliveredMicro+result.LossMicro)
            throw new InvalidOperationException("Electrical dispatch does not conserve energy.");
        return result;
    }

    private static ulong Share(ulong resource,ulong claim,BigInteger total)
        =>total<=resource?claim:checked((ulong)((BigInteger)resource*claim/total));

    // Invert the exact per-leg integer floor, from destination to source.
    // This avoids floating point and a per-micro-unit allocation loop.
    // Then take the smallest injection yielding the feasible delivery,
    // so a sub-quantum loss never consumes electricity pointlessly.
    private static FoundationElectricalTransferQuote? Fit(FoundationElectricalRoute route,
        ulong supplyLimit,ulong demandLimit,Func<PhysicalTacticalEdgeId,ulong> lineLimit)
    {
        if(supplyLimit==0UL || demandLimit==0UL)return null;
        UInt128 scale=FoundationElectricalNetwork.RetentionScale;
        ulong upper=demandLimit;
        for(int k=route.Crossings.Count-1;k>=0;k--)
        {
            var line=route.Crossings[k].Line;
            UInt128 inverse=(((UInt128)upper+1U)*scale-1U)/line.RetentionMicro;
            ulong bound=inverse>ulong.MaxValue?ulong.MaxValue:(ulong)inverse;
            upper=Math.Min(bound,Math.Min(line.CapacityMicroPerTurn,lineLimit(line.Edge)));
        }
        upper=Math.Min(upper,supplyLimit);
        if(upper==0UL)return null;
        var maximum=route.Quote(upper);
        if(maximum.DeliveredMicro==0UL)return null;
        UInt128 minimum=maximum.DeliveredMicro;
        for(int k=route.Crossings.Count-1;k>=0;k--)
        {
            uint retention=route.Crossings[k].Line.RetentionMicro;
            minimum=(minimum*scale+retention-1U)/retention;
        }
        return route.Quote(checked((ulong)minimum));
    }
}
