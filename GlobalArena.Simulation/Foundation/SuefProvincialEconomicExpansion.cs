using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Province-local economic expansion is intentionally distinct from
// civilization-wide strategic expansion. Native authority remains in the
// accepted economic session; advisory ranking cannot publish a movement.
internal sealed record SuefProvincialEconomicExpansionPolicy(
    CivilizationId Owner,StrategicCellId Province,int HorizonTurns,BigInteger MarginScaled);

internal enum SuefProvincialEconomicExpansionStatus
{
    NotArrived,NoImprovement,Submitted,TravelBeyondHorizon,NoPreferredCandidate
}

internal sealed record SuefProvincialEconomicExpansionReceipt(
    SuefFirstEconomicPublication Publication,SuefProvincialEconomicExpansionStatus Status,
    SuefColonizationComparison? Comparison,SuefFounderStep? Submitted);

// Pure admission seam. Strictly positive native operating and cash deltas
// above the same explicit margin are both required.
internal static class SuefProvincialEconomicExpansion
{
    internal static bool FitsInvestmentLimit(ulong ground,ulong productive,ulong provinceLimit,ulong ownerLimit)
    {
        var total=(BigInteger)ground+productive;
        return ground>0UL && productive>0UL && total<=provinceLimit && total<=ownerLimit;
    }

    internal static bool CanArriveWithin(ulong durationMicro,int horizonTurns)
    {
        if(horizonTurns is <1 or >4)throw new ArgumentOutOfRangeException(nameof(horizonTurns));
        return durationMicro<=checked((ulong)horizonTurns*1_000_000UL);
    }

    // Fixed-point time weighting, preserving sign until the final division.
    internal static BigInteger TimeAdjustedScore(BigInteger gainPerTurn,BigInteger opportunityPerTurn,
        ulong durationMicro,int horizonTurns)
    {
        if(!CanArriveWithin(durationMicro,horizonTurns) || opportunityPerTurn.Sign<0)
            throw new ArgumentException("Require feasible travel and nonnegative opportunity proxy.");
        ulong remaining=checked((ulong)horizonTurns*1_000_000UL-durationMicro);
        return (gainPerTurn*remaining-opportunityPerTurn*durationMicro)/1_000_000UL;
    }

    internal static SuefProvincialExpansionInvestmentStatus EvaluateInvestment(bool arrived,bool activated,
        BigInteger operatingGain,BigInteger cashAgainstStay,BigInteger cashAgainstBare,BigInteger margin)
    {
        if(margin.Sign<0)throw new ArgumentOutOfRangeException(nameof(margin));
        if(!arrived || !activated)return SuefProvincialExpansionInvestmentStatus.Incomplete;
        return Qualifies(true,operatingGain,cashAgainstStay,margin) && cashAgainstBare>margin
            ?SuefProvincialExpansionInvestmentStatus.Promising
            :SuefProvincialExpansionInvestmentStatus.NoImprovement;
    }

    internal static SuefProvincialExpansionInvestmentStatus EvaluateCombinedInvestment(
        bool arrived,bool groundActivated,bool productiveActivated,BigInteger operatingGain,
        BigInteger cashAgainstStay,BigInteger cashAgainstBare,BigInteger cashAgainstLogistics,
        BigInteger cashAgainstProductive,BigInteger margin)
    {
        var status=EvaluateInvestment(arrived,groundActivated && productiveActivated,
            operatingGain,cashAgainstStay,cashAgainstBare,margin);
        if(status!=SuefProvincialExpansionInvestmentStatus.Promising)return status;
        return cashAgainstLogistics>margin && cashAgainstProductive>margin
            ?SuefProvincialExpansionInvestmentStatus.Promising
            :SuefProvincialExpansionInvestmentStatus.NoImprovement;
    }

