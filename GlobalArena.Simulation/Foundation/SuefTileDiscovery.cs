using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed class SuefTileShortlistBudgetExceededException(string message):InvalidOperationException(message);

internal sealed record SuefTileDiscoveryRequest(CivilizationId Owner,int Turns,BigInteger MinimumCashScaled,
    SuefTileFinalistObjective Objective,BigInteger MarginScaled,SuefTileShortlistLimits Limits,
    bool EnableSpecialization,bool EnableMigration,bool EnableGrowth,
    IReadOnlyList<StrategicCellId>? EnabledProvinces,SuefProvincialInvestmentPolicy? InvestmentPolicy,
    IReadOnlyList<ulong> InvestmentSizes,bool PlanningInputsChanged=false);

internal sealed record SuefTileDiscoveryReceipt(SuefTileFinalistExecutionReceipt Decision,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,SuefTileShortlist? Shortlist,
    IReadOnlyList<SuefTileSpecializationNomination> Specializations,IReadOnlyList<SuefFounderStep> Migrations,
    IReadOnlyList<SuefTileInvestmentNomination> Investments,bool GrowthNominated,
    int RemainingSpecializations,int RemainingMigrations,int RemainingInvestments,bool GrowthPending,
    int NextFamilyLimit,int LastFamily);

// A scheduling bound derived solely from a refused work batch, not
// an economic coefficient. No partial ranking and no repeated solve
// in the same opening. An explicit policy/limit change resets capacity.
internal sealed record SuefTileDiscoveryCapacity(int FamilyLimit)
{
    internal static SuefTileDiscoveryCapacity Full {get;}=new(4);
    internal SuefTileDiscoveryCapacity AfterRefusal(int attemptedFamilies)
    {
        if(attemptedFamilies<1||attemptedFamilies>FamilyLimit)
            throw new ArgumentOutOfRangeException(nameof(attemptedFamilies));
        return new(Math.Max(1,attemptedFamilies-1));
    }
}

internal sealed record SuefTileDiscoverySchedule(SuefTileDiscoveryRequest Request,SuefTerritorialProvinceScope Scope,
    ulong Cycle,SuefTileAutomationSweep Conversions,SuefTileMigrationSweep Migrations,SuefTileAutomationSweep Investments,
    bool GrowthPending,int LastFamily,SuefTileDiscoveryCapacity Capacity)
{
    internal bool Matches(SuefTileDiscoveryRequest request,SuefTerritorialProvinceScope scope)
    {
        var a=Request.InvestmentPolicy;var b=request.InvestmentPolicy;
        bool samePolicy=a is null?b is null:b is not null&&a.Owner==b.Owner&&
            a.MaxMoneyMicro==b.MaxMoneyMicro&&a.MinimumCashReserveMoneyMicro==b.MinimumCashReserveMoneyMicro&&
            a.Provinces.SequenceEqual(b.Provinces);
        return Scope.Matches(scope)&&samePolicy&&Request.InvestmentSizes.SequenceEqual(request.InvestmentSizes)&&
            Request.Turns==request.Turns&&Request.MinimumCashScaled==request.MinimumCashScaled&&
            Request.Objective==request.Objective&&Request.MarginScaled==request.MarginScaled&&Request.Limits==request.Limits&&
            Request.EnableSpecialization==request.EnableSpecialization&&Request.EnableMigration==request.EnableMigration&&
            Request.EnableGrowth==request.EnableGrowth;
    }
}

internal sealed record SuefCollectiveTileDiscoveryRequest(IReadOnlyList<SuefTileDiscoveryRequest> Owners,
    SuefTileShortlistLimits Limits);
internal sealed record SuefCollectiveTileDiscoveryOwnerReading(CivilizationId Owner,SuefTerritorialAutomationStatus Status);
internal sealed record SuefCollectiveTileDiscoveryReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,CivilizationId? AssessedOwner,SuefTileDiscoveryReceipt? Review,
    IReadOnlyList<SuefCollectiveTileDiscoveryOwnerReading> Owners);
