using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefAdjacentEstimateEvidence
{
    CompleteConditional,NoAcceptedClose,UnsupportedScope,WorkBudgetExceeded,NoAdmissibleAllocation,InsufficientCash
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

}
