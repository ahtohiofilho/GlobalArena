using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Read-only maintenance accounting. A delivery above reference
/// need remains a real sale and receipt, but is not recurring maintenance.</summary>
internal sealed record FoundationRealizedMaintenanceReading(
    ulong DemandMicro, ulong ReceivedMicro, ulong MaintainedMicro,
    ulong UnmetMicro, ulong ExcessMicro, BigInteger BurdenScaled);

internal static class FoundationRealizedMaintenance
{
    internal static FoundationRealizedMaintenanceReading Evaluate(
        ulong demandMicro, ulong receivedMicro, ulong? localPriceMicro)
    {
        // No received goods => no charge; null is never converted to a price.
        // The shared local market may have a price even if this owner receives zero.
        if (receivedMicro > 0UL && !localPriceMicro.HasValue)
            throw new InvalidOperationException("A real receipt requires its settled local price.");
        if (receivedMicro > 0UL && demandMicro == 0UL)
            throw new InvalidOperationException("A receipt requires real buyer demand.");
        ulong maintained = Math.Min(demandMicro, receivedMicro);
        BigInteger burden = maintained == 0UL ? BigInteger.Zero :
            (BigInteger)maintained * localPriceMicro!.Value *
            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
        return new(demandMicro, receivedMicro, maintained,
            demandMicro - maintained, receivedMicro - maintained, burden);
    }

    // One read-only native close. No market solve, fallback quote, state
    // mutation, cash debit, or physical degradation. Quantities stay per good.
    internal static void Observe(WorldState staged, ulong cycle,
        FoundationSettledLocalEconomics local,
        FoundationPhysicalEconomicAccountingProposal accounting)
    {
        if (local.CycleOrdinal != cycle)
            throw new InvalidOperationException("Realized maintenance cycle mismatch.");
        var rows = local.Rows.Select(r => (r.Owner, r.Node, Item: r.Commodity.Commodity,
            Reading: Evaluate(r.Commodity.DemandMicro, r.Commodity.ReceivedMicro,
                r.Commodity.LocalPriceMicro))).ToArray();
        if (rows.Select(r => (r.Owner, r.Node, r.Item)).Distinct().Count() != rows.Length)
            throw new InvalidOperationException("Duplicate local maintenance row.");
        var receipts = accounting.Lines.GroupBy(l => (Owner: l.Buyer, Node: l.BuyerTile, Item: l.Commodity))
            .ToDictionary(g => g.Key, g => g.Aggregate(BigInteger.Zero, (s, l) => s + l.GoodsMicro));
        var represented = rows.Where(r => r.Reading.ReceivedMicro != 0UL).ToArray();
        if (receipts.Count != represented.Length || represented.Any(r =>
            !receipts.TryGetValue((r.Owner, r.Node, r.Item), out var quantity) ||
            quantity != r.Reading.ReceivedMicro))
            throw new InvalidOperationException("Maintenance receipts differ from settled deliveries.");

        foreach (var owner in staged.Civilizations.Civilizations)
        {
            var account = accounting.Accounts.Single(a => a.Civilization == owner);
            var credit = account.SellerNetScaled + account.RevenueTaxScaled + account.TollIncomeScaled;
            var cash = staged.Treasury.Get(owner).CashScaled;
            var own = rows.Where(r => r.Owner == owner).ToArray();
            BigInteger burden = own.Aggregate(BigInteger.Zero, (s, r) => s + r.Reading.BurdenScaled);
            BigInteger result = credit - burden;
            BigInteger balance = cash + result;
            BigInteger remaining = BigInteger.Max(BigInteger.Zero, balance);
            BigInteger uncovered = BigInteger.Max(BigInteger.Zero, -balance);
            if (remaining - uncovered != balance)
                throw new InvalidOperationException("Realized maintenance cash identity mismatch.");
            foreach (var r in own.Where(r => r.Reading.DemandMicro > 0UL))
            {
                var m = r.Reading;
                if (m.DemandMicro != m.MaintainedMicro + m.UnmetMicro ||
                    m.ReceivedMicro != m.MaintainedMicro + m.ExcessMicro)
                    throw new InvalidOperationException("Maintenance quantity conservation failed.");
                Console.WriteLine($"GA_NEXT_R240D1_ITEM cycle={cycle} owner={owner.Value} node={r.Node.FineStrategicCellId.Value} commodity={r.Item.Value} demand={m.DemandMicro} received={m.ReceivedMicro} maintained={m.MaintainedMicro} unmet={m.UnmetMicro} excess={m.ExcessMicro} burden_scaled={m.BurdenScaled}");
            }
            Console.WriteLine($"GA_NEXT_R240D1_SHADOW cycle={cycle} owner={owner.Value} credit_scaled={credit} burden_scaled={burden} result_scaled={result} cash_before_credit_scaled={cash} remaining_scaled={remaining} uncovered_scaled={uncovered} exact=true");
        }
    }
}
