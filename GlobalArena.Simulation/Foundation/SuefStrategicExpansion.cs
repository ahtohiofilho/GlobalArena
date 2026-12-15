using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Civilization-wide, read-only frontier exploration. Physical routes are
// suggestions over known land, not settlement, movement or spending orders.
internal sealed record SuefStrategicExpansionPolicy(CivilizationId Owner,int MaxHops,
    int MaxEdgeChecks,int MaxCandidates);

internal sealed record SuefStrategicExpansionCandidate(SuefFounderStep FirstStep,
    StrategicCellId SourceProvince,StrategicCellId DestinationProvince,
    IReadOnlyList<PhysicalTacticalTileId> Route,ulong FirstCrossingDurationMicro)
{
    internal PhysicalTacticalTileId Destination=>Route[^1];
    internal int Hops=>Route.Count-1;
}

internal sealed record SuefStrategicExpansionDiscovery(ulong SourceCycle,
    IReadOnlyList<SuefStrategicExpansionCandidate> Candidates,int EdgeChecks,bool Truncated);

internal enum SuefStrategicExpansionReviewStatus { BudgetExceeded,Incomplete,NoImprovement,Promising }

// Real native counterfactual closes for one known route. This is not a
// strategic command or funding authority; no terminal asset valuation.
internal sealed record SuefStrategicExpansionReview(SuefStrategicExpansionCandidate Candidate,
    WorldStateHash OpeningHash,SuefStrategicExpansionReviewStatus Status,int DetachedCloseBound,
    SuefColonizationScenario? Stay,SuefColonizationScenario? Expand)
{
    internal bool Arrived=>Expand is not null &&
        Expand.Turns[^1].WorkerNode==Candidate.Destination && !Expand.Turns[^1].JourneyPending;
    internal BigInteger? IncrementalOperatingResultScaled=>Stay is null || Expand is null?null:
        Expand.OperatingResultScaled-Stay.OperatingResultScaled;
    internal BigInteger? IncrementalClosingCashScaled=>Stay is null || Expand is null?null:
        Expand.ClosingCashScaled-Stay.ClosingCashScaled;
}

// Advisory same-item output at opening H, valued at realized source
// receipts. Neither destination price nor a new transport law is assumed.
internal sealed record SuefStrategicExpansionScreenRow(SuefStrategicExpansionCandidate Candidate,
    ulong SourceOutputMicro,ulong DestinationOutputMicro,BigInteger ObservedSoldMicro,
    BigInteger ObservedReceiptsScaled,BigInteger ScoreScaled);

internal sealed record SuefStrategicExpansionShortlist(SuefStrategicExpansionDiscovery Discovery,
    IReadOnlyList<SuefStrategicExpansionScreenRow> Alternatives,int QuotesUsed,int MissingEvidence,bool BudgetLimited)
{
    internal SuefStrategicExpansionCandidate? Preferred=>Alternatives.FirstOrDefault()?.Candidate;
}

internal sealed record SuefStrategicExpansionSelection(SuefStrategicExpansionShortlist Shortlist,
    SuefStrategicExpansionReview? Review)
{
    internal SuefStrategicExpansionCandidate? Selected=>Review is {Status:SuefStrategicExpansionReviewStatus.Promising}
        ?Review.Candidate:null;
}

// Explicit civilization-wide trial budget, separate from any province's
// automatic investment permissions. This review never spends live cash.
internal sealed record SuefStrategicExpansionInvestmentPolicy(CivilizationId Owner,
    bool AllowLogistics,bool AllowProductive,ulong MaxMoneyMicro,ulong MinimumCashReserveMoneyMicro);

internal enum SuefStrategicExpansionInvestmentStatus
{
    UnsupportedRoute,NotAuthorized,BudgetExceeded,InsufficientCash,UnavailableSite,Reviewed
}

internal sealed record SuefStrategicExpansionInvestmentReview(
    SuefStrategicExpansionCandidate Candidate,WorldStateHash OpeningHash,
    SuefStrategicExpansionInvestmentStatus Status,int DetachedCloseBound,
    SuefColonizationCombinedComparison? Comparison,SuefProvincialExpansionStrategy? Strategy)
{
    internal SuefStrategicRouteInvestmentComparison? RouteComparison { get; init; }
}

// Ground site selection is advisory, not a new transport law. Count
// observed own sales traversing a known available route edge; ties favor
// earlier construction. An explicit trial hop supports reference testing.
internal sealed record SuefStrategicGroundSite(int Hop,PhysicalTacticalEdgeId Edge,
    PhysicalWorkerId Builder,int ObservedSaleTraversals);

