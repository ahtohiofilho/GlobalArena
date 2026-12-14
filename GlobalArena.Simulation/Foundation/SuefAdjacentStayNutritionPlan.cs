using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Isolated stay-arm sensitivity using the same native nutrition objective.
// Replays local demand/price events only; no global candidate rotation.
internal sealed record SuefAdjacentStayNutritionPlan(bool InitiallyAffected,uint Threshold,long WorkBound,SuefAdjacentEstimateArm OpeningMarket)
{
    internal static BigInteger RequiredWork(int residents,int items,int turns)=>
        SuefLocalNutritionAllocation.RequiredWork(residents,items,residents)*turns;

    internal static bool Changed(SuefAdjacentEstimateArm previous,SuefAdjacentEstimateArm next,uint threshold)
    {
        foreach(var old in previous.Commodities)
        {
            var current=next.Commodities.Single(r=>r.Input.Item==old.Input.Item);
            if(SuefMarketSignals.Significant(old.Input.OriginDemandMicro,BigInteger.One,
                current.Input.OriginDemandMicro,BigInteger.One,threshold))return true;
            bool had=old.Input.OriginSupplyMicro>0UL,has=current.Input.OriginSupplyMicro>0UL;
            if(had!=has || (had && has && SuefMarketSignals.Significant(
                old.OriginPriceMicro!.Value,BigInteger.One,current.OriginPriceMicro!.Value,BigInteger.One,threshold)))
                return true;
        }
        return false;
    }
}
