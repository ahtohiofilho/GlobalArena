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
    public void R238E6C3EObserveWoodAndStoneAcrossSingletonGames(int seed) =>
        Observe(seed, false);

    [Theory]
    [InlineData(20261012)]
    [InlineData(20261013)]
    [InlineData(20261014)]
    [InlineData(20261015)]
    [InlineData(20261016)]
    [InlineData(20261017)]
    public void R238E6C3GCompareLocalMarginalAllocation(int seed) =>
        Observe(seed, true);

    [Fact]
    public void R238E6C3GLocalMarginalScoreUsesSameCurveAndOwnRevenue()
    {
        const ulong unit = 1_000_000UL;
        BigInteger Score(ulong total, ulong own, ulong added) =>
            FoundationLocalBaseCalendarPlanner.LocalMarginalGross(unit, total, own, added);
        Assert.Equal(new BigInteger(1_000_000_000_000UL), Score(0, 0, unit));
        Assert.True(Score(unit, unit, unit) < Score(0, 0, unit));
        Assert.True(Score(unit, 0, unit) > Score(unit, unit, unit));
        Assert.Equal(BigInteger.Zero, Score(unit, unit, 0));
        Assert.Equal(BigInteger.Zero, FoundationLocalBaseCalendarPlanner.LocalMarginalGross(0, unit, unit, unit));
        Assert.Throws<ArgumentException>(() => Score(0, unit, unit));
    }

    private static void Observe(int seed, bool marginal)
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
            maxProducerPasses: 64, useTemporalProgressiveDistribution: true, requireSafeProgressiveRoutes: true,
            useExperimentalLocalMarginalAllocation: marginal);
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
        var goodsByItem = new BigInteger[20];
        var grossByItem = new BigInteger[20];
        var inventoryProjector = new FoundationInventoryDemandProjector(world, incidence, fine, signature,
            FoundationInventoryDemandPolicy.CreateCandidate());
        for (ulong cycle = 1; cycle <= 29UL; cycle++)
        {
            if (!marginal) AuditEntryQuotes(seed, cycle, host.Snapshot, fine, agriculture, minerals, market, inventoryProjector);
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
            foreach (var item in items)
            {
                var total = Totals(item.Value);
                goodsByItem[(int)item.Value - 1] += total.Goods;
                grossByItem[(int)item.Value - 1] += total.Gross;
            }
            var wood = Totals(1U);
            var stone = Totals(2U);
            woodGoods += wood.Goods; stoneGoods += stone.Goods;
            woodDemand += wood.Demand; stoneDemand += stone.Demand;
            woodGross += wood.Gross; stoneGross += stone.Gross;
            woodNet += wood.Net; stoneNet += stone.Net; allGross += sale.GrossSalesScaled;
            string cycleTag = marginal ? "R238E6C3G_CYCLE" : "R238E6C3E_CYCLE";
            Console.WriteLine(FormattableString.Invariant($"{cycleTag} seed={seed} cycle={cycle} population={host.Snapshot.Workers.Workers.Count} wood_goods={wood.Goods} stone_goods={stone.Goods} wood_demand={wood.Demand} stone_demand={stone.Demand} wood_gross={wood.Gross} stone_gross={stone.Gross} wood_net={wood.Net} stone_net={stone.Net} replay=true"));
        }
        Assert.Equal(allGross, grossByItem.Aggregate(BigInteger.Zero, (sum, value) => sum + value));
        string itemTag = marginal ? "R238E6C3G_ITEM" : "R238E6C3F_ITEM";
        foreach (var item in items)
            Console.WriteLine(FormattableString.Invariant($"{itemTag} seed={seed} item={item.Value} goods={goodsByItem[(int)item.Value - 1]} gross={grossByItem[(int)item.Value - 1]}"));
        string sumTag = marginal ? "R238E6C3G_SUM" : "R238E6C3E_SUM";
        Console.WriteLine(FormattableString.Invariant($"{sumTag} seed={seed} cycles=29 wood_goods={woodGoods} stone_goods={stoneGoods} wood_demand={woodDemand} stone_demand={stoneDemand} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} all_gross={allGross} hash={host.StateHash.HexDigest}"));
    }

    // Read-only local counterfactual: first full-turn available-worker quote
    // per occupied owner/node, without reservations. Not a scheduler replay.
    private static void AuditEntryQuotes(int seed, ulong cycle, WorldState opening,
        FoundationFineFirstPhysicalGeography fine, FoundationAgriculturalProductionPolicy agriculture,
        FoundationMineralProductionPolicy minerals, FoundationAuthoritativeEconomicSettlementPolicy market,
        FoundationInventoryDemandProjector inventoryProjector)
    {
        var prices = (FoundationLocalBaseCalendarPlanner.ReadHistory(opening) ??
            Array.Empty<CivilizationObservedMarketPrice>()).ToDictionary(r => (r.Node, r.Commodity), r => r.PriceMicro);
        var residents = opening.Workers.Workers.Where(w => w.TacticalTileId.HasValue &&
            fine.SurfaceAt(w.TacticalTileId.Value) == FoundationFineSurfaceKind.Land)
            .ToLookup(w => w.TacticalTileId!.Value);
        var installed = inventoryProjector.Project(opening).ToLookup(r => (r.Node, r.Commodity));
        int nodes = 0, woodPotential = 0, stonePotential = 0, woodUnobserved = 0, stoneUnobserved = 0;
        int currentWood = 0, currentStone = 0, localWood = 0, localStone = 0, currentOther = 0, localOther = 0;
        foreach (var group in residents.SelectMany(node => node.GroupBy(w => w.Owner)))
        {
            var worker = group.OrderBy(w => w.Id.Value).First();
            var node = worker.TacticalTileId!.Value;
            nodes++;
            var choices = CropCatalog.All.Select(c =>
                (Role: PhysicalWorkerOccupation.Agriculture, Crop: (byte?)c.Id, Mineral: (FoundationMineralId?)null)).ToList();
            choices.Add((PhysicalWorkerOccupation.Forestry, null, null));
            choices.Add((PhysicalWorkerOccupation.Mining, null, null));
            foreach (var item in minerals.AvailableAt(node))
                if (minerals.ResolvePrimitive(node, item.Mineral).WholeTurnOutput > 0UL)
                    choices.Add((PhysicalWorkerOccupation.Mining, null, item.Mineral));
            var current = new List<FoundationLocalBaseCandidate>();
            var alternate = new List<FoundationLocalBaseCandidate>();
            foreach (var choice in choices)
            {
                var output = FoundationTemporalEconomicTurnProjector.ResolveOpeningOutput(opening, worker, node,
                    choice.Role, choice.Crop, agriculture, choice.Mineral, minerals);
                if (output.WholeTurnOutput == 0UL) continue;
                ulong? observed = prices.TryGetValue((node, output.Commodity), out var price) ? price : null;
                var profile = choice.Role switch
                {
                    PhysicalWorkerOccupation.Agriculture => FoundationPhysicalDemandProfile.AgricultureProduction,
                    PhysicalWorkerOccupation.Forestry => FoundationPhysicalDemandProfile.ForestryProduction,
                    _ => FoundationPhysicalDemandProfile.MiningProduction
                };
                ulong intensity = market.Demand.IntensityMicroPerWorker(profile, output.Commodity);
                ulong reference = observed.HasValue ? 0UL : FoundationLocalBaseRevenueRanker.EstimateUnobservedPrice(
                    intensity, worker.DemandMultiplierMicro, output.WholeTurnOutput);
                var row = new FoundationLocalBaseCandidate(choice.Role, choice.Crop, output.WholeTurnOutput, observed, reference)
                    { Mineral = choice.Mineral };
                current.Add(row);
                // Local opening census + active inventory, same sqrt curve.
                // Not actual turn demand: ignores movement/time and remote trade.
                ulong localDemand = residents[node].Aggregate(0UL, (sum, person) =>
                    checked(sum + (ulong)((UInt128)intensity * person.DemandMultiplierMicro / 1_000_000UL)));
                localDemand = installed[(node, output.Commodity)].Aggregate(localDemand,
                    (sum, entry) => checked(sum + entry.DemandMicro));
                ulong localReference = observed.HasValue ? 0UL : FoundationLocalBaseRevenueRanker.EstimateUnobservedPrice(
                    localDemand, 1_000_000U, output.WholeTurnOutput);
                alternate.Add(row with { ReferencePriceMicro = localReference });
                if (output.Commodity.Value == 1U)
                {
                    woodPotential++;
                    if (!observed.HasValue) woodUnobserved++;
                }
                if (output.Commodity.Value == 2U)
                {
                    stonePotential++;
                    if (!observed.HasValue) stoneUnobserved++;
                }
            }
            var empty = new Dictionary<(PhysicalWorkerOccupation, byte?, FoundationMineralId?), uint>();
            var original = FoundationLocalBaseRevenueRanker.SelectWithMinerals(current, empty);
            var hypothetical = FoundationLocalBaseRevenueRanker.SelectWithMinerals(alternate, empty);
            bool IsWood(FoundationLocalBaseCandidate? c) => c?.Occupation == PhysicalWorkerOccupation.Forestry;
            bool IsStone(FoundationLocalBaseCandidate? c) => c?.Occupation == PhysicalWorkerOccupation.Mining && c.Mineral is null;
            if (IsWood(original)) currentWood++;
            else if (IsStone(original)) currentStone++;
            else if (original is not null) currentOther++;
            if (IsWood(hypothetical)) localWood++;
            else if (IsStone(hypothetical)) localStone++;
            else if (hypothetical is not null) localOther++;
        }
        Console.WriteLine(FormattableString.Invariant($"R238E6C3F_ENTRY seed={seed} cycle={cycle} nodes={nodes} wood_potential={woodPotential} stone_potential={stonePotential} wood_unobserved={woodUnobserved} stone_unobserved={stoneUnobserved} current_wood={currentWood} current_stone={currentStone} current_other={currentOther} local_wood={localWood} local_stone={localStone} local_other={localOther}"));
    }
}
