using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Detached common-price market pilot. Pool only within a province's ground
// components with identical seller visibility and jointly admitted links.
// Every delivered unit still needs its native exact physical route.
internal sealed class FoundationProvincePriceDiagnostic
{
    private const ulong Micro=FoundationPhysicalMarginalMarketDistributor.Micro;
    private readonly record struct Key(StrategicCellId Component,CommodityId Commodity);
    private sealed class Pool
    {
        internal ulong Demand;
        internal ulong Delivered;
        internal ulong Reserved;
        internal ulong Locked=ulong.MaxValue;
        internal ulong? Price;
    }
    private sealed record Buyer(FoundationPhysicalCommodityDemandLine Demand,
        BigInteger BaseQuoteScaled,BigInteger CostScaled,ulong PreviousGoodsMicro,
        ulong CargoQuantum,ulong MaximumAdditionalGoodsMicro)
        :FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;
    private readonly Dictionary<StrategicCellId,StrategicCellId> _component;
    private readonly Dictionary<Key,Pool> _pools=new();
    internal int PoolCount=>_pools.Count;
    internal int ServedPools=>_pools.Values.Count(p=>p.Delivered>0);
    internal long Lots {get;private set;}
    internal long FineBuyers {get;private set;}
    internal long PoolBuyers {get;private set;}
    internal long PhysicalDistributionBuyers {get;private set;}
    internal long PhysicalDistributionCalls {get;private set;}
    internal long RestrictedSourceGroups {get;private set;}

    internal FoundationProvincePriceDiagnostic(FoundationPhysicalCommodityMarketInputs market,
        IReadOnlyDictionary<CivilizationId,SuefExactAutonomyOpening> openings,
        IReadOnlyDictionary<StrategicCellId,StrategicCellId> regions)
    {
        var known=new Dictionary<StrategicCellId,HashSet<CivilizationId>>();
        var edges=new Dictionary<(StrategicCellId A,StrategicCellId B),HashSet<CivilizationId>>();
        foreach(var (owner,opening) in openings.OrderBy(p=>p.Key.Value))
        {
            foreach(var location in opening.Graph.Locations.Where(n=>n.Kind==FoundationMixedLocationKind.GroundTile))
            {
                var node=new StrategicCellId(location.Ordinal);
                if(!known.TryGetValue(node,out var set))known.Add(node,set=new());
                set.Add(owner);
            }
            foreach(var link in opening.Graph.Links.Where(l=>l.Kind==FoundationMixedFreightLinkKind.Ground))
            {
                var a=new StrategicCellId(Math.Min(link.A.Ordinal,link.B.Ordinal));
                var b=new StrategicCellId(Math.Max(link.A.Ordinal,link.B.Ordinal));
                if(regions[a]!=regions[b])continue;
                if(!edges.TryGetValue((a,b),out var set))edges.Add((a,b),set=new());
                set.Add(owner);
            }
        }
        foreach(var d in market.MarketDemand)
            if(!known.ContainsKey(d.Tile.FineStrategicCellId))known.Add(d.Tile.FineStrategicCellId,new());
        var adjacent=known.Keys.ToDictionary(n=>n,_=>new List<StrategicCellId>());
        foreach(var (edge,admitted) in edges)
        {
            if(!known[edge.A].SetEquals(admitted)||!known[edge.B].SetEquals(admitted))continue;
            adjacent[edge.A].Add(edge.B);adjacent[edge.B].Add(edge.A);
        }
        _component=new();
        foreach(var root in known.Keys.OrderBy(n=>n.Value))
        {
            if(!_component.TryAdd(root,root))continue;
            var queue=new Queue<StrategicCellId>();queue.Enqueue(root);
            while(queue.TryDequeue(out var node))
                foreach(var next in adjacent[node])
                    if(_component.TryAdd(next,root))queue.Enqueue(next);
        }
        foreach(var d in market.MarketDemand)
        {
            var key=Market(d.Tile,d.Commodity);
            if(!_pools.TryGetValue(key,out var pool))_pools.Add(key,pool=new());
            pool.Demand=checked(pool.Demand+d.DemandMicro);
        }
        foreach(var lot in market.SupplyLots)
        {
            var p=_pools[Market(lot.Tile,lot.Commodity)];
            p.Reserved=checked(p.Reserved+lot.CapacityMicroPerTurn);
        }
    }

    private Key Market(PhysicalTacticalTileId tile,CommodityId item)=>new(_component[tile.FineStrategicCellId],item);
    internal StrategicCellId Component(PhysicalTacticalTileId tile)=>_component[tile.FineStrategicCellId];
    internal void Release(FoundationPhysicalSupplyLot lot)
    {
        var p=_pools[Market(lot.Tile,lot.Commodity)];
        p.Reserved=checked(p.Reserved-lot.CapacityMicroPerTurn);
    }

