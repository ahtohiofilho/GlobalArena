using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

// A trusted host supplies the AI roster and comparable alternatives. No
// implicit classification of a civilization as human or artificial.
internal sealed record SuefAiGrowthRequest(CivilizationId Owner,ulong HorizonMicro,
    BigInteger MinimumCashScaled,int MaxBirthNodes,
    IReadOnlyList<FoundationEconomicOpportunityQuote>? Alternatives=null,
    bool PlanningInputsChanged=false,int MaxMigrationChecks=0,ulong ProductiveMoneyMicro=0UL,int MaxProductiveChecks=0,ulong LogisticsMoneyMicro=0UL,int MaxLogisticsChecks=0,bool LocalSurplusGrowth=false,bool EnableTerritorialBootstrap=false,bool EnableTerritorialStrategic=false);

internal sealed record SuefAiGrowthOwnerDecision(CivilizationId Owner,SuefAiGrowthPlanningResult Result);

/// <summary>Detached batch, evaluated on one unchanged accepted opening.
/// Submission remains the ordinary H6 collective boundary. No cached
/// canonical decisions, speculative birth sites, or shared AI budget.</summary>
internal sealed class SuefAiGrowthBatch
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly IReadOnlyList<SuefGrowthPurchaseDraft> _drafts;
    internal IReadOnlyList<SuefAiGrowthOwnerDecision> Decisions { get; }
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening);
    internal IReadOnlyList<SuefGrowthPurchaseDraft> PurchaseDrafts=>IsCurrent?_drafts:
        throw new InvalidOperationException("AI growth batch belongs to a stale opening.");

    private SuefAiGrowthBatch(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefAiGrowthOwnerDecision[] decisions)
    {
        _session=session; _opening=opening;
        Decisions=Array.AsReadOnly(decisions);
        _drafts=Array.AsReadOnly(decisions.Select(d=>d.Result.Assessment?.PurchaseDraft)
            .OfType<SuefGrowthPurchaseDraft>().ToArray());
    }

    internal static void RequireValidRequests(WorldState opening,IReadOnlyList<SuefAiGrowthRequest> rows)
    {
        if(rows.Any(r=>r is null || !opening.Civilizations.Civilizations.Contains(r.Owner) ||
            r.HorizonMicro==0UL || r.MinimumCashScaled.Sign<0 || r.MaxBirthNodes<=0 || r.MaxMigrationChecks<0 || r.MaxProductiveChecks<0 ||
            (r.ProductiveMoneyMicro==0UL)!=(r.MaxProductiveChecks==0) || r.MaxLogisticsChecks<0 ||
            (r.LogisticsMoneyMicro==0UL)!=(r.MaxLogisticsChecks==0)) ||
            rows.Select(r=>r.Owner).Distinct().Count()!=rows.Count)
            throw new ArgumentException("AI requests require unique actual owners and explicit valid planning inputs.");
    }

    internal static SuefAiGrowthBatch Prepare(SuefConsecutiveEconomicSession session,
        IEnumerable<SuefAiGrowthRequest> requests)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(requests);
        var opening=session.Current;
        var rows=requests.ToArray();
        RequireValidRequests(opening,rows);
        var decisions=rows.OrderBy(r=>r.Owner.Value).Select(r=>new SuefAiGrowthOwnerDecision(r.Owner,
            session.PlanGrowthOnEvents(r.Owner,r.HorizonMicro,r.MinimumCashScaled,r.MaxBirthNodes,
                r.Alternatives,r.PlanningInputsChanged,r.MaxMigrationChecks,r.ProductiveMoneyMicro,r.MaxProductiveChecks,r.LogisticsMoneyMicro,r.MaxLogisticsChecks,r.LocalSurplusGrowth))).ToArray();
        if(!ReferenceEquals(session.Current,opening))
            throw new InvalidOperationException("Opening changed during collective AI planning.");
        return new(session,opening,decisions);
    }
}


// Noncanonical orchestration receipt. Deferred owners are explicitly
// reported so the host can reoffer the opportunity when commitments change.
internal sealed record SuefAiGrowthTurnReceipt(SuefFirstEconomicPublication Publication,
    IReadOnlyList<SuefAiGrowthOwnerDecision> Decisions,IReadOnlyList<CivilizationId> DeferredOwners)
{
    internal SuefProvincialExpansionTurn? Expansion { get; init; }
    internal SuefProvincialExpansionScheduledTurn? ScheduledExpansion { get; init; }
    internal SuefStrategicExpansionTurn? StrategicExpansion { get; init; }
}
