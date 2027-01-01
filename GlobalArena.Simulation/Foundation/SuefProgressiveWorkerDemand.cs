using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// ECON-DEMAND-01: detached candidate only. Retain the full market
// catalogue and existing food coefficients, with explicit zero for other
// goods in every worker activity. This is not a military-unit basket.
internal static class SuefProgressiveWorkerDemand
{
    internal static FoundationActivityCommodityDemandPolicy FoodOnly(
        FoundationActivityCommodityDemandPolicy reference)
    {
        ArgumentNullException.ThrowIfNull(reference);
        if(Enumerable.Range(3,6).Any(id=>!reference.Commodities.Contains(new CommodityId((uint)id))))
            throw new ArgumentException("Require the existing six-food catalogue.");
        return new FoundationActivityCommodityDemandPolicy(reference.Commodities,
            Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile=>
                reference.Commodities.Select(item=>new FoundationActivityCommodityDemandCoefficient(
                    profile,item,item.Value is >=3U and <=8U?
                        reference.IntensityMicroPerWorker(profile,item):0UL))),
            allowExplicitZero:true);
    }
}