    private static ulong Cap(Pool p,BigInteger cost,uint tax)
        =>Math.Min(p.Locked,FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(p.Demand,cost,tax,2U));
    private static ulong Additional(Pool p,BigInteger cost,uint tax)
        =>FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(Cap(p,cost,tax),p.Delivered,p.Reserved);

    internal ulong[] Distribute(IReadOnlyList<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer> buyers,
        FoundationPhysicalSupplyLot lot,uint tax)
    {
        if(buyers.Count==0)throw new InvalidOperationException("Require real local buyer.");
        Lots++;FineBuyers+=buyers.Count;
        ulong quantum=buyers[0].CargoQuantum;
        if(quantum==0||lot.CapacityMicroPerTurn%quantum!=0||
            buyers.Any(b=>b.CargoQuantum!=quantum||b.BaseQuoteScaled!=buyers[0].BaseQuoteScaled))
            throw new InvalidOperationException("Require common representable commodity quantum.");
        var source=Market(lot.Tile,lot.Commodity);
        var groups=new List<int[]>();
        var planning=new List<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer>();
        foreach(var group in Enumerable.Range(0,buyers.Count).GroupBy(i=>Market(buyers[i].Demand.Tile,lot.Commodity)))
        {
            var pool=_pools[group.Key];
            // Source pool must be able to absorb the entire current lot
            // if no export is viable; earlier sales reserved this quantity.
            // Expensive members can be excluded, never the free local buyer.
            ulong required=group.Key==source?lot.CapacityMicroPerTurn:quantum;
            var members=group.Where(i=>Additional(pool,buyers[i].CostScaled,tax)>=required).ToArray();
            if(group.Key==source&&members.Length<group.Count())RestrictedSourceGroups++;
            if(members.Length==0)continue;
            var first=buyers[members[0]];
            BigInteger proxy=members.Select(i=>buyers[i].CostScaled).Max();
            ulong cap=Additional(pool,proxy,tax);
            groups.Add(members);
            planning.Add(new Buyer(first.Demand with {DemandMicro=pool.Demand},first.BaseQuoteScaled,
                proxy,pool.Delivered,quantum,cap));
        }
        PoolBuyers+=planning.Count;
        var quotas=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(planning,lot.CapacityMicroPerTurn);
        var result=new ulong[buyers.Count];
        for(int g=0;g<groups.Count;g++)
        {
            if(quotas[g]==0)continue;
            var members=groups[g];
            if(members.Length==1){result[members[0]]=quotas[g];continue;}
            // No invented zero-cost last mile. Actual local demand and
            // delivered quantities guide the physical allocation, under
            // a shared price cap already safe for every retained member.
            PhysicalDistributionCalls++;PhysicalDistributionBuyers+=members.Length;
            var split=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(
                members.Select(i=>buyers[i]).ToArray(),checked(quotas[g]*quantum));
            for(int i=0;i<members.Length;i++)result[members[i]]=split[i];
        }
        if(result.Aggregate(0UL,(a,b)=>checked(a+b))!=lot.CapacityMicroPerTurn/quantum)
            throw new InvalidOperationException("Provincial lot not conserved.");
        return result;
    }

    internal long JointBatches {get;private set;}
    internal long JointLots {get;private set;}
    internal long JointFallbackBatches {get;private set;}
    internal long JointPoolSolves {get;private set;}
    internal sealed record Quota(int[] Members,ulong Quanta);

