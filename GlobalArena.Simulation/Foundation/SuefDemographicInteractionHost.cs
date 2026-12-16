using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// Player sessions bind a fixed AI request set. Save only the planning
// history needed to compare those trusted requests on the next close.
internal sealed record SuefAiContinuation(bool HasPriorRequests,IReadOnlyList<CivilizationId> DeferredOwners);

/// <summary>Single-human, single-writer SUEF interaction coordinator.
/// Owns only transient demographic input and AI planning invalidation.
/// All other collective orders remain supplied by the trusted caller.
/// No new economic authority, persistence format or graphical dependency.
/// </summary>
internal sealed class SuefDemographicInteractionHost
{
    private readonly SuefConsecutiveEconomicSession _session;
    private WorldState _opening;
    private readonly HashSet<CivilizationId> _ai;
    private SuefHumanGrowthControl? _control;
    private Dictionary<CivilizationId,SuefAiGrowthRequest> _lastRequests=new();
    private HashSet<CivilizationId> _deferred=new();
    internal CivilizationId HumanOwner { get; }

    internal SuefDemographicInteractionHost(SuefConsecutiveEconomicSession session,CivilizationId humanOwner)
    {
        ArgumentNullException.ThrowIfNull(session);
        if(!session.Current.Civilizations.Civilizations.Contains(humanOwner))
            throw new ArgumentException("Unknown human civilization.");
        if(session.CurrentProvider.PurchasedGrowth is null)
            throw new InvalidOperationException("Purchased growth is not enabled.");
        _session=session; _opening=session.Current; HumanOwner=humanOwner;
        _ai=_opening.Civilizations.Civilizations.Where(o=>o!=humanOwner).ToHashSet();
    }

    private void RequireOpening()
    {
        if(!ReferenceEquals(_session.Current,_opening))
            throw new InvalidOperationException("The interaction host lost its accepted opening.");
    }

    private SuefHumanGrowthControl Control()
    {
        RequireOpening();
        return _control??=new SuefHumanGrowthControl(_session,HumanOwner);
    }

    internal SuefHumanGrowthView Growth=>Control().View;
    internal bool TryAddOne()=>Control().TryAddOne();
    internal bool RemoveOne()=>Control().RemoveOne();
    internal void CancelAll()=>Control().CancelAll();
    internal void ReplaceHumanPlan(IEnumerable<SuefFounderStep>? movement=null,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null)
    {
        RequireOpening();
        if(_control is null)
            _control=new SuefHumanGrowthControl(_session,HumanOwner,movement,funding,productiveFunding);
        else _control.ReplacePlan(movement,funding,productiveFunding);
    }

    private static bool Changed(SuefAiGrowthRequest before,SuefAiGrowthRequest next)=>
        before.HorizonMicro!=next.HorizonMicro || before.MinimumCashScaled!=next.MinimumCashScaled ||
        before.MaxBirthNodes!=next.MaxBirthNodes || before.MaxMigrationChecks!=next.MaxMigrationChecks ||
        before.ProductiveMoneyMicro!=next.ProductiveMoneyMicro || before.MaxProductiveChecks!=next.MaxProductiveChecks ||
        before.LogisticsMoneyMicro!=next.LogisticsMoneyMicro || before.MaxLogisticsChecks!=next.MaxLogisticsChecks ||
        before.LocalSurplusGrowth!=next.LocalSurplusGrowth ||
        before.EnableTerritorialBootstrap!=next.EnableTerritorialBootstrap ||
        before.EnableTerritorialStrategic!=next.EnableTerritorialStrategic ||
        !(before.Alternatives??Array.Empty<FoundationEconomicOpportunityQuote>())
            .SequenceEqual(next.Alternatives??Array.Empty<FoundationEconomicOpportunityQuote>());

    internal SuefAiContinuation CaptureFixedContinuation(IReadOnlyList<SuefAiGrowthRequest> requests)
    {
        RequireOpening();
        if(_lastRequests.Count!=0 && (_lastRequests.Count!=requests.Count ||
            requests.Any(r=>!_lastRequests.TryGetValue(r.Owner,out var prior) || Changed(prior,r))))
            throw new InvalidOperationException("Continuation requires the fixed player AI request set.");
        return new(_lastRequests.Count!=0,Array.AsReadOnly(_deferred.OrderBy(o=>o.Value).ToArray()));
    }