    // Maximize realized closing cash among independently admissible
    // strategies. Strict comparison retains the cheaper earlier strategy
    // on ties; no speculative terminal asset credit.
    internal static SuefProvincialExpansionStrategy SelectInvestmentStrategy(
        BigInteger margin,bool bareArrived,BigInteger bareOperating,BigInteger bareCash,
        bool groundComplete,BigInteger groundOperating,BigInteger groundCash,BigInteger groundVsBare,
        bool productiveComplete,BigInteger productiveOperating,BigInteger productiveCash,BigInteger productiveVsBare,
        bool combinedPromising,BigInteger combinedCash)
    {
        var best=SuefProvincialExpansionStrategy.Stay;
        var cash=BigInteger.Zero;
        void Consider(SuefProvincialExpansionStrategy strategy,bool eligible,BigInteger gain)
        {
            if(eligible && gain>cash){best=strategy;cash=gain;}
        }
        Consider(SuefProvincialExpansionStrategy.Bare,Qualifies(bareArrived,bareOperating,bareCash,margin),bareCash);
        Consider(SuefProvincialExpansionStrategy.Logistics,
            EvaluateInvestment(groundComplete,groundComplete,groundOperating,groundCash,groundVsBare,margin)
                ==SuefProvincialExpansionInvestmentStatus.Promising,groundCash);
        Consider(SuefProvincialExpansionStrategy.Productive,
            EvaluateInvestment(productiveComplete,productiveComplete,productiveOperating,productiveCash,productiveVsBare,margin)
                ==SuefProvincialExpansionInvestmentStatus.Promising,productiveCash);
        Consider(SuefProvincialExpansionStrategy.Combined,combinedPromising,combinedCash);
        return best;
    }

    internal static SuefProvincialEconomicExpansionStatus NativeStatus(
        SuefColonizationComparison comparison,BigInteger margin)
        =>!comparison.Arrived?SuefProvincialEconomicExpansionStatus.NotArrived:
            Qualifies(true,comparison.IncrementalOperatingResultScaled,
                comparison.IncrementalClosingCashScaled,margin)
                ?SuefProvincialEconomicExpansionStatus.Submitted:SuefProvincialEconomicExpansionStatus.NoImprovement;

    internal static bool Qualifies(bool arrived,BigInteger operatingDeltaScaled,
        BigInteger cashDeltaScaled,BigInteger marginScaled)
    {
        if(marginScaled.Sign<0)throw new ArgumentOutOfRangeException(nameof(marginScaled));
        return arrived && operatingDeltaScaled>marginScaled && cashDeltaScaled>marginScaled;
    }
}

 // Full-effort technical readings after arrival, not additive across goods.
internal sealed record SuefProvincialExpansionProductionRow(PhysicalWorkerId Worker,CivilizationId Owner,
    CommodityId Item,ulong Before,ulong After);
internal sealed record SuefProvincialExpansionProductionReading(ulong CrossingDurationMicro,int QuoteCount,
    int QuoteBound,IReadOnlyList<SuefProvincialExpansionProductionRow>? Rows)
{
    internal bool BudgetExceeded=>Rows is null;
    internal BigInteger Delta(CivilizationId owner,CommodityId item)
        =>(Rows??throw new InvalidOperationException("Production preview exceeded budget."))
            .Where(r=>r.Owner==owner && r.Item==item)
            .Aggregate(BigInteger.Zero,(sum,r)=>sum+(BigInteger)r.After-r.Before);
}

internal enum SuefProvincialExpansionScreenStatus
{
    TravelBeyondHorizon,NutritionRisk,LowPriority,Promising
}

internal sealed record SuefProvincialExpansionEconomicScreen(ulong CrossingDurationMicro,
    SuefProvincialExpansionMarketReading? Market,BigInteger? ScoreScaled,
    SuefProvincialExpansionScreenStatus Status);

internal sealed record SuefProvincialExpansionCandidate(SuefFounderStep Step,ulong CrossingDurationMicro);
internal sealed record SuefProvincialExpansionDiscovery(ulong SourceCycle,
    IReadOnlyList<SuefProvincialExpansionCandidate> Candidates,int Examined,bool Truncated);

internal sealed record SuefProvincialExpansionRankRow(SuefProvincialExpansionCandidate Candidate,
    BigInteger ScoreScaled,SuefProvincialExpansionScreenStatus Status);
