using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>
/// Bounded synthetic sensitivity experiment only. Keep the real calendar,
/// production, installed demand and opening transport fixed; re-clear with
/// scaled aggregate worker demand, never commit the counterfactual.
/// </summary>
internal static class FoundationSustainabilityDemandScaleScreen
{
    internal static void Evaluate(
        WorldState opening, PhysicalTacticalIncidenceMap incidence,
        FoundationTemporalEconomicTurnInputs calendar,
        FoundationAuthoritativeEconomicSettlementPolicy policy,
        FoundationFineFirstPhysicalGeography? fine, WorldState freightWorld,
        FoundationOperationalFreightShadowPolicy? operationalPolicy,
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed,
        ulong cycle)
    {
        if (cycle is not (1UL or 3UL or 12UL or 29UL or 99UL)) return;
        foreach (ulong divisor in new[] { 2UL, 4UL, 8UL, 16UL })
        {
            // Scale only the aggregate worker rows. This is not a candidate
            // per-worker coefficient policy; rounding occurs at row level.
            var demand = calendar.Presence.Demand
                .Select(r => r with { DemandMicro = r.DemandMicro / divisor })
                .Where(r => r.DemandMicro > 0UL).ToArray();
            var presence = new FoundationPhysicalTemporalPresenceReport(
                calendar.Presence.BaselineIdentity, calendar.Presence.ScheduleDigest,
                calendar.Presence.Buckets.ToArray(), demand, calendar.Presence.WorkerTurnMicro);
            var hypothetical = new FoundationTemporalEconomicTurnInputs(
                presence, calendar.Slices.ToArray(), calendar.Production.ToArray(),
                calendar.EffectiveOccupations);
            // The native market consumes these projected demand rows and
            // the policy's unchanged commodity catalog.
            var result = FoundationTemporalFinancialReconciler.Evaluate(
                opening, incidence, hypothetical, policy, fine, freightWorld,
                operationalPolicy, installed);
            var prices = FoundationSettledLocalPriceSnapshot.FromAccounting(
                cycle, result.Accounting.Lines);
            foreach (var owner in opening.Civilizations.Civilizations)
            {
                var account = result.Accounting.Accounts.Single(a => a.Civilization == owner);
                BigInteger credit = account.SellerNetScaled + account.RevenueTaxScaled + account.TollIncomeScaled;
                BigInteger observed = BigInteger.Zero, missing = BigInteger.Zero, totalDemand = BigInteger.Zero;
                int unpriced = 0;
                foreach (var row in demand.Concat(installed).Where(r => r.Owner == owner))
                {
                    totalDemand += row.DemandMicro;
                    var price = prices.ObservedPrice(row.Node, row.Commodity);
                    if (price.HasValue)
                        observed += (BigInteger)row.DemandMicro * price.Value *
                            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                    else
                    {
                        unpriced++;
                        missing += (BigInteger)row.DemandMicro *
                            FoundationSettledLocalPriceSnapshot.InitialReferencePriceMicro *
                            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                    }
                }
                Console.WriteLine($"GA_NEXT_R240B_SCALE cycle={cycle} owner={owner.Value} divisor={divisor} demand_micro={totalDemand} credit_scaled={credit} observed_burden_scaled={observed} missing_rows={unpriced} missing_at_reference_scaled={missing} partial_result_scaled={credit - observed} reference_result_scaled={credit - observed - missing} world_freight_scaled={result.Accounting.PhysicalFreightScaled} world_production_micro={hypothetical.TotalProductionMicro}");
            }
        }
    }
}
