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
    SharedEconomicEvent=8, NutritionChanged=16, PlanningInputsChanged=32, PendingSweep=64
}

internal enum SuefTerritorialAutomationStatus
{
    NoAcceptedOpening, ExplicitOrders, UnsupportedProfile, NoCandidates, QuietOpening, Planned, BudgetDeferred, DisabledScope, AwaitingRotation
}

internal sealed record SuefTerritorialAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,
    SuefMultiOwnerSequentialPlan? Plan,IReadOnlyList<SuefLocalOccupationOrder> SubmittedAutomaticOrders,
    SuefTerritorialBudgetLimit? BudgetLimit=null,
    int RemainingCandidates=0);

internal sealed record SuefTerritorialCollectiveAutomationOwner(CivilizationId Owner,int MaxCandidates,
    BigInteger MarginScaled,bool PlanningInputsChanged=false,IReadOnlyList<StrategicCellId>? EnabledProvinces=null);

internal sealed record SuefTerritorialCollectiveAutomationRequest(
    IReadOnlyList<SuefTerritorialCollectiveAutomationOwner> Owners,
    int MaxOrigins,long MaxPairs,long MaxGraphLocations,int MaxQuotes,long MaxBuyerChecks);

internal sealed record SuefTerritorialCollectiveAutomationOwnerReading(CivilizationId Owner,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,int RemainingCandidates);

internal sealed record SuefTerritorialCollectiveAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,IReadOnlyList<SuefTerritorialCollectiveAutomationOwnerReading> Owners,
    SuefTerritorialCollectivePlan? Plan,IReadOnlyList<SuefLocalOccupationOrder> SubmittedAutomaticOrders,
    SuefTerritorialBudgetLimit? BudgetLimit=null);

// Null = civilization-wide permission (legacy opt-in request).
// Empty = manual-only; a nonempty list explicitly enables those provinces.
// A strategic region ID is not a territorial title. The caller never
// supplies worker IDs, and the live census always determines eligibility.
internal sealed class SuefTerritorialProvinceScope
{
    private readonly StrategicCellId[]? _enabled;
    internal bool Disabled=>_enabled is {Length:0};
    private SuefTerritorialProvinceScope(StrategicCellId[]? enabled)=>_enabled=enabled;
    internal static SuefTerritorialProvinceScope All { get; }=new(null);
    internal static SuefTerritorialProvinceScope Capture(IReadOnlyList<StrategicCellId>? enabled,
        Func<StrategicCellId,bool> knownProvince)
    {
        if(enabled is null)return All;
        var ids=enabled.ToArray();
        if(ids.Any(id=>!id.IsValid || !knownProvince(id)) || ids.Distinct().Count()!=ids.Length)
            throw new ArgumentException("Require distinct valid strategic provinces.");
        return new(ids.OrderBy(id=>id.Value).ToArray());
    }
    internal bool Includes(StrategicCellId province)=>_enabled is null || _enabled.Contains(province);
    internal bool Matches(SuefTerritorialProvinceScope other)
        =>_enabled is null?other._enabled is null:other._enabled is not null && _enabled.SequenceEqual(other._enabled);
}

// Deterministic circular owner priority. Resume strictly after the
// previous first owner, even if that owner is no longer enabled.
internal static class SuefTerritorialOwnerRotation
{
    internal static CivilizationId[] Order(IEnumerable<CivilizationId> owners,CivilizationId? previousFirst)
    {
        var sorted=owners.OrderBy(o=>o.Value).ToArray();
        if(sorted.Length==0 || sorted.Distinct().Count()!=sorted.Length)
            throw new ArgumentException("Require distinct participating owners.");
        if(previousFirst is not { } first)return sorted;
        int start=Array.FindIndex(sorted,o=>o.Value>first.Value);
        if(start<0)start=0;
        return sorted.Skip(start).Concat(sorted.Take(start)).ToArray();
    }
}

// Noncanonical, per-owner host scheduling only. Never retain market
// evidence or orders across accepted openings. Drain a finite sweep
// before replenishing it, even if the same idle resident persists.
internal sealed class SuefTerritorialAutomationSweep
{
    private readonly PhysicalWorkerId[] _remaining;
    private readonly bool _refresh;
    internal static SuefTerritorialAutomationSweep Empty { get; }=new(Array.Empty<PhysicalWorkerId>(),false);
    internal int RemainingCount=>_remaining.Length;

    private SuefTerritorialAutomationSweep(PhysicalWorkerId[] remaining,bool refresh)
    {
        _remaining=remaining;_refresh=refresh;
    }

    internal SuefTerritorialAutomationSweep RequestRefresh()=>new(_remaining,true);

    internal (SuefTerritorialAutomationSweep Sweep,PhysicalWorkerId[] Candidates,
        SuefTerritorialAutomationTrigger Triggers) Select(
        IReadOnlyList<(PhysicalWorkerId Worker,bool Idle)> eligible,int maxCandidates,
        SuefTerritorialAutomationTrigger events)
    {
        if(maxCandidates<=0 || eligible.Select(w=>w.Worker).Distinct().Count()!=eligible.Count)
            throw new ArgumentException("Require unique eligible residents and positive candidate cap.");
        var ordered=eligible.OrderBy(w=>w.Idle?0:1).ThenBy(w=>w.Worker.Value).Select(w=>w.Worker).ToArray();
        var pending=_remaining.ToHashSet();
        var remaining=ordered.Where(pending.Contains).ToArray();
        bool continuation=remaining.Length!=0 || _refresh;
        bool refresh=_refresh;
        if(remaining.Length==0)
        {
            if(events==SuefTerritorialAutomationTrigger.None && !refresh)
                return (Empty,Array.Empty<PhysicalWorkerId>(),events);
            remaining=ordered;
            refresh=false;
        }
        else if((events & ~SuefTerritorialAutomationTrigger.IdleResident)!=SuefTerritorialAutomationTrigger.None)
        {
            // A new material event can request another sweep, but never
            // put already assessed workers ahead of this sweep's tail.
            refresh=true;
        }
        if(continuation)events|=SuefTerritorialAutomationTrigger.PendingSweep;
        return (new(remaining,refresh),remaining.Take(maxCandidates).ToArray(),events);
    }

    internal SuefTerritorialAutomationSweep Complete(IReadOnlyList<PhysicalWorkerId> evaluated)
    {
        if(evaluated.Count==0 || !_remaining.Take(evaluated.Count).SequenceEqual(evaluated))
            throw new InvalidOperationException("Require the exact evaluated sweep prefix.");
        return new(_remaining.Skip(evaluated.Count).ToArray(),_refresh);
    }
}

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