internal sealed record SuefProvincialExpansionRanking(SuefProvincialExpansionDiscovery Discovery,
    IReadOnlyList<SuefProvincialExpansionRankRow> Alternatives,bool BudgetLimited,
    int QuoteBoundUsed,long BuyerCheckBoundUsed,int PathCaptures,long PathPairs,long GraphLocations)
{
    internal SuefFounderStep? Preferred=>Alternatives.FirstOrDefault(
        r=>r.Status==SuefProvincialExpansionScreenStatus.Promising)?.Candidate.Step;
    // A weak bare result need not exclude an infrastructure opportunity.
    // Only the highest ranked non-nutrition-risk candidate is considered,
    // and only when the caller can fund the complete native comparison.
    internal SuefFounderStep? InvestmentTrial=>Preferred??Alternatives.FirstOrDefault(
        r=>r.Status==SuefProvincialExpansionScreenStatus.LowPriority)?.Candidate.Step;
}

internal sealed record SuefRankedProvincialExpansionReceipt(SuefProvincialExpansionRanking Ranking,
    SuefProvincialEconomicExpansionReceipt Execution);

internal enum SuefProvincialExpansionInvestmentStatus
{
    BudgetExceeded,InsufficientCash,Incomplete,NoImprovement,Promising
}
internal sealed record SuefProvincialExpansionLogisticsReview(SuefProvincialExpansionInvestmentStatus Status,
    SuefColonizationLogisticsComparison? Comparison,int DetachedCloseBound);

internal sealed record SuefProvincialExpansionProductiveReview(SuefProvincialExpansionInvestmentStatus Status,
    SuefColonizationProductiveComparison? Comparison,int DetachedCloseBound);

internal sealed record SuefProvincialExpansionCombinedReview(SuefProvincialExpansionInvestmentStatus Status,
    SuefColonizationCombinedComparison? Comparison,int DetachedCloseBound);

internal enum SuefProvincialExpansionStrategy { Stay,Bare,Logistics,Productive,Combined }
internal sealed record SuefProvincialExpansionInvestmentExecution(SuefProvincialExpansionCombinedReview Review,
    SuefProvincialExpansionStrategy Strategy,SuefFirstEconomicPublication Publication);

internal enum SuefProvincialExpansionContinuationStatus { Deferred,Complete,Advanced }
internal sealed record SuefProvincialExpansionContinuation(SuefProvincialExpansionContinuationStatus Status,
    SuefFirstEconomicPublication? Publication);

// Read-only native labor plan. Ready may contain no assignments while a
// funded colonist is still crossing; it never contains new funding.
internal enum SuefProvincialExpansionContinuationPlanStatus { Deferred,Complete,Ready }
internal sealed record SuefProvincialExpansionContinuationPlan(
    SuefProvincialExpansionContinuationPlanStatus Status,
    IReadOnlyList<FoundationConstructionWorkerAssignment> Ground,
    IReadOnlyList<FoundationProductiveWorkerAssignment> Productive)
{
    internal static SuefProvincialExpansionContinuationPlan WithoutWork(
        SuefProvincialExpansionContinuationPlanStatus status)
        =>new(status,Array.Empty<FoundationConstructionWorkerAssignment>(),
            Array.Empty<FoundationProductiveWorkerAssignment>());
}

internal enum SuefProvincialExpansionMode { Manual,Bare,WithInvestments }
internal sealed record SuefProvincialExpansionPermission(StrategicCellId Province,SuefProvincialExpansionMode Mode);
internal enum SuefProvincialExpansionAutomationStatus { Deferred,BudgetLimited,BareReviewed,InvestmentReviewed }
internal sealed record SuefProvincialExpansionAutomationReceipt(SuefProvincialExpansionAutomationStatus Status,
    SuefProvincialEconomicExpansionReceipt? Bare,SuefProvincialExpansionInvestmentExecution? Investment);

internal sealed record SuefProvincialExpansionInvestmentPlan(SuefFounderStep Candidate,
    PhysicalWorkerId Builder,FoundationProductiveTarget Target,
    ulong LogisticsMoneyMicro,ulong ProductiveMoneyMicro,int MaxDetachedCloses);
