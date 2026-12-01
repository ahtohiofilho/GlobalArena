using System.Numerics;
using GlobalArena.Foundation.Agriculture;
using GlobalArena.Kernel;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Tests;

/// <summary>QA-only autonomous economic-weight observation. No omniscient
/// per-owner data is added to any player-facing read model.</summary>
public sealed class FoundationResourceEconomicWeightTests
{
    [Theory]
    [InlineData(20261012)]
    [InlineData(20261013)]
    [InlineData(20261014)]
    [InlineData(20261015)]
    [InlineData(20261016)]
    [InlineData(20261017)]
    public void R238E6C3EObserveWoodAndStoneAcrossSingletonGames(int seed)
    {
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed((ulong)seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var owners = demo.Snapshot.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(
            FoundationIndependentCommodityDemand.CreatePrimitive(items),
            new FoundationCommodityCargoConversionPolicy("explicit-godot-economic-qa-only",
                items.Select(i => new FoundationCommodityCargoConversion(i, 1_000_000UL))),
            owners.Select(c => new FoundationPhysicalEconomicTaxRate(c, c == owners[0] ? 1_000U : 500U)),
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true);
        var configuration = new FoundationGameplayEconomicConfiguration(
            new FoundationNaturalTransportSeedingPolicy(
                new FoundationNaturalTransportCostBand(250_000UL, 1_000_000UL),
                new FoundationNaturalTransportCostBand(500_000UL, 500_000UL),
                new FoundationNaturalTransportCostBand(25_000UL, 100_000UL), 10_000UL),
            new FoundationMonetaryConstructionPolicy(2_000_000UL, 4_000_000UL, 6_000_000UL, 1_000_000UL),
            market, owners.Select(c => (c, 0UL)).ToArray());
        var crops = CropCatalog.All.ToDictionary(c => c.Id, c => new CommodityId((uint)c.Id + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(items[0], items[1], 1_000_000UL, 1_000_000UL));

        // The demo's nominal coarse homes are not a geographic spawn policy.
        // Admit each founder at the closest distinct cultivable land tile
        // (unweighted topology distance before opening, not in-game movement).
        // Do not rank by wood/stone productivity, market prices or ore.
        var cells = incidence.FineTopology.Cells.ToDictionary(c => c.Id);
        var occupied = new HashSet<StrategicCellId>();
        PhysicalTacticalTileId Node(StrategicCellId id) => new(incidence.Refinement.FineParameters, id);
        StrategicCellId Spawn(StrategicCellId origin)
        {
            var visited = new HashSet<StrategicCellId> { origin };
            var frontier = new[] { origin };
            while (frontier.Length > 0)
            {
                foreach (var id in frontier.OrderBy(id => id.Value))
                    if (!occupied.Contains(id) && fine.CanTraverseOnFoot((int)id.Value - 1) &&
                        fine.SurfaceAt(Node(id)) == FoundationFineSurfaceKind.Land &&
                        CropCatalog.All.Any(c => agriculture.Resolve(Node(id), c.Id).WholeTurnOutput > 0UL))
                    {
                        occupied.Add(id);
                        return id;
                    }
                frontier = frontier.SelectMany(id => cells[id].AdjacentCellIds)
                    .Distinct().OrderBy(id => id.Value).Where(id => visited.Add(id)).ToArray();
            }
            throw new InvalidOperationException("No distinct cultivable founder tile.");
        }
        var founders = demo.Snapshot.Workers.Workers.OrderBy(w => w.Owner.Value).Select(w =>
        {
            var id = Spawn(w.TacticalTileId!.Value.FineStrategicCellId);
            var node = Node(id);
            var region = incidence.TileIncidences[(int)id.Value - 1].IncidentCoarseCellIds[0];
            return w.WithTacticalAssignment(node, region, PhysicalWorkerActivity.Other, PhysicalWorkerOccupation.Unassigned);
        }).ToArray();
        demo.Session.AcceptSnapshot(demo.Snapshot.WithWorkers(new PhysicalWorkerRuntimeState(founders, true, true)));
        var bound = FoundationFineFirstEconomicCycleGate.OpenNewEconomy(
            demo.Snapshot, world, incidence, fine, signature, configuration);
        demo.Session.AcceptFineFirstOpening(bound, incidence, fine, signature);
        var opening = FoundationPersistedEdgeTravelTransitions.DeployEmpty(bound)
            .WithConstructions(new FoundationConstructionRuntimeState(Array.Empty<FoundationConstructionProject>()))
            .DeployInitialWorkerOrders().DeployInitialProductiveInfrastructure(FoundationTechnicalProductionCatalog.ProductiveReferences())
            .DeployInitialPurchasedDemography(1_000_000UL, 10UL);
        demo.Session.AcceptSnapshot(opening);
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, Array.Empty<CivilizationId>(),
            owners.ToDictionary(c => c, c => (IFoundationTacticalAiTurnPolicy)new FoundationPersistentAutonomousEconomicAiPolicy()),
            enableMonetaryInfrastructure: true, settlementPolicy: market, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true,
            enableExclusiveNodeLabor: true, minerals: minerals);
        Assert.True(host.InstalledInventoryDemandEnabled);
        Assert.All(host.Snapshot.Treasury.Accounts, a => Assert.Equal(BigInteger.Zero, a.CashScaled));
        Assert.All(owners, c => Assert.Single(host.Snapshot.Workers.Workers, w => w.Owner == c));

        BigInteger woodGoods = 0, stoneGoods = 0, woodDemand = 0, stoneDemand = 0;
        BigInteger woodGross = 0, stoneGross = 0, woodNet = 0, stoneNet = 0, allGross = 0;
        for (ulong cycle = 1; cycle <= 29UL; cycle++)
        {
            var receipt = Assert.IsType<FoundationTacticalCollectiveReceipt>(host.TryCloseTurn());
            Assert.True(receipt.ReplayMatched);
            Assert.Equal(receipt.Hash, host.StateHash);
            Assert.Equal(cycle, receipt.Turn.Value);
            var sale = Assert.IsType<FoundationTemporalSalesSettledEvent>(receipt.TemporalEconomicSettlement);
            var rows = sale.AuditedLocalEconomics!.Rows.Select(r => r.Commodity).ToArray();
            Assert.Equal(sale.ProducedGoodsMicro, rows.Aggregate(0UL, (sum, r) => checked(sum + r.ReceivedMicro)));
            Assert.Equal(sale.GrossSalesScaled, rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled));
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            (BigInteger Goods, BigInteger Demand, BigInteger Gross, BigInteger Net) Totals(uint id)
            {
                var selected = rows.Where(r => r.Commodity.Value == id).ToArray();
                return (selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ProducedMicro),
                    selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro),
                    selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled),
                    selected.Aggregate(BigInteger.Zero, (sum, r) => sum + r.SellerNetScaled));
            }
            var wood = Totals(1U);
            var stone = Totals(2U);
            woodGoods += wood.Goods; stoneGoods += stone.Goods;
            woodDemand += wood.Demand; stoneDemand += stone.Demand;
            woodGross += wood.Gross; stoneGross += stone.Gross;
            woodNet += wood.Net; stoneNet += stone.Net; allGross += sale.GrossSalesScaled;
            Console.WriteLine(FormattableString.Invariant($"R238E6C3E_CYCLE seed={seed} cycle={cycle} population={host.Snapshot.Workers.Workers.Count} wood_goods={wood.Goods} stone_goods={stone.Goods} wood_demand={wood.Demand} stone_demand={stone.Demand} wood_gross={wood.Gross} stone_gross={stone.Gross} wood_net={wood.Net} stone_net={stone.Net} replay=true"));
        }
        Console.WriteLine(FormattableString.Invariant($"R238E6C3E_SUM seed={seed} cycles=29 wood_goods={woodGoods} stone_goods={stoneGoods} wood_demand={woodDemand} stone_demand={stoneDemand} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} all_gross={allGross} hash={host.StateHash.HexDigest}"));
    }
}
