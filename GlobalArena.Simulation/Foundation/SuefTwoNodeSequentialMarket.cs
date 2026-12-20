using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Two actual node/commodity lots in canonical tile order, integer cargo,
// one owner and one fixed symmetric direct freight quote. Reuse native
// bounded progressive allocation, not a simultaneous potential optimum.
internal static class SuefTwoNodeSequentialMarket
{
    private const ulong Micro=1_000_000UL;
    private sealed record Buyer(FoundationPhysicalCommodityDemandLine Demand,
        BigInteger BaseQuoteScaled,BigInteger CostScaled,ulong PreviousGoodsMicro,
        ulong CargoQuantum,ulong MaximumAdditionalGoodsMicro)
        :FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;

    internal const int MaxLotsPerCommodity=2;
    internal static SuefTwoNodeCommodityEstimate? Evaluate(SuefTwoNodeCommodityInput row,
        CivilizationId owner,PhysicalTacticalTileId origin,PhysicalTacticalTileId destination,
        ulong rate,uint tax,ulong cargoMultiple=1UL)
    {
        if(!row.Item.IsValid || !owner.IsValid || origin==destination || tax>10_000U||cargoMultiple==0UL)
            throw new ArgumentException("Require two distinct markets, one owner and explicit tax.");
        var nodes=new[]{origin,destination};
        var demand=new[]{row.OriginDemandMicro,row.DestinationDemandMicro};
        var remaining=new[]{row.OriginSupplyMicro,row.DestinationSupplyMicro};
        var delivered=new ulong[2];
        var caps=new[]{ulong.MaxValue,ulong.MaxValue};
        var shipped=new ulong[2,2];
        int lots=0;
        var order=Enumerable.Range(0,2).OrderBy(i=>nodes[i].FineStrategicCellId.Value).ToArray();
        foreach(int source in order)
        {
            ulong quantity=remaining[source];
            if(quantity==0UL)continue;
            if(demand[source]==0UL)return null;
            remaining[source]=0UL;
            var buyers=new List<Buyer>();
            var indices=new List<int>();
            foreach(int target in order)
            {
                if(demand[target]==0UL)continue;
                BigInteger cost=source==target?BigInteger.Zero:(BigInteger)Micro*rate*cargoMultiple;
                ulong cap=Math.Min(caps[target],FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    demand[target],cost,tax,scoreScaleMultiplier:2U));
                ulong available=FoundationPhysicalMarginalMarketDistributor.RemainingSafeCapacity(
                    cap,delivered[target],remaining[target]);
                if(available==0UL)continue;
                buyers.Add(new(new(nodes[target],owner,row.Item,1,demand[target]),
                    (BigInteger)FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit*Micro*2,
                    cost,delivered[target],1UL,available));
                indices.Add(target);
            }
            if(buyers.Aggregate(BigInteger.Zero,(sum,b)=>sum+b.MaximumAdditionalGoodsMicro)<quantity)return null;
            var quantities=FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers,quantity);
            lots++;
            for(int i=0;i<buyers.Count;i++)
            {
                ulong goods=quantities[i];
                if(goods==0UL)continue;
                int target=indices[i];
                delivered[target]=checked(delivered[target]+goods);
                shipped[source,target]=goods;
                caps[target]=Math.Min(caps[target],FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                    demand[target],buyers[i].CostScaled,tax,scoreScaleMultiplier:2U));
                if(delivered[target]>caps[target] || remaining[target]>caps[target]-delivered[target])
                    throw new InvalidOperationException("Detached lot exceeded native safety capacity.");
            }
        }
        ulong? Price(int node)=>delivered[node]==0UL?null:checked((ulong)FoundationInfrastructureCapitalResponse.IntegerSquareRoot(
            (BigInteger)demand[node]*Micro*Micro/delivered[node]));
        var ap=Price(0);var bp=Price(1);
        ulong ab=shipped[0,1],ba=shipped[1,0];
        BigInteger freight=((BigInteger)ab+ba)*rate*cargoMultiple*5_000U;
        BigInteger gross=((BigInteger)delivered[0]*(ap??0UL)+(BigInteger)delivered[1]*(bp??0UL))*10_000U;
        if((BigInteger)ab*rate*cargoMultiple*5_000U>(BigInteger)ab*(bp??0UL)*(10_000U-tax) ||
            (BigInteger)ba*rate*cargoMultiple*5_000U>(BigInteger)ba*(ap??0UL)*(10_000U-tax))
            throw new InvalidOperationException("Detached sale breached native final price safety.");
        if((BigInteger)delivered[0]+delivered[1]!=(BigInteger)row.OriginSupplyMicro+row.DestinationSupplyMicro)
            throw new InvalidOperationException("Detached lot supply not conserved.");
        return new(row,delivered[0],delivered[1],ab,ba,ap,bp,
            FoundationRealizedMaintenance.Evaluate(demand[0],delivered[0],ap),
            FoundationRealizedMaintenance.Evaluate(demand[1],delivered[1],bp),gross,freight,0)
            { SequentialLots=lots };
    }
}
