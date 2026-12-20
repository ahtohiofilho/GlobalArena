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
    // Convert the already-relaxed shared monetary surcharge into relative
    // physical resistance. The individual river floor and the lagged
    // pressure describe the same bottleneck: take the larger, never sum.
    internal static ulong WithHistory(ulong natural,ulong channel,ulong individual,
        ulong surchargeHalfMicro,ulong freeHalfMicro)
    {
        if(channel>natural||individual<natural||freeHalfMicro==0UL)
            throw new ArgumentException("Require valid physical effort and free-flow quote.");
        if(surchargeHalfMicro==0UL)return individual;
        ulong affected=channel==0UL?natural:channel;
        ulong extra=checked((ulong)((UInt128)affected*surchargeHalfMicro/freeHalfMicro));
        return Math.Max(individual,checked(natural+extra));
    }
}
