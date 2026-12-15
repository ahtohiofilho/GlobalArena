using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Trusted host-side intent. Only the bounded planner can create a draft;
// callers cannot inject arbitrary orders or substitute forecast evidence.
// No player-visible foreign market data or automatic game default.
internal sealed class SuefTerritorialOccupationDraft
{
    private readonly SuefConsecutiveEconomicSession _session;
    private readonly WorldState _opening;
    private readonly SuefFirstEconomicPublication _publication;
    internal SuefMultiOwnerSequentialPlan Plan { get; }
    internal CivilizationId Owner=>Plan.Owner;
    internal bool IsCurrent=>ReferenceEquals(_session.Current,_opening) &&
        ReferenceEquals(_session.LatestAccepted,_publication);

    private SuefTerritorialOccupationDraft(SuefConsecutiveEconomicSession session,WorldState opening,
        SuefFirstEconomicPublication publication,SuefMultiOwnerSequentialPlan plan)
    {
        _session=session;_opening=opening;_publication=publication;Plan=plan;
    }

    internal static SuefTerritorialOccupationDraft Prepare(SuefConsecutiveEconomicSession session,
        SuefMultiOwnerTerritorialPaths paths,CivilizationId owner,IReadOnlyList<PhysicalWorkerId> candidates,
        int maxQuotes,long maxBuyerChecks,BigInteger marginScaled,bool distinguishBudget=false)
    {
        ArgumentNullException.ThrowIfNull(session);
        var opening=session.Current;
        var publication=session.LatestAccepted??throw new InvalidOperationException("Require an accepted opening.");
        var plan=SuefMultiOwnerTerritorialBaseline.PlanOccupations(session,paths,owner,candidates,
            maxQuotes,maxBuyerChecks,marginScaled,distinguishBudget:distinguishBudget);
        if(!ReferenceEquals(session.Current,opening) || !ReferenceEquals(session.LatestAccepted,publication) ||
            plan.SourceCycle!=opening.Revision)
            throw new InvalidOperationException("Opening changed during territorial occupation planning.");
        return new(session,opening,publication,plan);
    }

    internal void RequireMatches(SuefConsecutiveEconomicSession session)
    {
        if(!ReferenceEquals(session,_session))
            throw new ArgumentException("Occupation draft belongs to a different session.");
        if(!IsCurrent)
            throw new InvalidOperationException("Stale territorial occupation draft; prepare for the current opening.");
    }
}

internal sealed record SuefTerritorialOccupationTurnReceipt(SuefFirstEconomicPublication Publication,
    bool DeferredForExplicitOrders,IReadOnlyList<SuefLocalOccupationOrder> SubmittedAutomaticOrders);
