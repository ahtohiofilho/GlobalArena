using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTerritorialAutomationRequest(CivilizationId Owner,int MaxCandidates,
    int MaxOrigins,long MaxPairs,long MaxGraphLocations,int MaxQuotes,long MaxBuyerChecks,
    BigInteger MarginScaled,bool PlanningInputsChanged=false);

[Flags]
internal enum SuefTerritorialAutomationTrigger
{
    None=0, FirstAcceptedClose=1, IdleResident=2, WorkforceChanged=4,
    SharedEconomicEvent=8, NutritionChanged=16, PlanningInputsChanged=32
}

internal enum SuefTerritorialAutomationStatus
{
    NoAcceptedOpening, ExplicitOrders, UnsupportedProfile, NoCandidates, QuietOpening, Planned, BudgetDeferred
}

internal sealed record SuefTerritorialAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,
    SuefMultiOwnerSequentialPlan? Plan,IReadOnlyList<SuefLocalOccupationOrder> SubmittedAutomaticOrders,
    SuefTerritorialBudgetLimit? BudgetLimit=null);

// Only explicit preflight budget failures may defer automatic planning.
// Invariant, arithmetic, policy and native publication errors must surface.
internal enum SuefTerritorialBudgetLimit { PathEndpoints, GraphLocations, OccupationWork }

internal sealed class SuefTerritorialBudgetExceededException(SuefTerritorialBudgetLimit limit,string message)
    : InvalidOperationException(message)
{
    internal SuefTerritorialBudgetLimit Limit { get; }=limit;

    internal static InvalidOperationException For(bool distinguish,SuefTerritorialBudgetLimit limit,string message)
        =>distinguish?new SuefTerritorialBudgetExceededException(limit,message):new InvalidOperationException(message);
}

// The shared market can be affected by foreign workforce and logistics
// changes. Do not restrict invalidation to the acting owner's footprint.
internal static class SuefTerritorialAutomationEvents
{
    internal static SuefTerritorialAutomationTrigger Detect(WorldState opening,WorldState? prior,
        SuefFirstEconomicPublication accepted,CivilizationId owner,bool inputsChanged,uint? nutritionThreshold)
    {
        if(!ReferenceEquals(accepted.State,opening))
            throw new ArgumentException("Require current accepted economic evidence.");
        var result=inputsChanged?SuefTerritorialAutomationTrigger.PlanningInputsChanged:
            SuefTerritorialAutomationTrigger.None;
        if(opening.Workers.Workers.Any(w=>w.Owner==owner && w.Activity==PhysicalWorkerActivity.Other))
            result|=SuefTerritorialAutomationTrigger.IdleResident;
        if(prior is null)return result|SuefTerritorialAutomationTrigger.FirstAcceptedClose;
        var before=prior.Workers.Workers.OrderBy(w=>w.Id.Value)
            .Select(w=>(w.Id,w.Owner,w.TacticalTileId,w.Activity,w.Occupation,w.Commodity,w.DemandMultiplierMicro));
        var after=opening.Workers.Workers.OrderBy(w=>w.Id.Value)
            .Select(w=>(w.Id,w.Owner,w.TacticalTileId,w.Activity,w.Occupation,w.Commodity,w.DemandMultiplierMicro));
        if(!before.SequenceEqual(after))result|=SuefTerritorialAutomationTrigger.WorkforceChanged;
        if(SuefLocalEconomicEvents.AffectedNodes(accepted).Length!=0 ||
            accepted.Witness.MarketEventNodes.Any() || accepted.Witness.LogisticsEventNodes.Any())
            result|=SuefTerritorialAutomationTrigger.SharedEconomicEvent;
        if(prior.HumanEfficiency is {AppliesToProduction:true} oldH &&
            opening.HumanEfficiency is {AppliesToProduction:true} newH)
        {
            var oldPeople=prior.Workers.Workers.ToDictionary(w=>w.Id);
            foreach(var worker in opening.Workers.Workers)
            {
                if(!oldPeople.TryGetValue(worker.Id,out var oldWorker))continue;
                if(SuefAiGrowthEventGate.MaterialNutritionChange(
                    oldH.ReadProductionEfficiency(oldWorker,prior.Treasury.LastSettledEconomicCycleOrdinal),
                    newH.ReadProductionEfficiency(worker,opening.Treasury.LastSettledEconomicCycleOrdinal),nutritionThreshold))
                {
                    result|=SuefTerritorialAutomationTrigger.NutritionChanged;
                    break;
                }
            }
        }
        return result;
    }
}
