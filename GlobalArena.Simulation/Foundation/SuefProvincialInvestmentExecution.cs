using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal enum SuefProvincialInvestmentExecutionStatus
{
    ExplicitOrders,NoRecommendation,PermissionDenied,Submitted
}

internal sealed record SuefProvincialInvestmentSubmission(SuefProvincialInvestmentDraft Draft,
    IReadOnlyList<FoundationConstructionWorkerAssignment> GroundWork,
    IReadOnlyList<FoundationProductiveWorkerAssignment> ProductiveWork);

internal sealed record SuefProvincialInvestmentExecutionReceipt(SuefFirstEconomicPublication Publication,
    SuefProvincialInvestmentExecutionStatus Status,SuefProvincialInvestmentCandidate? Submitted);

// The investment status is separate from occupation scheduling. An
// automatically submitted construction uses the collective scheduler's
// explicit-commitment path, without mislabeling it as a manual investment.
internal sealed record SuefProvincialEconomicAutomationReceipt(
    SuefTerritorialCollectiveAutomationReceipt Occupation,
    SuefProvincialInvestmentExecutionStatus? InvestmentStatus,
    SuefProvincialInvestmentCandidate? Submitted)
{
    internal SuefFirstEconomicPublication Publication=>Occupation.Publication;
}

// Host supplies a current, bounded shortlist only when investment inputs
// warrant review. A quiet opening must not capture paths or quote markets.
internal sealed record SuefProvincialInvestmentPlanningRequest(
    SuefProvincialInvestmentPolicy Policy,
    IReadOnlyList<SuefProvincialInvestmentCandidate> Candidates,
    bool ReviewRequested,int MaxCandidates,int MaxQuotes,long MaxBuyerChecks,
    int MaxOrigins,long MaxPairs,long MaxGraphLocations,
    int MaxConditionalCaptures,long MaxConditionalPairs,long MaxConditionalGraphLocations,
    System.Numerics.BigInteger MarginScaled,int HorizonTurns=2);

// One bounded discovery slot per collective close. Policies remain
// owner-specific; pending reviews retain only owner IDs, not stale drafts.
internal sealed record SuefProvincialInvestmentDiscoveryOwner(
    SuefProvincialInvestmentPlanningRequest Limits,
    IReadOnlyList<ulong> ProductiveSizes,int MaxProductiveSites,int MaxProductiveCandidates,
    IReadOnlyList<ulong> RoadSizes,int MaxRoadSites,int MaxRoadCandidates,
    bool PlanningInputsChanged=false);

internal static class SuefProvincialInvestmentExecution
{
    // Preparation alone never spends. The exact candidate must still pass
    // the current host policy, even if it was authorized when ranked.
    internal static SuefProvincialInvestmentSubmission? Reauthorize(SuefConsecutiveEconomicSession session,
        SuefProvincialInvestmentCandidate candidate,SuefProvincialInvestmentPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(policy.Provinces);
        var draft=candidate.Draft;
        draft.RequireMatches(session);
        if(policy.Owner!=draft.Owner ||
            !((draft.Ground.Count==1 && draft.Productive.Count==0) ||
              (draft.Ground.Count==0 && draft.Productive.Count==1)))
            throw new ArgumentException("Require matching owner and one investment.");
        var opening=session.Current;
        var permissions=policy.Provinces.ToArray();
        if(permissions.Any(p=>p is null || !p.Province.IsValid ||
            !session.CurrentProvider.Geography.Boards.ContainsKey(p.Province)) ||
            permissions.Select(p=>p.Province).Distinct().Count()!=permissions.Length)
            throw new ArgumentException("Require unique known province permissions.");
        var province=draft.Spend.Single().Province;
        var road=draft.Ground.SingleOrDefault();
        var productive=draft.Productive.SingleOrDefault();
        ulong money=road?.MoneyMicro??productive!.MoneyMicro;
        var permission=permissions.SingleOrDefault(p=>p.Province==province);
        if(permission is null || (road is not null?!permission.AllowLogistics:!permission.AllowProductive) ||
            money>permission.MaxMoneyMicro || money>policy.MaxMoneyMicro ||
            draft.CashAfterFundingScaled<GlobalArenaMoneyScale.FromMoneyMicro(policy.MinimumCashReserveMoneyMicro))
            return null;
        var builder=opening.Workers.Workers.SingleOrDefault(w=>w.Id==candidate.Builder);
        if(builder is null || builder.Owner!=policy.Owner || builder.CellId!=province ||
            builder.Activity!=PhysicalWorkerActivity.Producing || builder.TacticalTileId is not { } node ||
            (road is not null?!session.IsKnownConstructionSite(policy.Owner,road.Edge,node,road.RiverBank):
                node!=productive!.Target.Node))
            throw new InvalidOperationException("Recommended builder no longer admissible.");
        if(session.CurrentProvider.Policy.ConstructionMoneyMicroPerWholeWork is not { } rate ||
            FoundationConstructionWorkPolicy.RequiredWorkMicro(money,rate)>=1_000_000UL ||
            opening.EdgeTravels.Pending.Count!=0 ||
            opening.Constructions.Projects.Any(p=>!p.IsActivated) ||
            opening.ProductiveInfrastructure.Projects.Any(p=>!p.IsActivated))
            throw new InvalidOperationException("Require isolated sub-turn investment.");
        var refreshed=SuefProvincialInvestmentDraft.Prepare(session,
            policy with {Provinces=Array.AsReadOnly(permissions)},
            new[]{new SuefProvincialInvestmentProposal(province,road,productive)});
        var groundWork=road is null?Array.Empty<FoundationConstructionWorkerAssignment>():
            new[]{new FoundationConstructionWorkerAssignment(candidate.Builder,
                opening.Constructions.Projects.Count==0?1UL:checked(opening.Constructions.Projects.Max(p=>p.Id)+1UL))};
        var productiveWork=productive is null?Array.Empty<FoundationProductiveWorkerAssignment>():
            new[]{new FoundationProductiveWorkerAssignment(candidate.Builder,
                opening.ProductiveInfrastructure.Projects.Count==0?1UL:
                    checked(opening.ProductiveInfrastructure.Projects.Max(p=>p.Id)+1UL))};
        draft.RequireMatches(session);
        return new(refreshed,Array.AsReadOnly(groundWork),Array.AsReadOnly(productiveWork));
    }
}
