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

    [Theory]
    [InlineData(20261012, false, 0UL)]
    [InlineData(20261012, true, 0UL)]
    [InlineData(20261017, false, 0UL)]
    [InlineData(20261017, true, 0UL)]
    [InlineData(20261012, false, 10_000_000_000UL)]
    [InlineData(20261012, true, 10_000_000_000UL)]
    [InlineData(20261017, false, 10_000_000_000UL)]
    [InlineData(20261017, true, 10_000_000_000UL)]
    public void R238E6D4MaturityThroughHost(int seed, bool evolving, ulong endowedCapital) =>
        Observe(seed, true, hostAudit: true, evolving: evolving, endowedCapital: endowedCapital);

    internal static void Observe(int seed, bool marginal, bool longHorizon = false,
        bool hostAudit = false, bool evolving = false, ulong endowedCapital = 0UL,
        int primitiveScreen = -1, bool independentValidation = false)
    {
        if (independentValidation && (!longHorizon || primitiveScreen is not (0 or 3) ||
            seed is < 20261018 or > 20261021))
            throw new ArgumentException("Independent validation admits only the four predeclared unseen seeds and A/D.");
        if (primitiveScreen is < -1 or > 6 ||
            (primitiveScreen >= 0 && (!hostAudit || !marginal || !evolving || endowedCapital != 0UL ||
                (longHorizon && !independentValidation && primitiveScreen is not (3 or 5)))))
            throw new ArgumentException("Primitive screen requires the ordinary singleton maturity host and a declared long-validation profile.");
        bool screen = primitiveScreen >= 0;
        ulong basicDemandFactor = screen && (primitiveScreen & 1) != 0 ? 2UL : 1UL;
        ulong basicOutputFactor = screen && (primitiveScreen & 2) != 0 ? 2UL : 1UL;
        // Profiles 0..3 are immutable historical controls. The second
        // screen varies demand and the stone reference independently.
        ulong basicDemandPercent = primitiveScreen switch
        {
            4 => 200UL, 5 or 6 => 250UL, _ => basicDemandFactor * 100UL
        };
        ulong woodOutputPercent = primitiveScreen >= 4 ? 200UL : basicOutputFactor * 100UL;
        ulong stoneOutputPercent = primitiveScreen switch
        {
            4 or 6 => 300UL, 5 => 200UL, _ => basicOutputFactor * 100UL
        };
        string screenTag = independentValidation ? "R238E6E4" :
            screen && longHorizon ? "R238E6E3" : primitiveScreen >= 4 ? "R238E6E2" : "R238E6E1";
        var demo = FoundationConcentratedWorkforceScenario.CreatePreview(
            new WorldGenerationRequest(new WorldSeed((ulong)seed), WorldGenerationVersion.Initial,
                new GoldbergParameters(3, 0)), workersPerCivilization: 1);
        var world = demo.Session.GeneratedWorld;
        var incidence = demo.Incidence;
        var fine = FoundationFineFirstPhysicalGeography.Generate(world, incidence);
        var signature = FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(world, incidence, fine);
        var owners = demo.Snapshot.Civilizations.Civilizations.OrderBy(c => c.Value).ToArray();
        var items = Enumerable.Range(1, 20).Select(i => new CommodityId((uint)i)).ToArray();
        var basalPolicy = primitiveScreen == 3
            ? FoundationIndependentCommodityDemand.CreateBalancedCandidate(items)
            : basicDemandPercent == 100UL
            ? FoundationIndependentCommodityDemand.CreatePrimitive(items)
            : new FoundationActivityCommodityDemandPolicy(items,
                Enum.GetValues<FoundationPhysicalDemandProfile>().SelectMany(profile => items.Select(item =>
                    new FoundationActivityCommodityDemandCoefficient(profile, item,
                        checked(FoundationIndependentCommodityDemand.PrimitiveIntensityMicro(item) *
                            (item.Value <= 2U ? basicDemandPercent : 100UL) / 100UL)))));
        var market = new FoundationAuthoritativeEconomicSettlementPolicy(
            basalPolicy,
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
            market, owners.Select(c => (c, endowedCapital)).ToArray());
        var crops = CropCatalog.All.ToDictionary(c => c.Id, c => new CommodityId((uint)c.Id + 2U));
        var agriculture = new FoundationAgriculturalProductionPolicy(fine, incidence, crops, 2_000_000UL,
            new FoundationBasicResourceProductionPolicy(items[0], items[1],
                primitiveScreen == 3 ? FoundationIndependentCommodityDemand.BalancedBasicReferenceOutputMicro :
                    checked(1_000_000UL * woodOutputPercent / 100UL),
                primitiveScreen == 3 ? FoundationIndependentCommodityDemand.BalancedBasicReferenceOutputMicro :
                    checked(1_000_000UL * stoneOutputPercent / 100UL)));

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
        if (endowedCapital > 0UL)
        {
            // Synthetic, fully funded opening for QA only. No unspent
            // initial cash, occupation orders, or scripted AI investment.
            foreach (var founder in founders)
            {
                var target = new FoundationProductiveTarget(founder.TacticalTileId!.Value,
                    FoundationProductiveActivity.Agriculture);
                opening = opening.FundProductiveConstruction(founder.Owner, target, endowedCapital, 1UL);
                var id = Assert.Single(opening.ProductiveInfrastructure.Projects, p => !p.IsActivated).Id;
                opening = opening.RecordProductiveConstructionWork(id, 1UL).ActivateCompletedProductiveConstruction(id);
            }
        }
        demo.Session.AcceptSnapshot(opening);
        var selectedInventory = evolving ? FoundationInventoryDemandPolicy.CreateMaturingCandidate() :
            FoundationInventoryDemandPolicy.CreateCandidate();
        var minerals = new FoundationMineralProductionPolicy(world, incidence, fine, opening.WorldBinding!, 1_000_000UL);
        var host = new FoundationTacticalHumanAiTurnHost(demo.Session, incidence, Array.Empty<CivilizationId>(),
            owners.ToDictionary(c => c, c => (IFoundationTacticalAiTurnPolicy)new FoundationPersistentAutonomousEconomicAiPolicy()),
            enableMonetaryInfrastructure: true, settlementPolicy: market, fineGeography: fine, fineSignature: signature,
            physicalTravelPolicy: new FoundationGroundEdgeTravelTimePolicy(1_400_000UL),
            constructionMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
            enableExperimentalLocalEconomy: true, enableDefaultAutomaticBase: true,
            enableExclusiveNodeLabor: true, minerals: minerals,
            inventoryDemandPolicy: evolving ? selectedInventory : null);
        Assert.True(host.InstalledInventoryDemandEnabled);
        Assert.All(host.Snapshot.Treasury.Accounts, a => Assert.Equal(BigInteger.Zero, a.CashScaled));
        Assert.All(owners, c => Assert.Single(host.Snapshot.Workers.Workers, w => w.Owner == c));

        BigInteger woodGoods = 0, stoneGoods = 0, woodDemand = 0, stoneDemand = 0;
        BigInteger woodGross = 0, stoneGross = 0, woodNet = 0, stoneNet = 0, allGross = 0;
        var goodsByItem = new BigInteger[20];
        var grossByItem = new BigInteger[20];
        var inventoryProjector = new FoundationInventoryDemandProjector(world, incidence, fine, signature,
            selectedInventory);
        var fixedProjector = new FoundationInventoryDemandProjector(world, incidence, fine, signature,
            FoundationInventoryDemandPolicy.CreateCandidate());
        var evolvingProjector = new FoundationInventoryDemandProjector(world, incidence, fine, signature,
            FoundationInventoryDemandPolicy.CreateMaturingCandidate());
        ulong horizon = hostAudit && endowedCapital > 0UL ? 12UL : longHorizon ? 99UL : 29UL;
        string? screenPrefixHash = null;
        var mode = marginal ? "marginal" : "control";
        var installedByItem = new BigInteger[20];
        var basalByItem = new BigInteger[20];
        for (ulong cycle = 1; cycle <= horizon; cycle++)
        {
            if (!marginal && !longHorizon) AuditEntryQuotes(seed, cycle, host.Snapshot, fine, agriculture, minerals, market, inventoryProjector);
            var before = host.Snapshot;
            var inventory = longHorizon || hostAudit ? inventoryProjector.Project(before) : Array.Empty<FoundationPhysicalPresenceDemand>();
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
            if (longHorizon && marginal && !screen)
            {
                // Same-opening counterfactual, distinct from a comparison
                // of realized trajectories after their first divergence.
                var fixedRows = fixedProjector.Project(before);
                var evolvingRows = evolvingProjector.Project(before);
                bool differs = !fixedRows.SequenceEqual(evolvingRows);
                var maxProductive = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
                    .GroupBy(p => (p.Target, p.Investor)).Select(g =>
                        g.Aggregate(0UL, (sum, p) => checked(sum + p.FundedMoneyMicro))).DefaultIfEmpty(0UL).Max();
                var maxLogistics = before.Transport.Edges.Select(e =>
                    e.CommittedInvestmentMoneyMicro.GetValueOrDefault()).DefaultIfEmpty(0UL).Max();
                if (maxProductive <= 50_000_000UL && maxLogistics <= 100_000_000UL)
                    Assert.False(differs);
                var foodGoods = items.Skip(2).Take(6).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Goods);
                var food = sale.FoodIntake!;
                Assert.NotNull(food);
                Assert.Equal(foodGoods, food.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro));
                var perWorker = food.GroupBy(r => r.Worker).ToArray();
                Assert.Equal(before.Workers.Workers.Count, perWorker.Length);
                var foodGross = items.Skip(2).Take(6).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Gross);
                var mineralGross = items.Skip(8).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Gross);
                var mineralGoods = items.Skip(8).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Goods);
                var productive = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
                    .Aggregate(BigInteger.Zero, (sum, p) => sum + p.FundedMoneyMicro);
                var logistics = before.Transport.Edges.Aggregate(BigInteger.Zero, (sum, e) => sum + e.CommittedInvestmentMoneyMicro.GetValueOrDefault());
                var installed = inventory.Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                string profile = evolving ? "evolving" : "fixed";
                Console.WriteLine(FormattableString.Invariant($"R238E6D6_TRACE seed={seed} profile={profile} cycle={cycle} differs={(differs ? 1 : 0)} population={before.Workers.Workers.Count} productive={productive} logistics={logistics} max_productive={maxProductive} max_logistics={maxLogistics} installed={installed} wood_goods={wood.Goods} stone_goods={stone.Goods} food_goods={foodGoods} mineral_goods={mineralGoods} wood_gross={wood.Gross} stone_gross={stone.Gross} food_gross={foodGross} mineral_gross={mineralGross} zero_food={perWorker.Count(g => g.All(r => r.ConsumedMicro == 0UL))} gross={sale.GrossSalesScaled} hash={host.StateHash.HexDigest} replay=true"));
            }
            if (hostAudit)
            {
                var timeline = Assert.IsType<FoundationPersistentWorkerTurnEvent>(receipt.PersistentTimeline);
                var schedule = timeline.Slices.Select(s => new FoundationWorkerTemporalNodeSlice(
                    s.Worker, s.Node, s.DurationMicro,
                    s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U,
                    s.Activity, s.Occupation)).ToArray();
                var basal = FoundationPhysicalPresenceDemographicProjector.Project(before, schedule, market.Demand);
                var expected = basal.Demand.Concat(inventory).GroupBy(r => (r.Owner, r.Node, r.Commodity))
                    .ToDictionary(g => g.Key, g => g.Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro));
                var actual = sale.AuditedLocalEconomics!.Rows.ToDictionary(r =>
                    (r.Owner, r.Node, r.Commodity.Commodity), r => (BigInteger)r.Commodity.DemandMicro);
                foreach (var row in actual) Assert.Equal(expected.GetValueOrDefault(row.Key), row.Value);
                foreach (var row in expected) Assert.Equal(row.Value, actual.GetValueOrDefault(row.Key));
                if (screen)
                {
                    var basalTotals = basal.Demand.ToLookup(r => r.Commodity);
                    var inventoryTotals = inventory.ToLookup(r => r.Commodity);
                    foreach (var item in items)
                    {
                        basalByItem[(int)item.Value - 1] += basalTotals[item].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                        installedByItem[(int)item.Value - 1] += inventoryTotals[item].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                    }
                    if (cycle == 1UL)
                    {
                        Assert.Empty(inventory);
                        Assert.All(before.Treasury.Accounts, a => Assert.Equal(BigInteger.Zero, a.CashScaled));
                    }
                    var screenFoodGoods = items.Skip(2).Take(6).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Goods);
                    var screenMineralGoods = items.Skip(8).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Goods);
                    var foodGross = items.Skip(2).Take(6).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Gross);
                    var mineralGross = items.Skip(8).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Gross);
                    var screenFood = sale.FoodIntake!;
                    Assert.NotNull(screenFood);
                    Assert.Equal(screenFoodGoods, screenFood.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro));
                    var screenPerWorker = screenFood.GroupBy(r => r.Worker).ToArray();
                    Assert.Equal(before.Workers.Workers.Count, screenPerWorker.Length);
                    var productive = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
                        .Aggregate(BigInteger.Zero, (sum, p) => sum + p.FundedMoneyMicro);
                    var screenLogistics = before.Transport.Edges.Aggregate(BigInteger.Zero, (sum, e) => sum + e.CommittedInvestmentMoneyMicro.GetValueOrDefault());
                    if (cycle == 29UL)
                        screenPrefixHash = host.StateHash.HexDigest;
                    if (longHorizon)
                    {
                        var screenMaxProductive = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
                            .GroupBy(p => (p.Target, p.Investor)).Select(g =>
                                g.Aggregate(0UL, (sum, p) => checked(sum + p.FundedMoneyMicro))).DefaultIfEmpty(0UL).Max();
                        var screenMaxLogistics = before.Transport.Edges.Select(e =>
                            e.CommittedInvestmentMoneyMicro.GetValueOrDefault()).DefaultIfEmpty(0UL).Max();
                        bool screenDiffers = !fixedProjector.Project(before).SequenceEqual(evolvingProjector.Project(before));
                        if (screenMaxProductive <= 50_000_000UL && screenMaxLogistics <= 100_000_000UL)
                            Assert.False(screenDiffers);
                        Console.WriteLine(FormattableString.Invariant($"{screenTag}_MATURITY seed={seed} profile={primitiveScreen} cycle={cycle} max_productive={screenMaxProductive} max_logistics={screenMaxLogistics} differs={(screenDiffers ? 1 : 0)}"));
                    }
                    Console.WriteLine(FormattableString.Invariant($"{screenTag}_CYCLE seed={seed} profile={primitiveScreen} cycle={cycle} population={before.Workers.Workers.Count} after_population={host.Snapshot.Workers.Workers.Count} productive={productive} logistics={screenLogistics} wood_goods={wood.Goods} stone_goods={stone.Goods} food_goods={screenFoodGoods} mineral_goods={screenMineralGoods} wood_gross={wood.Gross} stone_gross={stone.Gross} food_gross={foodGross} mineral_gross={mineralGross} wood_net={wood.Net} stone_net={stone.Net} zero_food={screenPerWorker.Count(g => g.All(r => r.ConsumedMicro == 0UL))} gross={sale.GrossSalesScaled} hash={host.StateHash.HexDigest} replay=true"));
                    continue;
                }
                if (longHorizon)
                {
                    var basalTotals = basal.Demand.ToLookup(r => r.Commodity);
                    var inventoryTotals = inventory.ToLookup(r => r.Commodity);
                    foreach (var item in items)
                    {
                        basalByItem[(int)item.Value - 1] += basalTotals[item].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                        installedByItem[(int)item.Value - 1] += inventoryTotals[item].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                    }
                    continue;
                }
                var fixedRows = fixedProjector.Project(before);
                var evolvingRows = evolvingProjector.Project(before);
                bool differs = !fixedRows.SequenceEqual(evolvingRows);
                if (cycle == 1UL)
                {
                    Assert.Equal(endowedCapital > 0UL, differs);
                    if (endowedCapital == 0UL) Assert.Empty(inventory);
                }
                var foodGoods = items.Skip(2).Take(6).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Goods);
                var food = sale.FoodIntake!;
                Assert.NotNull(food);
                Assert.Equal(foodGoods, food.Aggregate(BigInteger.Zero, (sum, r) => sum + r.ConsumedMicro));
                var perWorker = food.GroupBy(r => r.Worker).ToArray();
                Assert.Equal(before.Workers.Workers.Count, perWorker.Length);
                var mineralGoods = items.Skip(8).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Goods);
                var installed = inventory.Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                var active = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
                    .Aggregate(BigInteger.Zero, (sum, p) => sum + p.FundedMoneyMicro);
                var logistics = before.Transport.Edges.Aggregate(BigInteger.Zero, (sum, e) => sum + e.CommittedInvestmentMoneyMicro.GetValueOrDefault());
                string profile = evolving ? "evolving" : "fixed";
                Console.WriteLine(FormattableString.Invariant($"R238E6D4_HOST seed={seed} profile={profile} endowment={endowedCapital} cycle={cycle} population={before.Workers.Workers.Count} productive={active} logistics={logistics} differs={(differs ? 1 : 0)} installed={installed} wood_goods={wood.Goods} stone_goods={stone.Goods} food_goods={foodGoods} mineral_goods={mineralGoods} zero_food={perWorker.Count(g => g.All(r => r.ConsumedMicro == 0UL))} gross={sale.GrossSalesScaled} hash={host.StateHash.HexDigest} replay=true"));
                continue;
            }
            if (longHorizon)
            {
                // Reconstruct actual basal worker-time independently, not
                // population multiplied by a nominal full-turn intensity.
                var timeline = Assert.IsType<FoundationPersistentWorkerTurnEvent>(receipt.PersistentTimeline);
                var schedule = timeline.Slices.Select(s => new FoundationWorkerTemporalNodeSlice(
                    s.Worker, s.Node, s.DurationMicro,
                    s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U,
                    s.Activity, s.Occupation)).ToArray();
                var basal = FoundationPhysicalPresenceDemographicProjector.Project(before, schedule, market.Demand);
                var basalTotals = basal.Demand.ToLookup(r => r.Commodity);
                var inventoryTotals = inventory.ToLookup(r => r.Commodity);
                foreach (var item in items)
                {
                    var b = basalTotals[item].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                    var d = inventoryTotals[item].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                    Assert.Equal(b + d, Totals(item.Value).Demand);
                    basalByItem[(int)item.Value - 1] += b;
                    installedByItem[(int)item.Value - 1] += d;
                }
                BigInteger woodInstalled = inventoryTotals[items[0]].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                BigInteger stoneInstalled = inventoryTotals[items[1]].Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                BigInteger allInstalled = inventory.Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                var active = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated).ToArray();
                BigInteger productive = active.Aggregate(BigInteger.Zero, (sum, p) => sum + p.FundedMoneyMicro);
                BigInteger logistics = before.Transport.Edges.Aggregate(BigInteger.Zero, (sum, e) => sum + e.CommittedInvestmentMoneyMicro.GetValueOrDefault());
                if (cycle == 1UL)
                {
                    Assert.Equal(BigInteger.Zero, productive);
                    Assert.Equal(BigInteger.Zero, logistics);
                    Assert.Empty(inventory);
                }
                BigInteger foodGross = items.Skip(2).Take(6).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Gross);
                BigInteger mineralGross = items.Skip(8).Aggregate(BigInteger.Zero, (sum, item) => sum + Totals(item.Value).Gross);
                Console.WriteLine(FormattableString.Invariant($"R238E6C3H_CYCLE seed={seed} mode={mode} cycle={cycle} population={before.Workers.Workers.Count} productive={productive} logistics={logistics} wood_basal={wood.Demand - woodInstalled} stone_basal={stone.Demand - stoneInstalled} wood_installed={woodInstalled} stone_installed={stoneInstalled} all_installed={allInstalled} wood_goods={wood.Goods} stone_goods={stone.Goods} wood_gross={wood.Gross} stone_gross={stone.Gross} food_gross={foodGross} mineral_gross={mineralGross} all_gross={sale.GrossSalesScaled} replay=true"));
                if (cycle == 99UL)
                {
                    AuditInstalledSources(seed, mode, before, incidence, fine, inventory);
                    if (marginal)
                        AuditRoadMix(seed, cycle, before, world, incidence, fine, signature, market, agriculture, minerals);
                }
                if (cycle == 29UL)
                {
                    string expected = (seed, marginal) switch
                    {
                        (20261012, false) => "9BB168C8D2FB1E9618DCF777DB8013ED6633C31C91CEF38F72A3076532325599",
                        (20261012, true) => "5D14F6700E085B2C967A7BB1593A95414686807D7EADC16EA15B614F09445587",
                        (20261013, false) => "2E7E69DBDE738C817E93C47424780F75CD951355C6D832410664B4E0DEAF5D26",
                        (20261013, true) => "CE1A075FAA3DE94858F325DAEA22940FBF10464A048D832302B887A6432DCC27",
                        (20261014, false) => "1235DFBFB8D8A88FBE3D39736B9D359E1E4432750FC1BF590F01F6E2C42DEE50",
                        (20261014, true) => "49637FB26D9A433C74540864E66776D08D8802B5D488CB6C8F0DE8EDFFBA2CD3",
                        (20261015, false) => "0309D37AD6DADE469AACFD680EE3FE5A326F931E432A8ABC3CE20CBEEF4A845A",
                        (20261015, true) => "BEE8B9DAFAF6203C666C46E87F9F2D80DE94126316A1CC6ED5FEA31C17D33614",
                        (20261016, false) => "B9A519136E95802BD0FCC963B4B22563D749332B3AA2572D990B92619083F043",
                        (20261016, true) => "69C293A66417DEC75EB93885F3561D46A5E48A150D622A5D3AC8789C9C433E5C",
                        (20261017, false) => "D4644BAD387437BADB5B8958BEC1AC8387A2A73BC58DC63523AA98C7BC340B45",
                        (20261017, true) => "67295A787909578AED79772E83DFC8B6F89D2CEAF5F864FA93D1D6D522FF0B60",
                        _ => throw new InvalidOperationException("Missing historical short-run witness.")
                    };
                    Assert.Equal(expected, host.StateHash.HexDigest);
                    Console.WriteLine(FormattableString.Invariant($"R238E6C3H_PREFIX seed={seed} mode={mode} hash={host.StateHash.HexDigest}"));
                }
                continue;
            }
            string cycleTag = marginal ? "R238E6C3G_CYCLE" : "R238E6C3E_CYCLE";
            Console.WriteLine(FormattableString.Invariant($"{cycleTag} seed={seed} cycle={cycle} population={host.Snapshot.Workers.Workers.Count} wood_goods={wood.Goods} stone_goods={stone.Goods} wood_demand={wood.Demand} stone_demand={stone.Demand} wood_gross={wood.Gross} stone_gross={stone.Gross} wood_net={wood.Net} stone_net={stone.Net} replay=true"));
        }
        Assert.Equal(allGross, grossByItem.Aggregate(BigInteger.Zero, (sum, value) => sum + value));
        if (hostAudit)
        {
            if (screen)
            {
                foreach (var item in items)
                    Console.WriteLine(FormattableString.Invariant($"{screenTag}_ITEM seed={seed} profile={primitiveScreen} item={item.Value} goods={goodsByItem[(int)item.Value - 1]} basal={basalByItem[(int)item.Value - 1]} installed={installedByItem[(int)item.Value - 1]} gross={grossByItem[(int)item.Value - 1]}"));
                if (primitiveScreen == 0 && !independentValidation)
                {
                    string expected = seed switch
                    {
                        20261012 => "5D14F6700E085B2C967A7BB1593A95414686807D7EADC16EA15B614F09445587",
                        20261013 => "CE1A075FAA3DE94858F325DAEA22940FBF10464A048D832302B887A6432DCC27",
                        20261014 => "49637FB26D9A433C74540864E66776D08D8802B5D488CB6C8F0DE8EDFFBA2CD3",
                        20261015 => "BEE8B9DAFAF6203C666C46E87F9F2D80DE94126316A1CC6ED5FEA31C17D33614",
                        20261016 => "69C293A66417DEC75EB93885F3561D46A5E48A150D622A5D3AC8789C9C433E5C",
                        20261017 => "67295A787909578AED79772E83DFC8B6F89D2CEAF5F864FA93D1D6D522FF0B60",
                        _ => throw new InvalidOperationException("Missing fixed historical control.")
                    };
                    Assert.Equal(expected, host.StateHash.HexDigest);
                }
                if (primitiveScreen == 3 && !independentValidation)
                {
                    string expectedCombined = seed switch
                    {
                        20261012 => "504B3C7DB76E555ED594B9E1902A461F5171B97350019F656263E528218461B6",
                        20261013 => "B1841C77EE1D03E8F8419425810752108115445908B24926808B8BCD6F2A95B2",
                        20261014 => "DEC938E84903578ACC8B38B6D0FC23A05D7A5D65989A4BC45FA1F7B091DC0915",
                        20261015 => "924C12637BF9E59BD8165C9EF4E6C1A9D9F893F929576F09CA2D38E2EA75AA49",
                        20261016 => "30A09E26C2B8ABA61B7B216B0BFC94A08B5D6C858A2F1DD091B1FC7B3C87DD26",
                        20261017 => "8A276F9D781151F937253E6CAC63BCAA97E3B3B34A9F8ED144E99B78294FD656",
                        _ => throw new InvalidOperationException("Missing historical combined control.")
                    };
                    Assert.Equal(expectedCombined, screenPrefixHash);
                }
                if (primitiveScreen == 5)
                {
                    string expectedRefined = seed switch
                    {
                        20261012 => "8CEB263E26FC242D177AF70A2D2ECFC243BC385DDCCA783906EF5EE8A55CA6CD",
                        20261013 => "9A34E4F2FDF5A4162A89F07ACE1A03D7A5B98FE122E1A2FAC014AE8700DF5C3D",
                        20261014 => "256F59C7C00167E8C0265524B04877555CF3CAEAE86ABCBC5BDC80B7B3408716",
                        20261015 => "18F70945A6137CA4FE9D30E7C0AE4DA678C3F7E29691CC395EBB0869855F8ACE",
                        20261016 => "23E86A931849E9199C1B5AFAA5592430C33361CA025A9563FBE0D54371FB3AA2",
                        20261017 => "527ED8D661A3C242F9F1F3A1B7D3DE6F914A1FF552EC17EEED91B6199DA1A7CF",
                        _ => throw new InvalidOperationException("Missing historical refined control.")
                    };
                    Assert.Equal(expectedRefined, screenPrefixHash);
                }
                if (longHorizon)
                {
                    Console.WriteLine(FormattableString.Invariant($"{screenTag}_PREFIX seed={seed} profile={primitiveScreen} hash={screenPrefixHash}"));
                    Console.WriteLine(FormattableString.Invariant($"{screenTag}_SUM seed={seed} profile={primitiveScreen} cycles={horizon} demand_pct={basicDemandPercent} wood_output_pct={woodOutputPercent} stone_output_pct={stoneOutputPercent} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} gross={allGross} hash={host.StateHash.HexDigest}"));
                    return;
                }
                if (primitiveScreen <= 3)
                    Console.WriteLine(FormattableString.Invariant($"R238E6E1_SUM seed={seed} profile={primitiveScreen} cycles={horizon} demand_factor={basicDemandFactor} output_factor={basicOutputFactor} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} gross={allGross} hash={host.StateHash.HexDigest}"));
                else
                    Console.WriteLine(FormattableString.Invariant($"R238E6E2_SUM seed={seed} profile={primitiveScreen} cycles={horizon} demand_pct={basicDemandPercent} wood_output_pct={woodOutputPercent} stone_output_pct={stoneOutputPercent} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} gross={allGross} hash={host.StateHash.HexDigest}"));
            }
            if (longHorizon)
                foreach (var item in items)
                    Console.WriteLine(FormattableString.Invariant($"R238E6D6_ITEM seed={seed} item={item.Value} goods={goodsByItem[(int)item.Value - 1]} basal={basalByItem[(int)item.Value - 1]} installed={installedByItem[(int)item.Value - 1]} gross={grossByItem[(int)item.Value - 1]}"));
            return;
        }
        if (longHorizon)
        {
            foreach (var item in items)
                Console.WriteLine(FormattableString.Invariant($"R238E6C3H_ITEM seed={seed} mode={mode} item={item.Value} goods={goodsByItem[(int)item.Value - 1]} basal={basalByItem[(int)item.Value - 1]} installed={installedByItem[(int)item.Value - 1]} gross={grossByItem[(int)item.Value - 1]}"));
            Console.WriteLine(FormattableString.Invariant($"R238E6C3H_SUM seed={seed} mode={mode} cycles={horizon} wood_goods={woodGoods} stone_goods={stoneGoods} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} all_gross={allGross} hash={host.StateHash.HexDigest}"));
            return;
        }
        string itemTag = marginal ? "R238E6C3G_ITEM" : "R238E6C3F_ITEM";
        foreach (var item in items)
            Console.WriteLine(FormattableString.Invariant($"{itemTag} seed={seed} item={item.Value} goods={goodsByItem[(int)item.Value - 1]} gross={grossByItem[(int)item.Value - 1]}"));
        string sumTag = marginal ? "R238E6C3G_SUM" : "R238E6C3E_SUM";
        Console.WriteLine(FormattableString.Invariant($"{sumTag} seed={seed} cycles=29 wood_goods={woodGoods} stone_goods={stoneGoods} wood_demand={woodDemand} stone_demand={stoneDemand} wood_gross={woodGross} stone_gross={stoneGross} wood_net={woodNet} stone_net={stoneNet} all_gross={allGross} hash={host.StateHash.HexDigest}"));
    }


    // Independent attribution before the projector's final per-node rounding.
    // A numerator divided by 2,000,000 gives micro-goods. No artificial
    // per-source rounding allocation is assigned to the observed market.
    private static void AuditInstalledSources(int seed, string mode, WorldState opening,
        PhysicalTacticalIncidenceMap incidence, FoundationFineFirstPhysicalGeography fine,
        IReadOnlyList<FoundationPhysicalPresenceDemand> actual)
    {
        var policy = FoundationInventoryDemandPolicy.CreateCandidate();
        var capital = new Dictionary<FoundationInventoryDemandSource, BigInteger>();
        var totals = new Dictionary<(FoundationInventoryDemandSource Source, CommodityId Item), BigInteger>();
        var byMarket = new Dictionary<(CivilizationId Owner, PhysicalTacticalTileId Node, CommodityId Item), BigInteger>();
        void Add(CivilizationId owner, PhysicalTacticalTileId node,
            FoundationInventoryDemandSource source, ulong money, uint halves)
        {
            foreach (var row in policy.Coefficients.Where(r => r.Source == source))
            {
                var n = (BigInteger)money * row.MicroGoodsPerWholeCapital * halves;
                var sourceKey = (source, row.Commodity);
                var marketKey = (owner, node, row.Commodity);
                totals[sourceKey] = totals.GetValueOrDefault(sourceKey) + n;
                byMarket[marketKey] = byMarket.GetValueOrDefault(marketKey) + n;
            }
        }
        foreach (var project in opening.ProductiveInfrastructure.Projects.Where(p => p.IsActivated))
        {
            var source = FoundationInventoryDemandProjector.Source(project.Target);
            capital[source] = capital.GetValueOrDefault(source) + project.FundedMoneyMicro;
            Add(project.Investor, project.Target.Node, source, project.FundedMoneyMicro, 2U);
        }
        var edges = incidence.FineTopology.Edges.ToDictionary(e =>
            new PhysicalTacticalEdgeId(incidence.Refinement.FineParameters, e.Id));
        foreach (var edge in opening.Transport.Edges.Where(e => e.CommittedInvestmentMoneyMicro.GetValueOrDefault() > 0UL))
        {
            var physical = edges[edge.Edge];
            var a = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, physical.IncidentCellIds[0]);
            var b = new PhysicalTacticalTileId(incidence.Refinement.FineParameters, physical.IncidentCellIds[1]);
            var kind = fine.CrossingAtIndices((int)a.FineStrategicCellId.Value - 1, (int)b.FineStrategicCellId.Value - 1);
            var source = kind switch
            {
                FoundationFineTransportCrossingKind.Ground => FoundationInventoryDemandSource.GroundLogistics,
                FoundationFineTransportCrossingKind.Port => FoundationInventoryDemandSource.PortLogistics,
                _ => throw new InvalidOperationException("Unexpected installed crossing.")
            };
            var owner = edge.InfrastructureOwner ?? throw new InvalidOperationException("Missing infrastructure owner.");
            var money = edge.CommittedInvestmentMoneyMicro!.Value;
            capital[source] = capital.GetValueOrDefault(source) + money;
            if (source == FoundationInventoryDemandSource.GroundLogistics)
            {
                Add(owner, a, source, money, 1U);
                Add(owner, b, source, money, 1U);
            }
            else
                Add(owner, fine.SurfaceAt(a) == FoundationFineSurfaceKind.Land ? a : b, source, money, 2U);
        }
        var expected = byMarket.Where(p => p.Value >= 2_000_000UL)
            .ToDictionary(p => p.Key, p => checked((ulong)(p.Value / 2_000_000UL)));
        Assert.Equal(expected.Count, actual.Count);
        foreach (var row in actual)
            Assert.Equal(expected[(row.Owner, row.Node, row.Commodity)], row.DemandMicro);
        Assert.Equal(byMarket.Values.Aggregate(BigInteger.Zero, (sum, v) => sum + v),
            totals.Values.Aggregate(BigInteger.Zero, (sum, v) => sum + v));
        foreach (var source in Enum.GetValues<FoundationInventoryDemandSource>())
        {
            var wood = totals.GetValueOrDefault((source, new CommodityId(1U)));
            var stone = totals.GetValueOrDefault((source, new CommodityId(2U)));
            var all = totals.Where(p => p.Key.Source == source).Aggregate(BigInteger.Zero, (sum, p) => sum + p.Value);
            Console.WriteLine(FormattableString.Invariant($"R238E6C3I_SOURCE seed={seed} mode={mode} source={(uint)source} capital={capital.GetValueOrDefault(source)} wood_num={wood} stone_num={stone} all_num={all}"));
        }
    }

    // Same signed late opening, same work queues, no new AI actions.
    // Compare only the ground-logistics 50k/100k versus 75k/75k link mix.
    // No coefficient is selected or changed in the actual game.
    private static void AuditRoadMix(int seed, ulong cycle, WorldState opening,
        WorldGenerationResult world, PhysicalTacticalIncidenceMap incidence,
        FoundationFineFirstPhysicalGeography fine, FoundationFineFirstWorldgenIdentity signature,
        FoundationAuthoritativeEconomicSettlementPolicy market, FoundationAgriculturalProductionPolicy agriculture,
        FoundationMineralProductionPolicy minerals)
    {
        var candidate = FoundationInventoryDemandPolicy.CreateCandidate();
        var balanced = new FoundationInventoryDemandPolicy(candidate.Coefficients.Select(r =>
            r.Source == FoundationInventoryDemandSource.GroundLogistics && r.Commodity.Value is 1U or 2U
                ? r with { MicroGoodsPerWholeCapital = 75_000UL }
                : r));
        Assert.Equal(candidate.Coefficients.Aggregate(BigInteger.Zero, (sum, r) => sum + r.MicroGoodsPerWholeCapital),
            balanced.Coefficients.Aggregate(BigInteger.Zero, (sum, r) => sum + r.MicroGoodsPerWholeCapital));
        var hash = new CanonicalWorldStateHasher();
        var before = hash.Compute(opening);
        var context = new SimulationContext(new TurnNumber(cycle), new SimulationSeed(712UL));
        foreach (var scenario in new[] { (Name: "current", Policy: candidate), (Name: "equal", Policy: balanced) })
        {
            var projected = new FoundationInventoryDemandProjector(world, incidence, fine, signature, scenario.Policy).Project(opening);
            var phase = new FoundationTemporalCollectiveTurnPhase(world, incidence,
                new FoundationGroundEdgeTravelTimePolicy(1_400_000UL), market, fine, signature,
                persistentMoneyMicroPerWholeWork: 1_000_000UL, agriculture: agriculture,
                enableExperimentalAutomaticBase: true, enableLocalPriceAllocation: true,
                enableDefaultAutomaticBase: true, enableExclusiveNodeLabor: true, minerals: minerals,
                inventoryDemandPolicy: scenario.Policy);
            var result = phase.Resolve(new TurnResolutionInput(opening, Array.Empty<ISimulationCommand>(), context), opening);
            var sale = Assert.Single(result.Events.OfType<FoundationTemporalSalesSettledEvent>());
            Assert.Equal(hash.Compute(result.ResultingWorldState),
                hash.Compute(phase.ReplayPersistentJournal(opening, result.EventLog, context)));
            Assert.Equal(before, hash.Compute(opening));
            var rows = sale.AuditedLocalEconomics!.Rows.Select(r => r.Commodity).ToArray();
            Assert.Equal(sale.GrossSalesScaled, sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled);
            Assert.Equal(sale.GrossSalesScaled, rows.Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled));
            Assert.Equal(sale.ProducedGoodsMicro, rows.Aggregate(0UL, (sum, r) => checked(sum + r.ReceivedMicro)));
            var timeline = Assert.Single(result.Events.OfType<FoundationPersistentWorkerTurnEvent>());
            var schedule = timeline.Slices.Select(s => new FoundationWorkerTemporalNodeSlice(
                s.Worker, s.Node, s.DurationMicro, s.Activity == PhysicalWorkerActivity.Producing ? s.DurationMicro : 0U,
                s.Activity, s.Occupation)).ToArray();
            var basal = FoundationPhysicalPresenceDemographicProjector.Project(opening, schedule, market.Demand);
            foreach (var item in market.Demand.Commodities)
            {
                BigInteger demand = basal.Demand.Concat(projected).Where(r => r.Commodity == item)
                    .Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
                Assert.Equal(demand, rows.Where(r => r.Commodity == item).Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro));
            }
            BigInteger Installed(uint item) => projected.Where(r => r.Commodity.Value == item).Aggregate(BigInteger.Zero, (sum, r) => sum + r.DemandMicro);
            BigInteger Goods(uint item) => rows.Where(r => r.Commodity.Value == item).Aggregate(BigInteger.Zero, (sum, r) => sum + r.ProducedMicro);
            BigInteger Gross(uint item) => rows.Where(r => r.Commodity.Value == item).Aggregate(BigInteger.Zero, (sum, r) => sum + r.GrossSalesScaled);
            Console.WriteLine(FormattableString.Invariant($"R238E6C3I_ROAD seed={seed} mix={scenario.Name} wood_installed={Installed(1U)} stone_installed={Installed(2U)} wood_goods={Goods(1U)} stone_goods={Goods(2U)} wood_gross={Gross(1U)} stone_gross={Gross(2U)} all_gross={sale.GrossSalesScaled} replay=true"));
        }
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