    // All sources stay at their original physical locations. A joint
    // quota is admitted only when each member source can serve the same
    // candidate pools. The maximum actual score across retained members
    // makes one shared cap safe for any subsequent physical split.
    internal Quota[][]? TryJoint(IReadOnlyList<FoundationPhysicalSupplyLot> lots,
        IReadOnlyList<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer>[] buyers,uint tax)
    {
        if(lots.Count<2||lots.Count!=buyers.Length)throw new ArgumentException("Require multiple source lots.");
        var first=lots[0];
        var source=Market(first.Tile,first.Commodity);
        if(lots.Any(l=>l.Owner!=first.Owner||l.Occupation!=first.Occupation||
            l.Commodity!=first.Commodity||Market(l.Tile,l.Commodity)!=source)||
            buyers.Any(b=>b.Count==0))
            throw new ArgumentException("Require same source pool, owner, occupation and commodity.");
        ulong quantum=buyers[0][0].CargoQuantum;
        ulong total=lots.Aggregate(0UL,(sum,l)=>checked(sum+l.CapacityMicroPerTurn));
        if(quantum==0||lots.Any(l=>l.CapacityMicroPerTurn%quantum!=0)||
            buyers.SelectMany(b=>b).Any(b=>b.CargoQuantum!=quantum||b.BaseQuoteScaled!=buyers[0][0].BaseQuoteScaled))
            throw new ArgumentException("Require common representable quantum.");
        var raw=buyers.Select(list=>Enumerable.Range(0,list.Count)
            .GroupBy(i=>Market(list[i].Demand.Tile,first.Commodity))
            .ToDictionary(g=>g.Key,g=>g.ToArray())).ToArray();
        Quota[][]? Reject(){JointFallbackBatches++;return null;}
        if(raw.Any(r=>!r.Keys.ToHashSet().SetEquals(raw[0].Keys)))return Reject();
        var planning=new List<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer>();
        var membership=new List<int[][]>();
        ulong Available(Key key,BigInteger cost)
        {
            var p=_pools[key];
            ulong reserved=key==source?checked(p.Reserved-total):p.Reserved;
            return FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(Cap(p,cost,tax),p.Delivered,reserved);
        }
        foreach(var key in raw[0].Keys)
        {
            ulong required=key==source?total:quantum;
            var members=raw.Select((r,i)=>r[key].Where(j=>Available(key,buyers[i][j].CostScaled)>=required).ToArray()).ToArray();
            if(members.All(m=>m.Length==0))continue;
            // Do not suppress a pool accessible to just one source. Keep
            // the ordinary per-lot policy in this case.
            if(members.Any(m=>m.Length==0))return Reject();
            var proxy=members.SelectMany((m,i)=>m.Select(j=>buyers[i][j].CostScaled)).Max();
            var b=buyers[0][members[0][0]];
            var pool=_pools[key];
            planning.Add(new Buyer(b.Demand with {DemandMicro=pool.Demand},b.BaseQuoteScaled,
                proxy,pool.Delivered,quantum,Available(key,proxy)));
            membership.Add(members);
        }
        var quotas=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(planning,total);
        // Exact integer transportation matrix: each row has its original
        // production and each column its planned pool quota. Sequential
        // proportional splitting with deterministic residual rounding.
        var remaining=quotas.ToArray();
        ulong left=total/quantum;
        var result=new Quota[lots.Count][];
        for(int i=0;i<lots.Count;i++)
        {
            ulong row=lots[i].CapacityMicroPerTurn/quantum;
            var assigned=remaining.Select(q=>(ulong)((UInt128)q*row/left)).ToArray();
            ulong tail=checked(row-assigned.Aggregate(0UL,(sum,q)=>checked(sum+q)));
            for(int j=0;j<assigned.Length&&tail>0;j++)
                if(assigned[j]<remaining[j]){assigned[j]++;tail--;}
            if(tail!=0)throw new InvalidOperationException("Joint source quota rounding failed.");
            result[i]=assigned.Select((q,j)=>new Quota(membership[j][i],q)).Where(q=>q.Quanta>0).ToArray();
            for(int j=0;j<assigned.Length;j++)remaining[j]=checked(remaining[j]-assigned[j]);
            left=checked(left-row);
        }
        if(left!=0||remaining.Any(q=>q!=0))throw new InvalidOperationException("Joint source quotas not conserved.");
        // No state mutation occurred on rejection. On success, release the
        // entire batch before recording any delivery, so shared pool caps
        // reserve future batches, not already planned member lots.
        foreach(var lot in lots)Release(lot);
        JointBatches++;JointLots+=lots.Count;JointPoolSolves++;
        Lots+=lots.Count;FineBuyers+=buyers.Sum(b=>(long)b.Count);PoolBuyers+=planning.Count;
        return result;
    }

    internal ulong[] DistributeJoint(IReadOnlyList<FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer> buyers,
        FoundationPhysicalSupplyLot lot,IReadOnlyList<Quota> plan)
    {
        ulong quantum=buyers[0].CargoQuantum;
        var result=new ulong[buyers.Count];
        foreach(var quota in plan)
        {
            if(quota.Members.Length==1){result[quota.Members[0]]=quota.Quanta;continue;}
            PhysicalDistributionCalls++;PhysicalDistributionBuyers+=quota.Members.Length;
            var split=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(
                quota.Members.Select(i=>buyers[i]).ToArray(),checked(quota.Quanta*quantum));
            for(int i=0;i<split.Length;i++)result[quota.Members[i]]=split[i];
        }
        if(result.Aggregate(0UL,(a,b)=>checked(a+b))!=lot.CapacityMicroPerTurn/quantum)
            throw new InvalidOperationException("Joint source lot not conserved.");
        return result;
    }

    internal void Accept(PhysicalTacticalTileId tile,CommodityId item,BigInteger cost,uint tax,ulong goods)
    {
        var p=_pools[Market(tile,item)];
        p.Locked=Cap(p,cost,tax);
        p.Delivered=checked(p.Delivered+goods);
        if(p.Delivered>p.Locked||p.Reserved>p.Locked-p.Delivered)
            throw new InvalidOperationException("Provincial pooled delivery exceeded safe final capacity.");
    }

    internal ulong Price(PhysicalTacticalTileId tile,CommodityId item)
    {
        var p=_pools[Market(tile,item)];
        if(p.Reserved!=0||p.Delivered==0)throw new InvalidOperationException("Require completed served price pool.");
        p.Price??=checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
            new BigInteger(p.Demand)*Micro*Micro/p.Delivered));
        return p.Price.Value;
    }
}
