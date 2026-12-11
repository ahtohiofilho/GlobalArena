using System.Numerics;
using GlobalArena.Runtime;
using GlobalArena.World;

using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Tests;

/// <summary>Detached single-lot delivery evidence, not a committed sale.
/// Price is the existing floor square-root price at the shared physical
/// destination; cargo uses the supplied canonical conversion.</summary>
internal sealed record SuefTerrestrialMarketDelivery(
    PhysicalTacticalTileId Destination, CivilizationId Buyer, ulong GoodsMicro,
    ulong CargoMicro, ulong PriceMicro, ulong FreeFreightRateMicro,
    IReadOnlyList<PhysicalTacticalTileId> PhysicalRoute);

/// <summary>LAB-08A: feed explicitly witnessed known terrestrial paths
/// and capital-adjusted free rates into the existing marginal allocator.
/// No region ID is an economic endpoint, no new price or freight law,
/// no claim of minimum monetary route cost, temporal close or settlement.
/// One lot, one commodity, zero tolls, frozen inputs. Unknown/unprovided
/// paths are unavailable, not free. No cache or authoritative mutation.</summary>
internal static class SuefTerrestrialMarketBoundaryProbe
{
    private const ulong Unit = FoundationPhysicalMarginalMarketDistributor.Micro;
    private sealed record SuefBuyer(
        FoundationPhysicalCommodityDemandLine Demand, BigInteger BaseQuoteScaled,
        BigInteger CostScaled, ulong PreviousGoodsMicro, ulong CargoQuantum,
        ulong MaximumAdditionalGoodsMicro, ulong Rate,
        IReadOnlyList<PhysicalTacticalTileId> Route)
        : FoundationPhysicalMarginalMarketDistributor.IMarginalBuyer;

