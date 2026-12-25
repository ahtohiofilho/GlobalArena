using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Explicit detached laboratory planner. Groups eligible physical buyers
// for the first allocation pass, never merges physical markets, changes
// prices, manufactures routes or publishes a state.
internal sealed class FoundationProvinceAllocationDiagnostic
{
    private readonly IReadOnlyDictionary<StrategicCellId,StrategicCellId> _regions;
    internal bool PreserveShortCrossProvince {get;}
    internal bool PooledPrices {get;}
    internal bool JointSources {get;}
    internal FoundationProvincePriceDiagnostic? PricePools {get;private set;}
    internal FoundationProvincePriceDiagnostic BeginPools(FoundationPhysicalCommodityMarketInputs market,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> openings)
    {
        if(!PooledPrices||PricePools is not null)throw new InvalidOperationException("Require fresh pooled diagnostic.");
        PricePools=new(market,openings,_regions);
        return PricePools;
    }
    internal long Lots {get;private set;}
    internal long GroupedLots {get;private set;}
    internal long FineBuyers {get;private set;}
    internal long FirstPassBuyers {get;private set;}
    internal long SecondPassBuyers {get;private set;}
    internal long SecondPassCalls {get;private set;}
    internal FoundationProvinceAllocationDiagnostic(
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions,bool preserveShortCrossProvince,bool pooledPrices=false,bool jointSources=false)
    {
        _regions=regions.ToDictionary(p=>p.Key,p=>p.Value);
        PreserveShortCrossProvince=preserveShortCrossProvince;PooledPrices=pooledPrices;JointSources=jointSources;
        if(jointSources&&!pooledPrices)throw new ArgumentException("Joint source planning requires common-price pools.");
        if(pooledPrices&&preserveShortCrossProvince)
            throw new ArgumentException("Pooled price mode uses actual physical destinations, not separate price pools for short imports.");
    }
    internal StrategicCellId Region(PhysicalTacticalTileId tile)=>_regions[tile.FineStrategicCellId];

    internal readonly record struct GroupKey(StrategicCellId Province,ulong ComponentOrTile,bool Singleton);
    private sealed record GroupBuyer(FoundationPhysicalCommodityDemandLine Demand,
        BigInteger BaseQuoteScaled,BigInteger CostScaled,ulong PreviousGoodsMicro,
        ulong CargoQuantum,ulong MaximumAdditionalGoodsMicro)
        :FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;

    internal ulong[] Distribute(IReadOnlyList<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer> buyers,
        IReadOnlyList<GroupKey> keys,ulong quantity)
    {
        if(buyers.Count==0||buyers.Count!=keys.Count)throw new ArgumentException("Require each real eligible buyer and its diagnostic key.");
        Lots++;FineBuyers+=buyers.Count;
        var groups=Enumerable.Range(0,buyers.Count).GroupBy(i=>keys[i]).Select(g=>g.ToArray()).ToArray();
        // No first-level reduction or just one destination group: retain the
        // existing physical solve. Avoid pointless two-stage overhead.
        if(groups.Length==buyers.Count||groups.Length==1)
        {
            FirstPassBuyers+=buyers.Count;
            return FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,quantity);
        }
        GroupedLots++;FirstPassBuyers+=groups.Length;
        ulong quantum=buyers[0].CargoQuantum;
        if(quantum==0UL||quantity%quantum!=0UL||
            buyers.Any(b=>b.CargoQuantum!=quantum||b.BaseQuoteScaled!=buyers[0].BaseQuoteScaled))
            throw new ArgumentException("Grouping requires one commodity, score scale and exact cargo quantum.");
        ulong Sum(IEnumerable<ulong> rows)=>rows.Aggregate(0UL,(a,b)=>checked(a+b));
        var planning=groups.Select(indices=>
        {
            var first=buyers[indices[0]];
            ulong demand=Sum(indices.Select(i=>buyers[i].Demand.DemandMicro));
            ulong previous=Sum(indices.Select(i=>buyers[i].PreviousGoodsMicro));
            // Sum representable residual capacity, saturating at lot size.
            UInt128 capacity=0UL;
            foreach(int i in indices)capacity+=(UInt128)(buyers[i].MaximumAdditionalGoodsMicro/quantum);
            ulong cap=checked((ulong)UInt128.Min(capacity,quantity/quantum)*quantum);
            // Conservative representative unit freight; every actual
            // destination still uses its own rate and its own safety cap.
            BigInteger proxy=indices.Select(i=>buyers[i].CostScaled).Max();
            return (FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer)new GroupBuyer(
                first.Demand with {DemandMicro=demand,WorkerCount=indices.Sum(i=>buyers[i].Demand.WorkerCount)},
                first.BaseQuoteScaled,proxy,previous,quantum,cap);
        }).ToArray();
        var planned=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(planning,quantity);
        var result=new ulong[buyers.Count];
        for(int g=0;g<groups.Length;g++)
        {
            if(planned[g]==0UL)continue;
            var indices=groups[g];
            if(indices.Length==1){result[indices[0]]=planned[g];continue;}
            SecondPassCalls++;SecondPassBuyers+=indices.Length;
            var local=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(
                indices.Select(i=>buyers[i]).ToArray(),checked(planned[g]*quantum));
            for(int i=0;i<indices.Length;i++)result[indices[i]]=local[i];
        }
        if(Sum(result)!=quantity/quantum||result.Where((q,i)=>q>buyers[i].MaximumAdditionalGoodsMicro/quantum).Any())
            throw new InvalidOperationException("Grouped diagnostic failed physical cap or lot conservation.");
        return result;
    }

    // Ground components inside each province, per seller's actually
    // admitted graph. A province label alone never establishes connectivity.
    internal IReadOnlyDictionary<StrategicCellId,ulong> Components(SuefFrozenMixedFreight graph)
    {
        var nodes=graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile)
            .Select(n=>new StrategicCellId(n.Ordinal)).OrderBy(n=>n.Value).ToArray();
        var adjacent=nodes.ToDictionary(n=>n,_=>new List<StrategicCellId>());
        foreach(var link in graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Ground))
        {
            var a=new StrategicCellId(link.A.Ordinal);var b=new StrategicCellId(link.B.Ordinal);
            if(_regions[a]!=_regions[b])continue;
            adjacent[a].Add(b);adjacent[b].Add(a);
        }
        var result=new Dictionary<StrategicCellId,ulong>();
        foreach(var root in nodes)
        {
            if(!result.TryAdd(root,root.Value))continue;
            var queue=new Queue<StrategicCellId>();queue.Enqueue(root);
            while(queue.TryDequeue(out var node))
                foreach(var next in adjacent[node])
                    if(result.TryAdd(next,root.Value))queue.Enqueue(next);
        }
        return result;
    }
}
