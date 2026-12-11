using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

namespace GlobalArena.Simulation.Foundation;

/// <summary>Explicit opt-in for the restricted mixed temporal journal.
/// The same signed world and the same settlement policy must be used in
/// both derivation and independent replay. No new freight coefficients.</summary>
public sealed record FoundationMixedTemporalSettlementConfiguration(
    WorldGenerationResult World, FoundationGameplayEconomicConfiguration Gameplay)
{
    // Explicit research opt-in. No quote activation or balance defaults.
    public bool RetainLogisticsCargoHistory { get; init; }
    public FoundationLogisticsCongestionResearchPolicy? CongestionResearch { get; init; }
}

internal sealed record FoundationMixedTemporalFinancialResult(
    FoundationPhysicalEconomicAccountingProposal Accounting,
    FoundationSettledSellerCargo SellerCargo,
    IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationPhysicalTradeEdgeLoad>> ParticipantCrossings,
    IReadOnlyDictionary<CivilizationId, IReadOnlyList<FoundationMixedTradeGeometrySegment>> ParticipantGeometry,
    FoundationSettledLogisticsCargo LogisticsCargo,
    CivilizationLogisticsCongestionMemory? CongestionMemory);

internal static class FoundationMixedTemporalFinancialBridge
{
    // Shared pre-commit accounting, used by both the native temporal
    // bridge and the detached SUEF close. No treasury publication.
    internal static FoundationPhysicalEconomicAccountingProposal Reconcile(
        FoundationPhysicalCommodityMarketInputs market,FoundationRiverShadowArm arm,
        IEnumerable<CivilizationId> civilizations,ulong expectedProductionMicro)
    {
        var roster=civilizations.OrderBy(c=>c.Value).ToArray();
        if (roster.Length==0 || roster.Any(c=>!c.IsValid) || roster.Distinct().Count()!=roster.Length ||
            market.SupplyLots.Any(l=>!roster.Contains(l.Owner)) ||
            market.DemandByCivilization.Any(d=>!roster.Contains(d.Owner)) ||
            market.TotalActiveCapacityMicroPerTurn!=expectedProductionMicro)
            throw new InvalidOperationException("Mixed accounting requires complete civilization and production evidence.");
        var sales=arm.Sales;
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
            arm.SoldGoodsMicro != expectedProductionMicro ||
            result.GrossSalesScaled != arm.GrossScaled || result.PhysicalFreightScaled != arm.FreightScaled ||
            result.ExternalTollsScaled != arm.TollScaled || result.RevenueTaxScaled != arm.TaxScaled ||
            result.NetSellerReceiptsScaled != arm.NetScaled ||
            accounts.Aggregate(BigInteger.Zero, (sum, a) => sum + a.TollIncomeScaled) != arm.TollScaled ||
            accounts.Aggregate(BigInteger.Zero, (sum, a) => sum + a.SellerNetScaled + a.RevenueTaxScaled + a.TollIncomeScaled)
                != arm.TreasuryCreditScaled)
            throw new InvalidOperationException("Mixed financial bridge failed exact goods and cash reconciliation.");
        return result;
    }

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
        var arm = configuration.CongestionResearch?.MaritimeAutonomy is { } autonomy
            ? FoundationRiverShadowMarket.EvaluateAutonomyCandidate(freightSource, configuration.World,
                incidence, fine, configuration.Gameplay, market, autonomy.ReferenceAutonomyHalfEdges,
                autonomy.Law, configuration.CongestionResearch)
            : FoundationRiverShadowMarket.EvaluateMixedInputs(freightSource, configuration.World,
                incidence, fine, configuration.Gameplay, market, configuration.CongestionResearch);
        var sales = arm.Sales;
        var roster = beginning.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var result = Reconcile(market,arm,roster,calendar.TotalProductionMicro);
        var geometry = FoundationMixedTradeParticipantProjection.FromDeliveries(freightSource,
            configuration.World, incidence, fine, configuration.Gameplay, sales.Select(s =>
                new FoundationMixedTradeDelivery(s.Ordinal, s.Seller, s.Buyer, s.Source, s.Destination,
                    s.Commodity, s.GoodsMicro, s.Route) { AutonomyRoute = s.AutonomyRoute }),
            auditedOpeningGraphs: arm.AuditedOpeningGraphs,
            auditedAutonomyIndices: arm.AuditedAutonomyIndices);
        var sellerCargo = FoundationSettledSellerCargo.FromMixedAudits(ordinal, freightSource, incidence, arm.RouteAudits);
        // Existing city/connection and investment readers retain real
        // center-to-center crossings only. A river bank, junction or mouth
        // cannot manufacture a transverse physical crossing.
        var physical = freightSource.Transport.Edges.ToDictionary(e => e.Edge);
        var pairs = incidence.FineTopology.Edges.ToDictionary(e =>
            (Math.Min(e.IncidentCellIds[0].Value,e.IncidentCellIds[1].Value),
             Math.Max(e.IncidentCellIds[0].Value,e.IncidentCellIds[1].Value)));
        var crossings = geometry.ToDictionary(p => p.Key, p =>
            (IReadOnlyList<FoundationPhysicalTradeEdgeLoad>)Array.AsReadOnly(p.Value
                .Where(s => s.A.Kind == FoundationMixedTradeAnchorKind.TileCenter &&
                    s.B.Kind == FoundationMixedTradeAnchorKind.TileCenter)
                .Select(s =>
                {
                    var edge = pairs[(s.A.Ordinal,s.B.Ordinal)];
                    var id = new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters,edge.Id);
                    var actual = physical[id];
                    var kind = actual.OwnershipKind switch
                    {
                        PhysicalTransportOwnershipKind.NoInfrastructure => FoundationInfrastructureOwnershipKind.NoInfrastructure,
                        PhysicalTransportOwnershipKind.UnownedInfrastructure => FoundationInfrastructureOwnershipKind.UnownedInfrastructure,
                        PhysicalTransportOwnershipKind.Owned => FoundationInfrastructureOwnershipKind.Owned,
                        _ => throw new InvalidOperationException("Unknown mixed crossing ownership.")
                    };
                    return new FoundationPhysicalTradeEdgeLoad(id,
                        new PhysicalTacticalTileId(incidence.Refinement.FineParameters,edge.IncidentCellIds[0]),
                        new PhysicalTacticalTileId(incidence.Refinement.FineParameters,edge.IncidentCellIds[1]),
                        s.TotalCargoMicro,new(id,kind,actual.InfrastructureOwner),
                        s.ByCommodity.Select(c => new FoundationPhysicalEdgeCommodityLoad(c.Commodity,c.CargoMicro)).ToArray());
                }).OrderBy(e => e.Edge.FineStrategicEdgeId.Value).ToArray()));
        var logisticsCargo = new FoundationSettledLogisticsCargo(ordinal,
            freightSource.WorldBinding ?? throw new InvalidOperationException("Missing signed world."),
            policy.Cargo.CargoUnitCode, arm.AuditedResourceLoads ??
                throw new InvalidOperationException("Missing mixed resource audit."));
        var congestion = configuration.CongestionResearch is { } research
            ? FoundationSettledLogisticsCongestion.Next(beginning, logisticsCargo, research,
                arm.AuditedResourceProfiles ?? throw new InvalidOperationException("Missing audited resource profiles."),
                arm.AuditedGroundCapacities,arm.AuditedUniversalReferences,arm.AuditedUniversalLoads)
            : null;
        return new(result, sellerCargo, crossings, geometry, logisticsCargo, congestion);
    }
}