    internal static IReadOnlyList<SuefTerrestrialMarketDelivery> AllocateWitnessedLot(
        SuefPhysicalInfrastructureCandidate footprint,
        SuefMovementExplorationCandidate scout,
        PhysicalTransportInfrastructureRuntimeState inventory,
        FoundationPhysicalSupplyLot lot,
        IEnumerable<FoundationPhysicalCommodityDemandLine> demand,
        IReadOnlyDictionary<PhysicalTacticalTileId, IReadOnlyList<PhysicalTacticalTileId>> witnessedRoutes,
        FoundationCommodityCargoConversionPolicy cargo, uint sellerTaxBasisPoints)
    {
        ArgumentNullException.ThrowIfNull(footprint);
        ArgumentNullException.ThrowIfNull(scout);
        ArgumentNullException.ThrowIfNull(inventory);
        ArgumentNullException.ThrowIfNull(lot);
        ArgumentNullException.ThrowIfNull(demand);
        ArgumentNullException.ThrowIfNull(witnessedRoutes);
        ArgumentNullException.ThrowIfNull(cargo);
        if (!lot.Owner.IsValid || !lot.Commodity.IsValid || lot.WorkerCount <= 0 ||
            lot.CapacityMicroPerTurn == 0 || sellerTaxBasisPoints > 10_000 ||
            !inventory.IsInitialized || scout.PlanKnownAnchorConnector(lot.Tile, lot.Tile).Count != 1)
            throw new ArgumentException("A positive lot at a reached source and a valid frozen inventory are required.");
        var lines = demand.OrderBy(d => d.Tile.FineStrategicCellId.Value)
            .ThenBy(d => d.Owner.Value).ToArray();
        if (lines.Any(d => !d.Tile.IsValid || d.Tile.FineGoldbergParameters != lot.Tile.FineGoldbergParameters ||
            !d.Owner.IsValid || d.Commodity != lot.Commodity || d.WorkerCount < 0 || d.DemandMicro == 0) ||
            lines.Select(d => (d.Tile, d.Owner)).Distinct().Count() != lines.Length)
            throw new ArgumentException("Demand must be unique positive physical owner rows for this commodity.");
        var owners = lines.GroupBy(d => (d.Tile, d.Commodity)).ToDictionary(g => g.Key, g => g.ToArray());
        if (!owners.ContainsKey((lot.Tile, lot.Commodity)) ||
            witnessedRoutes.Keys.Any(t => t == lot.Tile || !owners.ContainsKey((t, lot.Commodity))))
            throw new ArgumentException("Require actual local demand and only remote demand witnesses.");
        var inventoryRows = inventory.Edges.ToDictionary(e => e.Edge);
        ulong cargoPerGood = cargo.CargoMicro(lot.Commodity, Unit);
        ulong quantum = Unit / FoundationPhysicalMarginalMarketDistributor.Gcd(Unit, cargoPerGood);
        var buyers = new List<SuefBuyer>();
        foreach (var group in owners.OrderBy(g => g.Key.Tile.FineStrategicCellId.Value))
        {
            var tile = group.Key.Tile;
            var rows = group.Value;
            ulong totalDemand = rows.Aggregate(0UL, (sum, d) => checked(sum + d.DemandMicro));
            ulong rate = 0UL;
            IReadOnlyList<PhysicalTacticalTileId> route;
            if (tile == lot.Tile)
                route = Array.AsReadOnly(new[] { lot.Tile });
            else
            {
                if (!witnessedRoutes.TryGetValue(tile, out var witness)) continue;
                if (witness is null || witness.Count < 2 || witness[0] != lot.Tile ||
                    witness[^1] != tile || witness.Distinct().Count() != witness.Count)
                    throw new ArgumentException("A remote witness must connect exact endpoints without loops.");
                route = Array.AsReadOnly(witness.ToArray());
                var observation = SuefPhysicalRouteFreightProbe.Observe(footprint, scout, route, inventory);
                if (observation.Crossings.Any(e => inventoryRows[e].ExternalTariffMicroPerWholeCargoUnit != 0UL))
                    throw new ArgumentException("Tariff-bearing crossings are outside LAB-08A scope.");
                rate = observation.FreeCostMicro;
            }
            BigInteger cost = new BigInteger(cargoPerGood) * rate;
            ulong cap = FoundationPhysicalMarginalMarketDistributor.SafeDestinationCapacity(
                totalDemand, cost, sellerTaxBasisPoints);
            if (cap < quantum) continue;
            buyers.Add(new(new(tile, rows[0].Owner, lot.Commodity, rows.Sum(d => d.WorkerCount), totalDemand),
                new BigInteger(FoundationPhysicalUniversalMarketPricing.UnitQuoteMicroPerWholeCommodityUnit) * Unit,
                cost, 0UL, quantum, cap, rate, route));
        }
        var quanta = FoundationPhysicalMarginalMarketDistributor.DistributeOneLot(buyers, lot.CapacityMicroPerTurn);
        var deliveries = new List<SuefTerrestrialMarketDelivery>();
        for (int i = 0; i < buyers.Count; i++)
        {
            var b = buyers[i];
            ulong goods = checked(quanta[i] * quantum);
            if (goods == 0) continue;
            ulong price = checked((ulong)FoundationPhysicalMarginalIntegratedUtility.IntegerSqrt(
                new BigInteger(b.Demand.DemandMicro) * Unit * Unit / goods));
            if (goods > b.MaximumAdditionalGoodsMicro ||
                new BigInteger(price) * Unit * (10_000U - sellerTaxBasisPoints) < b.CostScaled * 10_000U)
                throw new InvalidOperationException("Allocation exceeded the existing safe price boundary.");
            foreach (var share in FoundationPhysicalMarginalMarketDistributor.AttributeRealBuyers(
                owners, b.Demand.Tile, lot.Commodity, goods, quantum))
            {
                if (share.GoodsMicro == 0) continue;
                deliveries.Add(new(b.Demand.Tile, share.Owner, share.GoodsMicro,
                    cargo.CargoMicro(lot.Commodity, share.GoodsMicro), price, b.Rate, b.Route));
            }
        }
        if (deliveries.Aggregate(0UL, (sum, d) => checked(sum + d.GoodsMicro)) != lot.CapacityMicroPerTurn ||
            deliveries.Aggregate(0UL, (sum, d) => checked(sum + d.CargoMicro)) !=
                cargo.CargoMicro(lot.Commodity, lot.CapacityMicroPerTurn))
            throw new InvalidOperationException("Detached allocation lost or duplicated goods/cargo.");
        return Array.AsReadOnly(deliveries.ToArray());
    }
}