// Separate CI matrix, deliberately not included in the short-run class filter.
public sealed class FoundationLongHorizonResourceTests
{
    [Fact]
    public void MaturitySeed20261012() =>
        FoundationResourceEconomicWeightTests.Observe(20261012, true, longHorizon: true, hostAudit: true, evolving: true);

    [Fact]
    public void MaturitySeed20261013() =>
        FoundationResourceEconomicWeightTests.Observe(20261013, true, longHorizon: true, hostAudit: true, evolving: true);

    [Fact]
    public void MaturitySeed20261014() =>
        FoundationResourceEconomicWeightTests.Observe(20261014, true, longHorizon: true, hostAudit: true, evolving: true);

    [Fact]
    public void MaturitySeed20261015() =>
        FoundationResourceEconomicWeightTests.Observe(20261015, true, longHorizon: true, hostAudit: true, evolving: true);

    [Fact]
    public void MaturitySeed20261016() =>
        FoundationResourceEconomicWeightTests.Observe(20261016, true, longHorizon: true, hostAudit: true, evolving: true);

    [Fact]
    public void MaturitySeed20261017() =>
        FoundationResourceEconomicWeightTests.Observe(20261017, true, longHorizon: true, hostAudit: true, evolving: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Seed20261012(bool marginal) => FoundationResourceEconomicWeightTests.Observe(20261012, marginal, longHorizon: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Seed20261013(bool marginal) => FoundationResourceEconomicWeightTests.Observe(20261013, marginal, longHorizon: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Seed20261014(bool marginal) => FoundationResourceEconomicWeightTests.Observe(20261014, marginal, longHorizon: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Seed20261015(bool marginal) => FoundationResourceEconomicWeightTests.Observe(20261015, marginal, longHorizon: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Seed20261016(bool marginal) => FoundationResourceEconomicWeightTests.Observe(20261016, marginal, longHorizon: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Seed20261017(bool marginal) => FoundationResourceEconomicWeightTests.Observe(20261017, marginal, longHorizon: true);
}

    
// Separate matrix, not included in the short-run resource-class filter.
public sealed class FoundationPrimitiveBalanceScreenTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Seed20261012(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261012, true, hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Seed20261013(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261013, true, hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Seed20261014(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261014, true, hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Seed20261015(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261015, true, hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Seed20261016(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261016, true, hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void Seed20261017(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261017, true, hostAudit: true, evolving: true, primitiveScreen: profile);

}

// Long validation uses the same certified short-run parameters and openings.
public sealed class FoundationPrimitiveBalanceLongTests
{
    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Seed20261012(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261012, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Seed20261013(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261013, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Seed20261014(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261014, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Seed20261015(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261015, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Seed20261016(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261016, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile);

    [Theory]
    [InlineData(3)]
    [InlineData(5)]
    public void Seed20261017(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261017, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile);

}

// No selection or replacement of seeds after observing economic outcomes.
public sealed class FoundationPrimitiveBalanceIndependentTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Seed20261018(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261018, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile, independentValidation: true);

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Seed20261019(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261019, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile, independentValidation: true);

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Seed20261020(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261020, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile, independentValidation: true);

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void Seed20261021(int profile) =>
        FoundationResourceEconomicWeightTests.Observe(20261021, true, longHorizon: true,
            hostAudit: true, evolving: true, primitiveScreen: profile, independentValidation: true);

}
