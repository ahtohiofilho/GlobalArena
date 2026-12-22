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
    int RemainingSpecializations,int RemainingMigrations,int RemainingInvestments,bool GrowthPending);

internal sealed record SuefTileDiscoverySchedule(SuefTileDiscoveryRequest Request,SuefTerritorialProvinceScope Scope,
    ulong Cycle,SuefTileAutomationSweep Conversions,SuefTileMigrationSweep Migrations,SuefTileAutomationSweep Investments,
    bool GrowthPending,int LastFamily)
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
