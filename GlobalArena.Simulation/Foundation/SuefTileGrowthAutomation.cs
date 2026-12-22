using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileGrowthAutomationRequest(CivilizationId Owner,ulong HorizonMicro,
    BigInteger MinimumCashScaled,BigInteger MarginScaled,int MaxCohorts,bool Enabled=true,
    bool PlanningInputsChanged=false);

internal sealed record SuefTileGrowthAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefAiGrowthTrigger Triggers,SuefAiGrowthEvidence? Evidence,
    int ParentCount,int EvaluatedCohorts,FoundationEconomicOpportunityScore? Score,bool SubmittedPurchase);

internal sealed record SuefTileGrowthSchedule(SuefTileGrowthAutomationRequest Request,ulong Cycle,bool Refresh);

internal static class SuefTileGrowthAutomation
{
    internal static bool Approves(FoundationEconomicOpportunityScore? score,BigInteger marginScaled)
    {
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        return score is not null&&score.Quote.Kind==FoundationEconomicOpportunityKind.DemographicGrowth&&
            score.IncrementalMoneyNumerator>marginScaled*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn;
    }
}
