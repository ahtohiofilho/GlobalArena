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

    // Compare equal total per-worker coefficient baskets. 1,440 is a
    // common multiple of 240 (primitive) and 288 (balanced).
    // All choices are synthetic; no profile or canonical price is changed.
    internal static void EvaluateComposition(
        WorldState opening, PhysicalTacticalIncidenceMap incidence,
        FoundationTemporalEconomicTurnInputs calendar,
        FoundationAuthoritativeEconomicSettlementPolicy policy,
        FoundationFineFirstPhysicalGeography? fine, WorldState freightWorld,
        FoundationOperationalFreightShadowPolicy? operationalPolicy,
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed, ulong cycle)
    {
        if (cycle is not (1UL or 3UL or 12UL or 29UL or 99UL)) return;
        foreach (ulong total in new[] { 599_040UL, 299_520UL, 149_760UL })
        foreach (bool primitive in new[] { true, false })
        {
            ulong unit = total / (primitive ? 240UL : 288UL);
            ulong Intensity(CommodityId item) => item.Value switch
            {
                1U or 2U => unit * (primitive ? 24UL : 48UL),
                >= 3U and <= 8U => unit * 30UL,
                >= 9U and <= 20U => unit,
                _ => throw new InvalidOperationException("Composition screen needs twenty commodities.")
            };
            var catalog = policy.Demand.Commodities;
            if (catalog.Aggregate(0UL, (sum, item) => sum + Intensity(item)) != total)
                throw new InvalidOperationException("Composition basket total mismatch.");
            var candidate = new FoundationActivityCommodityDemandPolicy(catalog,
                Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile =>
                    catalog.Select(item => new FoundationActivityCommodityDemandCoefficient(profile, item, Intensity(item)))));
            var presence = FoundationPhysicalPresenceDemographicProjector.Project(
                opening, calendar.Slices, candidate, calendar.EffectiveOccupations);
            if (presence.BaselineIdentity != calendar.Presence.BaselineIdentity ||
                !presence.Buckets.SequenceEqual(calendar.Presence.Buckets))
                throw new InvalidOperationException("Composition screen changed physical presence.");
            var hypothetical = new FoundationTemporalEconomicTurnInputs(
                presence, calendar.Slices.ToArray(), calendar.Production.ToArray(), calendar.EffectiveOccupations);
            var result = FoundationTemporalFinancialReconciler.Evaluate(
                opening, incidence, hypothetical, policy, fine, freightWorld, operationalPolicy, installed);
            var prices = FoundationSettledLocalPriceSnapshot.FromAccounting(cycle, result.Accounting.Lines);
            foreach (var owner in opening.Civilizations.Civilizations)
            {
                var account = result.Accounting.Accounts.Single(a => a.Civilization == owner);
                BigInteger credit = account.SellerNetScaled + account.RevenueTaxScaled + account.TollIncomeScaled;
                BigInteger observed = BigInteger.Zero, missingGoods = BigInteger.Zero;
                int missingRows = 0;
                foreach (var row in presence.Demand.Concat(installed).Where(r => r.Owner == owner && r.DemandMicro > 0UL))
                {
                    var price = prices.ObservedPrice(row.Node, row.Commodity);
                    if (price.HasValue)
                        observed += (BigInteger)row.DemandMicro * price.Value *
                            FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                    else { missingRows++; missingGoods += row.DemandMicro; }
                }
                BigInteger partial = credit - observed;
                BigInteger reference = missingGoods *
                    FoundationSettledLocalPriceSnapshot.InitialReferencePriceMicro *
                    FoundationPhysicalEconomicAccountingProposal.BasisPoints;
                // Maximum nonnegative quantity-weighted average missing price
                // consistent with a nonnegative result. Not a price estimate.
                // Negative partial has no feasible nonnegative missing price.
                string breakEven = partial.Sign < 0 ? "none" : missingGoods.IsZero ? "not_needed" :
                    (partial / (missingGoods * FoundationPhysicalEconomicAccountingProposal.BasisPoints)).ToString();
                Console.WriteLine($"GA_NEXT_R240B1_COMPOSITION cycle={cycle} owner={owner.Value} basket={(primitive ? "primitive" : "balanced")} total_micro={total} credit_scaled={credit} observed_burden_scaled={observed} unpriced_goods_micro={missingGoods} missing_rows={missingRows} partial_result_scaled={partial} reference_result_scaled={partial - reference} break_even_missing_price_micro={breakEven} world_freight_scaled={result.Accounting.PhysicalFreightScaled}");
            }
        }
    }

}
