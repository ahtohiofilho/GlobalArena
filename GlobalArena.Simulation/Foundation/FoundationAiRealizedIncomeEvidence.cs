using System.Numerics;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

// Historical seller receipts are not buyer prices, gross revenue, profit
// after capital expenditure, or a forecast of the next marginal sale.
internal sealed record FoundationAiObservedItemIncome(
    CommodityId Commodity, ulong SoldMicro, BigInteger NetSalesScaled)
{
    // Conditional constant-unit-net estimate, rounded once in exact
    // treasury units. No observed sale means no evidence, even for zero
    // hypothetical output. A sold item with zero realized net is evidence.
    internal BigInteger? EstimateAtObservedUnitNet(ulong hypotheticalOutputMicro) =>
        SoldMicro == 0UL ? null : NetSalesScaled * hypotheticalOutputMicro / SoldMicro;
}

internal sealed record FoundationAiRealizedIncomeEvidence(
    CivilizationId Owner, PhysicalTacticalTileId Node, ulong Cycle,
    WorldStateHash Hash, ulong ProductiveTimeMicro,
    BigInteger NetSalesScaled, IReadOnlyList<FoundationAiObservedItemIncome> Items)
{
    // Average realized seller receipts per productive worker-turn at
    // the node, not a particular worker's marginal opportunity cost.
    internal BigInteger? ObservedNetPerProductiveTurnScaled =>
        ProductiveTimeMicro == 0UL ? null :
            NetSalesScaled * 1_000_000UL / ProductiveTimeMicro;

    internal static FoundationAiRealizedIncomeEvidence FromClose(
        FoundationViewerLocalEconomicClose local,
        IReadOnlyList<FoundationPersistentWorkerSlice> slices,
        IReadOnlySet<PhysicalWorkerId> ownWorkers)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(slices);
        ArgumentNullException.ThrowIfNull(ownWorkers);
        if (local.EconomicCycleOrdinal == 0UL ||
            local.Commodities.Select(c=>c.Commodity).Distinct().Count()!=local.Commodities.Count ||
            local.Commodities.Any(c=>c.SoldMicro!=c.ProducedMicro ||
                c.SellerNetScaled.Sign<0 || c.SellerNetScaled>c.GrossSalesScaled ||
                (c.SoldMicro==0UL && !c.SellerNetScaled.IsZero)))
            throw new InvalidOperationException("Invalid settled own-node sale evidence.");
        ulong time = slices.Where(s=>ownWorkers.Contains(s.Worker) &&
            s.Node==local.Node && s.Activity==PhysicalWorkerActivity.Producing)
            .Aggregate(0UL,(sum,s)=>checked(sum+s.DurationMicro));
        var items = local.Commodities.OrderBy(c=>c.Commodity.Value)
            .Select(c=>new FoundationAiObservedItemIncome(c.Commodity,c.SoldMicro,c.SellerNetScaled)).ToArray();
        if (time==0UL && items.Any(i=>i.SoldMicro>0UL))
            throw new InvalidOperationException("Own settled production lacks matching productive time.");
        return new(local.Viewer,local.Node,local.EconomicCycleOrdinal,local.CommittedWorldHash,time,
            items.Aggregate(BigInteger.Zero,(sum,i)=>sum+i.NetSalesScaled),Array.AsReadOnly(items));
    }
}