    internal void RestoreFixedContinuation(SuefAiContinuation continuation,IReadOnlyList<SuefAiGrowthRequest> requests)
    {
        RequireOpening();
        ArgumentNullException.ThrowIfNull(continuation);
        if(_lastRequests.Count!=0 || _deferred.Count!=0)
            throw new InvalidOperationException("Restore requires a fresh interaction host.");
        SuefAiGrowthBatch.RequireValidRequests(_opening,requests);
        if(!_ai.SetEquals(requests.Select(r=>r.Owner)) ||
            continuation.DeferredOwners.Distinct().Count()!=continuation.DeferredOwners.Count ||
            continuation.DeferredOwners.Any(o=>!_ai.Contains(o)) ||
            (!continuation.HasPriorRequests && continuation.DeferredOwners.Count!=0))
            throw new InvalidDataException("Invalid fixed AI continuation.");
        _lastRequests=continuation.HasPriorRequests?requests.ToDictionary(r=>r.Owner):new();
        _deferred=continuation.DeferredOwners.ToHashSet();
    }

    internal SuefAiGrowthTurnReceipt Advance(IEnumerable<SuefAiGrowthRequest> aiRequests,
        IEnumerable<SuefFounderStep> commands,
        IEnumerable<SuefEdgeFundingOrder>? funding=null,
        IEnumerable<FoundationConstructionWorkerAssignment>? construction=null,
        IEnumerable<SuefPaidServiceOrder>? serviceOrders=null,
        IEnumerable<SuefLocalActivityOrder>? activityOrders=null,
        IEnumerable<SuefProductiveFundingOrder>? productiveFunding=null,
        IEnumerable<FoundationProductiveWorkerAssignment>? productiveConstruction=null,
        IEnumerable<SuefLocalOccupationOrder>? occupationOrders=null,bool reassessActive=false,
        SuefProvincialExpansionTurnRequest? expansion=null,
        SuefProvincialExpansionCommitment? expansionCommitment=null,
        IReadOnlyList<SuefProvincialExpansionTurnRequest>? expansionRoster=null,
        SuefProvincialExpansionSchedule? expansionSchedule=null,
        SuefStrategicExpansionTurnRequest? strategic=null,
        SuefStrategicExpansionCommitment? strategicCommitment=null,
        IEnumerable<SuefElectricalFundingOrder>? electricalFunding=null,
        IEnumerable<SuefElectricalWorkOrder>? electricalWork=null,
        IEnumerable<SuefIndustrialFundingOrder>? industrialFunding=null,
        IEnumerable<SuefIndustrialWorkOrder>? industrialWork=null,IEnumerable<SuefMilitaryPurchaseOrder>? militaryPurchases=null,IEnumerable<SuefMilitaryMoveOrder>? militaryMoves=null,IEnumerable<SuefMilitaryEngagementOrder>? militaryEngagements=null,IEnumerable<SuefMilitaryHostilityOrder>? militaryHostility=null,IEnumerable<SuefMilitaryInfrastructureOrder>? militaryInfrastructure=null)
    {
        RequireOpening();
        ArgumentNullException.ThrowIfNull(aiRequests);
        var requests=aiRequests.ToArray();
        SuefAiGrowthBatch.RequireValidRequests(_opening,requests);
        if(!_ai.SetEquals(requests.Select(r=>r.Owner)))
            throw new ArgumentException("Each nonhuman civilization needs exactly one AI request.");
        // Freeze alternatives before comparison; caller-owned collections
        // cannot silently mutate the previous accepted planning inputs.
        var frozen=requests.Select(r=>r with {
            Alternatives=Array.AsReadOnly((r.Alternatives??Array.Empty<FoundationEconomicOpportunityQuote>()).ToArray())
        }).ToArray();
        var nextRequests=frozen.ToDictionary(r=>r.Owner);
        var effective=frozen.Select(r=>r with { PlanningInputsChanged=r.PlanningInputsChanged ||
            _deferred.Contains(r.Owner) || !_lastRequests.TryGetValue(r.Owner,out var prior) || Changed(prior,r) }).ToArray();
        var drafts=_control is not null && _control.View.PendingQuantity>0UL
            ?new[]{_control.DraftForSubmission()}:Array.Empty<SuefGrowthPurchaseDraft>();
        // No eager preview after publication. A failed close keeps the
        // current inputs and retry history; a successful close invalidates
        // the old control and creates the next quote only on demand.
        var receipt=_session.AdvanceWithAiGrowth(effective,drafts,commands,funding,construction,serviceOrders,
            activityOrders,productiveFunding,productiveConstruction,occupationOrders,reassessActive,expansion,expansionCommitment,
            expansionRoster,expansionSchedule,strategic,strategicCommitment,electricalFunding,electricalWork,industrialFunding,industrialWork,militaryPurchases,militaryMoves,militaryEngagements,militaryHostility,militaryInfrastructure);
        _opening=receipt.Publication.State;
        _control=null;
        _lastRequests=nextRequests;
        _deferred=receipt.DeferredOwners.ToHashSet();
        return receipt;
    }
}