// Explicit trial sizes, not a spending authorization or a new budget.
// Resolve the builder and destination only after the current ranking.
internal sealed record SuefProvincialExpansionInvestmentSizes(
    ulong LogisticsMoneyMicro,ulong ProductiveMoneyMicro,int MaxDetachedCloses)
{
    internal bool IsValid=>LogisticsMoneyMicro>0UL && ProductiveMoneyMicro>0UL && MaxDetachedCloses>=0;
}

// Compact continuation identity: references only accepted funding and
// existing native projects. No detached scenario or treasury in a save.
internal sealed record SuefProvincialExpansionCommitmentIdentity(
    WorldStateHash FundingHash,SuefFounderStep Step,PhysicalWorkerId? GroundBuilder,
    ulong? GroundProjectId,ulong? ProductiveProjectId);

internal sealed record SuefProvincialExpansionCommitment(SuefProvincialExpansionInvestmentExecution? Execution,
    SuefFirstEconomicPublication Opening,SuefProvincialExpansionCommitmentIdentity? Identity=null);

internal sealed record SuefProvincialExpansionSavedState(SuefProvincialExpansionTurnRequest Request,
    SuefProvincialExpansionCommitmentIdentity? Commitment);

// One explicitly scheduled provincial review slot per collective turn.
// The trusted host may change budgets or permission on the next opening.
internal sealed record SuefProvincialExpansionTurnRequest(
    SuefProvincialEconomicExpansionPolicy Policy,SuefProvincialExpansionPermission Permission,
    int MaxCandidates,int MaxEvaluations,int MaxQuotes,long MaxBuyerChecks,
    int MaxOrigins,long MaxPairs,long MaxGraphLocations,
    SuefProvincialInvestmentPolicy? InvestmentPolicy=null,
    SuefProvincialExpansionInvestmentPlan? InvestmentPlan=null,
    SuefProvincialExpansionInvestmentSizes? InvestmentSizes=null);

// Explicit scheduling metadata, not canonical world state. A cursor is
// advanced only by a reviewed slot, not by blocked or manual turns.
internal readonly record struct SuefProvincialExpansionScope(CivilizationId Owner,StrategicCellId Province)
{
    internal static SuefProvincialExpansionScope From(SuefProvincialExpansionTurnRequest request)
        =>new(request.Policy.Owner,request.Policy.Province);
}
internal sealed record SuefProvincialExpansionSchedule(
    SuefProvincialExpansionScope? LastReviewed=null,
    SuefProvincialExpansionScope? FundedScope=null,
    SuefProvincialExpansionCommitment? Commitment=null);
// Noncanonical archive contains the cursor and funded identity, never
// a detached forecast or publication object.
internal sealed record SuefProvincialExpansionSavedRoster(
    IReadOnlyList<SuefProvincialExpansionTurnRequest> Requests,
    SuefProvincialExpansionScope? LastReviewed,
    SuefProvincialExpansionScope? FundedScope,
    SuefProvincialExpansionCommitmentIdentity? Commitment);
internal sealed record SuefProvincialExpansionScheduledTurn(
    SuefProvincialExpansionScope? Selected,SuefProvincialExpansionTurn Turn,
    SuefProvincialExpansionSchedule Next);

internal enum SuefProvincialExpansionTurnStatus
{
    ExplicitOrders,Disabled,UnsupportedOpening,CommitmentAdvanced,CommitmentDeferred,Ranked,CadenceDeferred
}
internal sealed record SuefProvincialExpansionTurn(SuefProvincialExpansionTurnStatus Status,
    SuefFirstEconomicPublication Publication,SuefProvincialExpansionRanking? Ranking,
    SuefProvincialExpansionAutomationReceipt? Automation=null,
    SuefProvincialExpansionCommitment? Commitment=null)
{
    // Transient evidence only. Neither a save field nor another authorization.
    internal IReadOnlyList<SuefColonizationComparison> BareComparisons { get; init; }=
        Array.Empty<SuefColonizationComparison>();
}