// A multi-hop route is not a fabricated adjacent command. One selected
// ground project and one final productive project compete for cash.
internal sealed record SuefStrategicRouteInvestmentComparison(SuefStrategicExpansionReview Bare,
    SuefEdgeFundingOrder GroundFunding,PhysicalWorkerId Builder,SuefProductiveFundingOrder ProductiveFunding,
    IReadOnlyList<SuefColonizationCombinedTurn> Logistics,
    IReadOnlyList<SuefColonizationCombinedTurn> Productive,
    IReadOnlyList<SuefColonizationCombinedTurn> Combined)
{
    internal int GroundHop { get; init; }=1;
    internal bool Arrived(IReadOnlyList<SuefColonizationCombinedTurn> arm)=>
        arm[^1].Close.WorkerNode==Bare.Candidate.Destination && !arm[^1].Close.JourneyPending;
    internal static BigInteger Operating(IReadOnlyList<SuefColonizationCombinedTurn> arm)=>
        arm.Aggregate(BigInteger.Zero,(sum,t)=>sum+t.Close.Economy.ObservedOperatingResultScaled!.Value);
    internal static BigInteger Cash(IReadOnlyList<SuefColonizationCombinedTurn> arm)=>arm[^1].Close.CashScaled;
    internal SuefProvincialExpansionStrategy Choose(BigInteger margin)
    {
        var stay=Bare.Stay!;
        var bare=Bare.Expand!;
        var groundCash=Cash(Logistics);
        var productiveCash=Cash(Productive);
        var combinedCash=Cash(Combined);
        var combinedStatus=SuefProvincialEconomicExpansion.EvaluateCombinedInvestment(
            Arrived(Combined),Combined[^1].GroundActivated,Combined[^1].ProductiveActivated,
            Operating(Combined)-stay.OperatingResultScaled,combinedCash-stay.ClosingCashScaled,
            combinedCash-bare.ClosingCashScaled,combinedCash-groundCash,combinedCash-productiveCash,margin);
        return SuefProvincialEconomicExpansion.SelectInvestmentStrategy(margin,
            Bare.Arrived,bare.OperatingResultScaled-stay.OperatingResultScaled,bare.ClosingCashScaled-stay.ClosingCashScaled,
            Arrived(Logistics) && Logistics[^1].GroundActivated,Operating(Logistics)-stay.OperatingResultScaled,
            groundCash-stay.ClosingCashScaled,groundCash-bare.ClosingCashScaled,
            Arrived(Productive) && Productive[^1].ProductiveActivated,Operating(Productive)-stay.OperatingResultScaled,
            productiveCash-stay.ClosingCashScaled,productiveCash-bare.ClosingCashScaled,
            combinedStatus==SuefProvincialExpansionInvestmentStatus.Promising,combinedCash-stay.ClosingCashScaled);
    }
}

// One shortlisted route, one matched review. If funded admission fails
// before a detached close, a bare review may use the original budget.
// Never run a second comparison after the five native arms have run.
internal sealed record SuefStrategicExpansionInvestmentSelection(
    SuefStrategicExpansionShortlist Shortlist,SuefStrategicExpansionInvestmentReview? Investment,
    SuefStrategicExpansionReview? Bare)
{
    internal SuefProvincialExpansionStrategy? Strategy=>Investment is {Status:SuefStrategicExpansionInvestmentStatus.Reviewed}
        ?Investment.Strategy:Bare is null || Bare.Status==SuefStrategicExpansionReviewStatus.BudgetExceeded
            ?null:Bare.Status==SuefStrategicExpansionReviewStatus.Promising
                ?SuefProvincialExpansionStrategy.Bare:SuefProvincialExpansionStrategy.Stay;
    internal SuefStrategicExpansionCandidate? Selected=>Strategy is { } strategy && strategy!=SuefProvincialExpansionStrategy.Stay
        ?Investment is {Status:SuefStrategicExpansionInvestmentStatus.Reviewed}?Investment.Candidate:Bare?.Candidate
        :null;
    internal int DetachedClosesUsed=>Investment is {Status:SuefStrategicExpansionInvestmentStatus.Reviewed}?Investment.DetachedCloseBound:
        Bare is {Stay:not null,Expand:not null}?Bare.DetachedCloseBound:0;
}

// Compact identity of an actually accepted first close. Further work
// must revalidate accepted history and the native project ledgers.
internal sealed record SuefStrategicExpansionCommitment(SuefStrategicExpansionCandidate Candidate,
    WorldStateHash FirstCloseHash,SuefProvincialExpansionStrategy Strategy,
    int GroundHop,PhysicalWorkerId? Builder,ulong? GroundProjectId,ulong? ProductiveProjectId);

internal sealed record SuefStrategicExpansionExecution(SuefStrategicExpansionInvestmentSelection Selection,
    SuefFirstEconomicPublication Publication,SuefStrategicExpansionCommitment? Commitment);

internal enum SuefStrategicContinuationStatus { Deferred,Complete,Ready }
internal sealed record SuefStrategicContinuationPlan(SuefStrategicContinuationStatus Status,
    IReadOnlyList<SuefFounderStep> Commands,
    IReadOnlyList<FoundationConstructionWorkerAssignment> Ground,
    IReadOnlyList<FoundationProductiveWorkerAssignment> Productive)
{
    internal static SuefStrategicContinuationPlan WithoutWork(SuefStrategicContinuationStatus status)=>
        new(status,Array.Empty<SuefFounderStep>(),Array.Empty<FoundationConstructionWorkerAssignment>(),
            Array.Empty<FoundationProductiveWorkerAssignment>());
}

internal sealed record SuefStrategicContinuation(SuefStrategicContinuationStatus Status,
    SuefFirstEconomicPublication? Publication);

// Trusted host opts in one AI civilization to a single strategic slot.
// Enabled=false pauses existing commitments without losing their identity.
internal sealed record SuefStrategicExpansionTurnRequest(SuefStrategicExpansionPolicy Policy,
    int HorizonTurns,int MaxQuotes,BigInteger MarginScaled,int MaxDetachedCloses,
    SuefStrategicExpansionInvestmentPolicy Investment,ulong LogisticsMoneyMicro,
    ulong ProductiveMoneyMicro,bool Enabled=true);

internal enum SuefStrategicExpansionTurnStatus
{
    ExplicitOrders,Disabled,UnsupportedOpening,CommitmentDeferred,CommitmentAdvanced,CommitmentComplete,Ranked
}

internal sealed record SuefStrategicExpansionTurn(SuefStrategicExpansionTurnStatus Status,
    SuefFirstEconomicPublication Publication,SuefStrategicExpansionInvestmentSelection? Selection,
    SuefStrategicExpansionCommitment? Commitment);
