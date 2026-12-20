using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefNetworkCommodityNode(PhysicalTacticalTileId Node,ulong DemandMicro,ulong SupplyMicro);
internal sealed record SuefNetworkCommodityReceipt(SuefNetworkCommodityNode Input,ulong ReceivedMicro,
    ulong? PriceMicro,FoundationRealizedMaintenanceReading Maintenance);
internal sealed record SuefNetworkCommodityShipment(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target,
    ulong GoodsMicro,ulong RateHalfMicro,BigInteger GrossScaled,BigInteger FreightScaled);
internal sealed record SuefNetworkCommodityEstimate(CommodityId Item,IReadOnlyList<SuefNetworkCommodityReceipt> Nodes,
    IReadOnlyList<SuefNetworkCommodityShipment> Shipments,int Lots,long BuyerChecks,long BuyerCheckBound)
{
    internal BigInteger GrossScaled=>Shipments.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GrossScaled);
    internal BigInteger FreightScaled=>Shipments.Aggregate(BigInteger.Zero,(sum,s)=>sum+s.FreightScaled);
    internal BigInteger OperatingResultScaled=>GrossScaled-FreightScaled-
        Nodes.Aggregate(BigInteger.Zero,(sum,n)=>sum+n.Maintenance.BurdenScaled);
}

// Detached one-owner, integer-cargo, frozen directed path quotes. Missing
// off-diagonal quote means unavailable access, not free transport.
// One sequential lot per producing node and commodity. No route discovery,
// capacity update between lots, new market law or automatic order.
internal static class SuefNetworkSequentialMarket
{
    private const ulong Micro=1_000_000UL;
    private sealed record Buyer(FoundationPhysicalCommodityDemandLine Demand,
        BigInteger BaseQuoteScaled,BigInteger CostScaled,ulong PreviousGoodsMicro,
        ulong CargoQuantum,ulong MaximumAdditionalGoodsMicro)
        :FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;
    internal static SuefNetworkCommodityEstimate? Evaluate(CommodityId item,CivilizationId owner,
        IReadOnlyList<SuefNetworkCommodityNode> input,
        IReadOnlyDictionary<(PhysicalTacticalTileId Source,PhysicalTacticalTileId Target),ulong> rates,
        uint tax,long maxBuyerChecks,ulong cargoMultiple=1UL)
    {
        ArgumentNullException.ThrowIfNull(input);
        ArgumentNullException.ThrowIfNull(rates);
        if(cargoMultiple==0UL || !item.IsValid || !owner.IsValid || tax>10_000U || input.Count==0 ||
            input.Select(n=>n.Node).Distinct().Count()!=input.Count ||
            input.Select(n=>n.Node.FineGoldbergParameters).Distinct().Count()!=1 ||
            input.Any(n=>n.DemandMicro==0UL && n.SupplyMicro!=0UL))
            throw new ArgumentException("Require unique same-resolution markets and positive local demand at producing nodes.");
        var nodes=input.OrderBy(n=>n.Node.FineStrategicCellId.Value).ToArray();
        var ids=nodes.Select(n=>n.Node).ToHashSet();
        if(rates.Keys.Any(k=>k.Source==k.Target || !ids.Contains(k.Source) || !ids.Contains(k.Target)))
            throw new ArgumentException("Require directed quotes between distinct supplied markets.");
        int count=nodes.Length;
        long bound=checked((long)nodes.Count(n=>n.SupplyMicro>0UL)*count);
        if(maxBuyerChecks<0L || maxBuyerChecks<bound)
            throw new InvalidOperationException("Network buyer-check budget exceeded.");
        var remaining=nodes.Select(n=>n.SupplyMicro).ToArray();
        var delivered=new ulong[count];
        var caps=Enumerable.Repeat(ulong.MaxValue,count).ToArray();
        var shipped=new List<(int Source,int Target,ulong Goods,ulong Rate)>();
        int lots=0;
        long checks=0;
        for(int source=0;source<count;source++)
        {
            ulong quantity=remaining[source];
            if(quantity==0UL)continue;
            remaining[source]=0UL;
            var buyers=new List<Buyer>();
            var targets=new List<(int Index,ulong Rate)>();
            for(int target=0;target<count;target++)
            {
                checks++;
                if(nodes[target].DemandMicro==0UL)continue;
                ulong rate=0UL;
                if(source!=target && !rates.TryGetValue((nodes[source].Node,nodes[target].Node),out rate))
                    continue;
                BigInteger cost=(BigInteger)Micro*rate*cargoMultiple;
                ulong cap=Math.Min(caps[target],FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    nodes[target].DemandMicro,cost,tax,scoreScaleMultiplier:2U));
                ulong available=FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(
                    cap,delivered[target],remaining[target]);
                if(available==0UL)continue;
                buyers.Add(new(new(nodes[target].Node,owner,item,1,nodes[target].DemandMicro),
                    (BigInteger)FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit*Micro*2,
                    cost,delivered[target],1UL,available));
                targets.Add((target,rate));
            }
            if(buyers.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.MaximumAdditionalGoodsMicro)<quantity)return null;
            var quantities=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,quantity);
            lots++;
            for(int i=0;i<buyers.Count;i++)
            {
                ulong goods=quantities[i];
                if(goods==0UL)continue;
                var (target,rate)=targets[i];
                delivered[target]=checked(delivered[target]+goods);
                shipped.Add((source,target,goods,rate));
                caps[target]=Math.Min(caps[target],FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    nodes[target].DemandMicro,buyers[i].CostScaled,tax,scoreScaleMultiplier:2U));
                if(delivered[target]>caps[target] || remaining[target]>caps[target]-delivered[target])
                    throw new InvalidOperationException("Detached network lot exceeded native safety capacity.");
            }
        }
        var receipts=nodes.Select((n,i)=>
        {
            ulong? price=delivered[i]==0UL?null:checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
                (BigInteger)n.DemandMicro*Micro*Micro/delivered[i]));
            return new SuefNetworkCommodityReceipt(n,delivered[i],price,
                FoundationRealizedMaintenance.Evaluate(n.DemandMicro,delivered[i],price));
        }).ToArray();
        var lines=shipped.Select(s=>
        {
            var gross=(BigInteger)s.Goods*receipts[s.Target].PriceMicro!.Value;
            var freight=(BigInteger)s.Goods*s.Rate*cargoMultiple*5_000U;
            if(freight>gross*(10_000U-tax))
                throw new InvalidOperationException("Detached network sale breached final price safety.");
            return new SuefNetworkCommodityShipment(nodes[s.Source].Node,nodes[s.Target].Node,s.Goods,s.Rate,
                gross*10_000U,freight);
        }).ToArray();
        foreach(var n in receipts)
        {
            if(lines.Where(s=>s.Source==n.Input.Node).Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GoodsMicro)!=n.Input.SupplyMicro ||
                lines.Where(s=>s.Target==n.Input.Node).Aggregate(BigInteger.Zero,(sum,s)=>sum+s.GoodsMicro)!=n.ReceivedMicro)
                throw new InvalidOperationException("Detached network quantity conservation failed.");
        }
        if(checks!=bound)throw new InvalidOperationException("Network buyer-check bound mismatch.");
        return new(item,Array.AsReadOnly(receipts),Array.AsReadOnly(lines),lots,checks,bound);
    }
}
