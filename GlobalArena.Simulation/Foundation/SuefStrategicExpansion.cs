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
    SuefColonizationCombinedComparison? Comparison,SuefProvincialExpansionStrategy? Strategy);
