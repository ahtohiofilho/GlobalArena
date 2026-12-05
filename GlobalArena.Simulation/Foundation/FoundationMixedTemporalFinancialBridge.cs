using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit opt-in for the restricted mixed temporal journal.
/// The same signed world and the same settlement policy must be used in
/// both derivation and independent replay. No new freight coefficients.</summary>
public sealed record FoundationMixedTemporalSettlementConfiguration(
    WorldGenerationResult World, FoundationGameplayEconomicConfiguration Gameplay);

internal sealed record FoundationMixedTemporalFinancialResult(
    FoundationPhysicalEconomicAccountingProposal Accounting,
    FoundationSettledSellerCargo SellerCargo,
    IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>> ParticipantGeometry);

internal static class FoundationMixedTemporalFinancialBridge
{
    internal static FoundationMixedTemporalFinancialResult Evaluate(WorldState beginning,
        WorldState freightSource, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography fine, FoundationTemporalEconomicTurnInputs calendar,
        FoundationAuthoritativeEconomicSettlementPolicy policy, FoundationMixedTemporalSettlementConfiguration configuration,
        IReadOnlyList<FoundationPhysicalPresenceDemand> installed, ulong ordinal)
    {
        if (!ReferenceEquals(policy, configuration.Gameplay.Settlement) ||
            beginning.WorldBinding != freightSource.WorldBinding)
            throw new InvalidOperationException("Mixed journal requires its exact signed freight and settlement policy.");
        var market = FoundationTemporalNativeMarketInputs.FromTemporal(beginning, calendar, policy.Demand, installed);
        var arm = FoundationRiverShadowMarket.EvaluateMixedInputs(freightSource, configuration.World,
            incidence, fine, configuration.Gameplay, market);
        var sales = arm.Sales;
        var roster = beginning.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var lines = sales.Select(s => new FoundationPhysicalEconomicAccountingLine(s.Ordinal,
            s.Seller, s.Buyer, s.Source, s.Destination, s.Commodity, s.GoodsMicro, s.PriceMicro,
            s.GrossScaled, s.FreightScaled, s.TollScaled, s.TaxScaled, s.NetScaled)).ToArray();
        var tolls = arm.RouteAudits.SelectMany(a => a.OwnerTolls).ToLookup(t => t.Owner);
        if (tolls.Any(t => !roster.Contains(t.Key)))
            throw new InvalidOperationException("Mixed toll requires a real civilization.");
        var accounts = roster.Select(c =>
        {
            var own = lines.Where(l => l.Seller == c).ToArray();
            BigInteger Sum(Func<FoundationPhysicalEconomicAccountingLine, BigInteger> value) =>
                own.Aggregate(BigInteger.Zero, (sum, l) => sum + value(l));
            return new FoundationPhysicalEconomicAccountTotal(c, Sum(l => l.GrossScaled),
                Sum(l => l.PhysicalFreightScaled), Sum(l => l.ExternalTollsScaled),
                tolls[c].Aggregate(BigInteger.Zero, (sum, t) => sum + t.IncomeScaled),
                Sum(l => l.SellerTaxScaled), Sum(l => l.SellerNetScaled));
        }).ToArray();
        var result = new FoundationPhysicalEconomicAccountingProposal(lines, accounts);
        var supplied = market.SupplyLots.ToDictionary(l => (l.Owner, l.Tile, l.Occupation, l.Commodity),
            l => l.CapacityMicroPerTurn);
        var sold = sales.GroupBy(s => (s.Seller, s.Source, s.Occupation, s.Commodity))
            .ToDictionary(g => g.Key, g => g.Aggregate(0UL, (sum, s) => checked(sum + s.GoodsMicro)));
        if (supplied.Count != sold.Count || supplied.Any(p => sold.GetValueOrDefault(p.Key) != p.Value) ||
            arm.SoldGoodsMicro != calendar.TotalProductionMicro ||
            result.GrossSalesScaled != arm.GrossScaled || result.PhysicalFreightScaled != arm.FreightScaled ||
            result.ExternalTollsScaled != arm.TollScaled || result.RevenueTaxScaled != arm.TaxScaled ||
            result.NetSellerReceiptsScaled != arm.NetScaled ||
            accounts.Aggregate(BigInteger.Zero, (sum, a) => sum + a.TollIncomeScaled) != arm.TollScaled ||
            accounts.Aggregate(BigInteger.Zero, (sum, a) => sum + a.SellerNetScaled + a.RevenueTaxScaled + a.TollIncomeScaled)
                != arm.TreasuryCreditScaled)
            throw new InvalidOperationException("Mixed financial bridge failed exact goods and cash reconciliation.");
        var geometry = FoundationMixedTradeParticipantProjection.FromDeliveries(freightSource,
            configuration.World, incidence, fine, configuration.Gameplay, sales.Select(s =>
                new FoundationMixedTradeDelivery(s.Ordinal, s.Seller, s.Buyer, s.Source, s.Destination,
                    s.Commodity, s.GoodsMicro, s.Route)));
        var sellerCargo = FoundationSettledSellerCargo.FromMixedAudits(ordinal, freightSource, incidence, arm.RouteAudits);
        return new(result, sellerCargo, geometry);
    }
}
