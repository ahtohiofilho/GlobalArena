using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

internal sealed record SuefTileInvestmentAutomationRequest(SuefProvincialInvestmentPolicy Policy,
    IReadOnlyList<ulong> Sizes,ulong HorizonMicro,BigInteger MarginScaled,int MaxCandidateChecks,
    bool PlanningInputsChanged=false);

internal sealed record SuefTileInvestmentAutomationReceipt(SuefFirstEconomicPublication Publication,
    SuefTerritorialAutomationStatus Status,SuefTerritorialAutomationTrigger Triggers,
    PhysicalTacticalTileId? AssessedTile,int EvaluatedCandidates,SuefProductiveFundingOrder? Submitted,
    PhysicalWorkerId? Builder,int RemainingTiles);

internal sealed record SuefTileInvestmentSite(FoundationProductiveTarget Target,PhysicalWorkerId Builder,
    StrategicCellId Province,ulong[] Sizes);

internal sealed record SuefTileInvestmentSchedule(SuefTileAutomationSweep Sweep,SuefProvincialInvestmentPolicy Policy,
    IReadOnlyList<ulong> Sizes,ulong HorizonMicro,BigInteger MarginScaled,ulong AffordableSize,ulong Cycle);

internal static class SuefTileInvestmentAutomation
{
    // Common comparator stores money times micro-turns. Margin is money,
    // not an additional economic coefficient or a rate of return target.
    internal static SuefTileProductiveInvestmentEstimate? Select(
        IEnumerable<SuefTileProductiveInvestmentEstimate> estimates,BigInteger marginScaled,ulong horizonMicro)
    {
        if(marginScaled.Sign<0||horizonMicro==0UL)throw new ArgumentException("Invalid investment selection inputs.");
        return estimates.Where(e=>e.Improving&&e.Score!.IncrementalMoneyNumerator>
                marginScaled*FoundationEconomicOpportunityComparison.MicroTurnsPerTurn)
            .OrderByDescending(e=>e.Score!.IncrementalMoneyNumerator)
            .ThenBy(e=>e.Draft.Productive.Single().MoneyMicro).ThenBy(e=>e.Builder.Value).FirstOrDefault();
    }
}
