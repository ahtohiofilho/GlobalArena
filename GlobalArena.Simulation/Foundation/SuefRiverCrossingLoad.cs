namespace GlobalArena.Simulation.Foundation;

// Immediate work for the individual payload; same commercial quartic
// evaluator, finite reference scale, capital response and sensitivity.
// This is not a permission limit or a new congestion history.
internal static class SuefRiverCrossingLoad
{
    internal static ulong Effort(ulong naturalEffort,ulong channelEffort,ulong load,
        ulong referenceLoad,uint sensitivity,ulong capital,ulong constructionReference)
    {
        if(channelEffort>naturalEffort||load==0UL||referenceLoad==0UL||constructionReference==0UL)
            throw new ArgumentException("Require physical crossing effort and positive references.");
        if(channelEffort==0UL)return naturalEffort;
        ulong capacity=capital==0UL?referenceLoad:
            FoundationLogisticsCapitalComparisonPreview.ProjectUniversalFiniteReferenceCargo(referenceLoad,capital,constructionReference);
        ulong loaded=FoundationCapitalSensitiveCongestionPreview.CalculateTargetRate(channelEffort,load,capacity,
            sensitivity,capital,constructionReference);
        return checked(naturalEffort-channelEffort+loaded);
    }
}
