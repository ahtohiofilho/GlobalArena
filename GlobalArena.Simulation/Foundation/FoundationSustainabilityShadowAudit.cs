using System.Numerics;
using GlobalArena.Runtime;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// Synthetic CI evidence only. Values demand against the same already
/// reconciled market close. No additional market solve, event, debit,
/// fallback price publication, or canonical state mutation.
/// </summary>
internal static class FoundationSustainabilityShadowAudit
{
    internal static void Observe(
        WorldState staged,
        ulong cycle,
        IReadOnlyList<FoundationPhysicalPresenceDemand> workerDemand,
        IReadOnlyList<FoundationPhysicalPresenceDemand> installedDemand,
        FoundationSettledLocalPriceSnapshot prices,
        FoundationPhysicalEconomicAccountingProposal accounting)
    {
        if (prices.CycleOrdinal != cycle)
            throw new InvalidOperationException("Shadow valuation cycle mismatch.");

        foreach (var owner in staged.Civilizations.Civilizations)
        {
            var account = accounting.Accounts.Single(a => a.Civilization == owner);
            BigInteger credit = account.SellerNetScaled + account.RevenueTaxScaled + account.TollIncomeScaled;
            BigInteger available = staged.Treasury.Get(owner).CashScaled;
            BigInteger observed = BigInteger.Zero;
            BigInteger missingAtReference = BigInteger.Zero;
            int observedRows = 0, missingRows = 0;

            foreach (var group in workerDemand.Where(r => r.Owner == owner)
                .Select(r => (Row: r, Source: "workers"))
                .Concat(installedDemand.Where(r => r.Owner == owner)
                    .Select(r => (Row: r, Source: "capital")))
                .GroupBy(r => (r.Source, r.Row.Commodity))
                .OrderBy(g => g.Key.Source, StringComparer.Ordinal)
                .ThenBy(g => g.Key.Commodity.Value))
            {
                BigInteger knownGoods = BigInteger.Zero, missingGoods = BigInteger.Zero;
                BigInteger knownCost = BigInteger.Zero;
                foreach (var entry in group)
                {
                    var row = entry.Row;
                    if (row.DemandMicro == 0UL) continue;
                    var price = prices.ObservedPrice(row.Node, row.Commodity);
                    if (price.HasValue)
                    {
                        observedRows++;
                        knownGoods += row.DemandMicro;
                        knownCost += (BigInteger)row.DemandMicro * price.Value *
                            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                    }
                    else
                    {
                        missingRows++;
                        missingGoods += row.DemandMicro;
                    }
                }
                BigInteger referenceCost = missingGoods *
                    FoundationSettledLocalPriceSnapshot.InitialReferencePriceMicro *
                    FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                observed += knownCost;
                missingAtReference += referenceCost;
                Console.WriteLine($"GA_NEXT_R240A_ITEM cycle={cycle} owner={owner.Value} source={group.Key.Source} commodity={group.Key.Commodity.Value} priced_demand_micro={knownGoods} unpriced_demand_micro={missingGoods} observed_burden_scaled={knownCost} missing_at_reference_scaled={referenceCost}");
            }

            BigInteger partial = credit - observed;
            BigInteger scenario = partial - missingAtReference;
            Console.WriteLine($"GA_NEXT_R240A_SHADOW cycle={cycle} owner={owner.Value} cash_before_credit_scaled={available} sales_gross_scaled={account.SalesGrossScaled} existing_credit_scaled={credit} observed_burden_scaled={observed} observed_rows={observedRows} missing_rows={missingRows} partial_result_scaled={partial} missing_at_reference_scaled={missingAtReference} reference_result_scaled={scenario} observed_uncovered_lower_bound_scaled={BigInteger.Max(BigInteger.Zero, -available - partial)} reference_uncovered_scaled={BigInteger.Max(BigInteger.Zero, -available - scenario)}");
        }
    }
}
