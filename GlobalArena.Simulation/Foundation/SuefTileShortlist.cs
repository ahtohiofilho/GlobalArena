using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileSpecializationNomination(PhysicalTacticalTileId Node,PhysicalWorkerId Worker);
internal sealed record SuefTileInvestmentNomination(StrategicCellId Province,SuefProductiveFundingOrder Funding,
    PhysicalWorkerId Builder);
internal sealed record SuefTileShortlistLimits(int MaxCandidates,int MaxQuotes,long MaxBuyerChecks,
    int MaxOrigins,long MaxPairs,long MaxGraphLocations,int MaxGrowthCohorts,int MaxNativeCloses);
internal sealed record SuefTileShortlistRequest(CivilizationId Owner,int Turns,BigInteger MinimumCashScaled,
    IReadOnlyList<SuefTileSpecializationNomination> Specializations,IReadOnlyList<SuefFounderStep> Migrations,
    SuefProvincialInvestmentPolicy? InvestmentPolicy,IReadOnlyList<SuefTileInvestmentNomination> Investments,
    bool EnableGrowth,SuefTileShortlistLimits Limits);

// Candidate count bounds all screens; technical quotes and buyer checks
// cover the two existing counted estimators. Investment checks and growth
// cohorts are separately reported, not misrepresented as technical quotes.
internal sealed record SuefTileShortlist(SuefTileFinalistReview Review,int ExaminedCandidates,int QuoteCount,
    long BuyerChecks,int InvestmentChecks,int GrowthCohorts,SuefTileNutritionHorizon? Specialization,
    SuefTileMigrationEstimate? Migration,SuefTileProductiveInvestmentEstimate? Investment,SuefTileGrowthEstimate? Growth)
{
    // Compare only within the same opportunity family and horizon.
    // Unknown does not become zero. If all scores are unknown, retain
    // the first stable authorized nomination for the native review.
    internal static bool Prefer(FoundationEconomicOpportunityScore? next,FoundationEconomicOpportunityScore? current)
        =>next is not null&&(current is null||next.IncrementalMoneyNumerator>current.IncrementalMoneyNumerator);
}
