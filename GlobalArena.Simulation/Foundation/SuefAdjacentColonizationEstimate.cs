using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefAdjacentEstimateEvidence
{
    CompleteConditional,NoAcceptedClose,UnsupportedScope,WorkBudgetExceeded,NoAdmissibleAllocation
}

internal sealed record SuefAdjacentEstimateArm(IReadOnlyList<SuefTwoNodeCommodityEstimate> Commodities)
{
    internal BigInteger OperatingResultScaled=>Commodities.Aggregate(BigInteger.Zero,
        (sum,r)=>sum+r.OperatingResultScaled);
    internal int SearchComparisons=>Commodities.Sum(r=>r.SearchComparisons);
}

// Conditional first-close estimate only. Keep opening occupations and
// nutritional efficiency fixed, and model presence by native travel time.
// It is not an eight-turn forecast, an admissible AI opportunity quote,
// or a recommendation to move; future allocation and routing may differ.
internal sealed record SuefAdjacentColonizationEstimate(SuefAdjacentEstimateEvidence Evidence,
    ulong CrossingDurationMicro,ulong DirectRateHalfMicro,long ComparisonBound,
    SuefAdjacentEstimateArm? Stay,SuefAdjacentEstimateArm? Expand)
{
    internal BigInteger? IncrementalOperatingResultScaled=>
        Stay is null || Expand is null?null:Expand.OperatingResultScaled-Stay.OperatingResultScaled;
    internal static SuefAdjacentColonizationEstimate Missing(SuefAdjacentEstimateEvidence why)=>
        new(why,0UL,0UL,0L,null,null);

    internal static SuefAdjacentColonizationEstimate Project(WorldState opening,SuefPrimaryProduction primary,
        IReadOnlyList<PhysicalWorkerRuntimeRecord> residents,SuefFounderStep step,
        IReadOnlyList<CommodityId> items,IReadOnlyDictionary<CommodityId,ulong> intensity,
        ulong duration,ulong rate,uint tax,long bound)
    {
        const ulong whole=1_000_000UL;
        ulong travel=Math.Min(duration,whole);
        var technical=new Dictionary<(PhysicalTacticalTileId,CommodityId),ulong>();
        ulong Output(PhysicalWorkerRuntimeRecord w,PhysicalTacticalTileId node,ulong time)
        {
            if(time==0UL) return 0UL;
            var key=(node,w.Commodity);
            if(!technical.TryGetValue(key,out ulong value))
            {
                value=primary.QuoteWithCapital(opening,w.Owner,node,w.Occupation!.Value,w.Commodity).WholeTurnOutput;
                technical.Add(key,value);
            }
            return FoundationTemporalEconomicTurnProjector.ResolveProducedGoods(opening,w,value,time);
        }
        SuefAdjacentEstimateArm? Arm(bool move)
        {
            var rows=new List<SuefTwoNodeCommodityEstimate>();
            var supplyA=new Dictionary<CommodityId,ulong>();
            var supplyB=new Dictionary<CommodityId,ulong>();
            foreach(var w in residents)
            {
                bool crosses=move && w.Id==step.Worker;
                var values=crosses?supplyB:supplyA;
                var node=crosses?step.Target:step.Origin;
                ulong effort=crosses?whole-travel:whole;
                values[w.Commodity]=checked(values.GetValueOrDefault(w.Commodity)+Output(w,node,effort));
            }
            foreach(var item in items)
            {
                ulong a=0UL,b=0UL;
                foreach(var w in residents)
                {
                    ulong atA=move && w.Id==step.Worker?travel:whole;
                    ulong Need(ulong presence)=>checked((ulong)((UInt128)w.DemandMultiplierMicro*
                        intensity[item]*presence/((UInt128)whole*whole)));
                    a=checked(a+Need(atA));b=checked(b+Need(whole-atA));
                }
                var estimate=SuefTwoNodeCommodityEstimator.Evaluate(new(item,a,b,
                    supplyA.GetValueOrDefault(item),supplyB.GetValueOrDefault(item)),rate,tax);
                if(estimate is null) return null;
                rows.Add(estimate);
            }
            return new(rows.AsReadOnly());
        }
        var stay=Arm(false);var expand=Arm(true);
        if(stay is null || expand is null) return Missing(SuefAdjacentEstimateEvidence.NoAdmissibleAllocation);
        if((long)stay.SearchComparisons+expand.SearchComparisons>bound)
            throw new InvalidOperationException("Conditional estimate exceeded its comparison bound.");
        return new(SuefAdjacentEstimateEvidence.CompleteConditional,duration,rate,bound,stay,expand);
    }
}
