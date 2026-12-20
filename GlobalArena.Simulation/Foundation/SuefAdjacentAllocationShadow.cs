using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Sensitivity, not a replay of global event arbitration. Basic options only,
// one local marginal-gross pass per stationary post-arrival close. Prior
// receipts are projected from this arm, never read from a future native close.
internal static class SuefAdjacentAllocationShadow
{
    internal static BigInteger Adjust(BigInteger marginal,SuefTwoNodeCommodityEstimate? prior,
        bool destination,ulong priorRate,ulong cargoMultiple=1UL)
    {
        if(prior is null) return marginal;
        ulong supply=destination?prior.Input.DestinationSupplyMicro:prior.Input.OriginSupplyMicro;
        ulong demand=destination?prior.Input.DestinationDemandMicro:prior.Input.OriginDemandMicro;
        if(supply==0UL || demand==0UL) return marginal;
        var local=FoundationInfrastructureCapitalResponse.IntegerSquareRoot((BigInteger)demand*1_000_000UL*1_000_000UL/supply);
        if(local.IsZero) return marginal;
        ulong exported=destination?prior.DestinationToOriginMicro:prior.OriginToDestinationMicro;
        ulong localPrice=(destination?prior.DestinationPriceMicro:prior.OriginPriceMicro)??0UL;
        ulong foreignPrice=(destination?prior.OriginPriceMicro:prior.DestinationPriceMicro)??0UL;
        BigInteger net=((BigInteger)(supply-exported)*localPrice+(BigInteger)exported*foreignPrice)*10_000U-
            (BigInteger)exported*priorRate*cargoMultiple*5_000U;
        if(net.Sign<0) throw new InvalidOperationException("Projected supplier signal cannot be negative.");
        return marginal*net/((BigInteger)supply*local*10_000U);
    }

    internal static long RequiredEvaluations(int residents,int turns)
        =>checked(4L*residents*Math.Max(0,turns-1)*8L);

    // The same incumbent-release / strictly-better marginal rule as the
    // native gross allocator, without future-world market or mineral queries.
    internal static CommodityId Choose(CommodityId incumbent,IReadOnlyList<CommodityId> choices,
        IReadOnlyDictionary<CommodityId,ulong> demand,Dictionary<CommodityId,ulong> supply,
        Func<CommodityId,ulong> output,Func<CommodityId,BigInteger,BigInteger> adjust)
    {
        ulong old=output(incumbent);
        supply[incumbent]=checked(supply.GetValueOrDefault(incumbent)-old);
        BigInteger Score(CommodityId item,ulong goods)
        {
            ulong existing=supply.GetValueOrDefault(item);
            return adjust(item,FoundationLocalBaseCalendarPlanner.LocalMarginalGross(
                demand.GetValueOrDefault(item),existing,existing,goods));
        }
        var chosen=incumbent;ulong quantity=old;var best=Score(incumbent,old);
        foreach(var item in choices)
        {
            if(item==incumbent)continue;
            ulong goods=output(item);
            if(goods==0UL)continue;
            var score=Score(item,goods);
            if(score>best){chosen=item;quantity=goods;best=score;}
        }
        supply[chosen]=checked(supply.GetValueOrDefault(chosen)+quantity);
        return chosen;
    }
}
