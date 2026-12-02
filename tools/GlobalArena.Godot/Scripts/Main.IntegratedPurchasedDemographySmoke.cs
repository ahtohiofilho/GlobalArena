using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;

namespace GlobalArena.Godot;

public partial class Main
{
    private FoundationTacticalCollectiveReceipt? _integratedPurchasedReceipt;

    // QA-only omniscient acceptance instrumentation, never a player read model.
    // Use the actual opening and ordinary autonomous coordinator, no grants,
    // fabricated prices, repositioning, or additional market solve.
    private async Task ExerciseIntegratedPurchasedDemographySmoke()
    {
        try
        {
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var host = _tacticalHost ?? throw new InvalidOperationException("Missing integrated demographic host.");
            var ai = host.AiCivilizations.Single();
            var human = _humanCivilization;
            var owners = new[] { human, ai };
            var start = host.Snapshot;
            var binding = start.WorldBinding ?? throw new InvalidOperationException("Missing signed opening.");
            bool expectedMinerals = System.Environment.GetEnvironmentVariable("GA_NEXT_R238_WORLD_IDENTITY") != "physical";
            if (binding.HasMineralWorldIdentity != expectedMinerals)
                throw new InvalidOperationException("Unexpected startup identity format in purchased opening.");
            if (expectedMinerals)
            {
                var fine = _r123FineGeography ?? throw new InvalidOperationException("Missing canonical mineral geography.");
                var identity = GlobalArena.World.FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(
                    host.Session.GeneratedWorld, host.Incidence, fine);
                if (binding != RuntimeWorldBinding.FromFineFirst(host.Session.GeneratedWorld, host.Incidence, fine, identity))
                    throw new InvalidOperationException("Actual Godot opening is not bound to its complete mineral field.");
            }
            bool mineralMarket = System.Environment.GetEnvironmentVariable("GA_NEXT_R238_MARKET") != "legacy" && expectedMinerals;
            int commodityCount = mineralMarket ? 20 : 8;
            if (host.InstalledInventoryDemandEnabled != mineralMarket)
                throw new InvalidOperationException("Unexpected production inventory demand activation.");
            bool maturingEconomy = GaExplicitEconomicQaConfiguration.MaturingEconomyPreviewEnabled;
            bool balancedEconomy = GaExplicitEconomicQaConfiguration.BalancedEconomyPreviewEnabled;
            if (balancedEconomy && (!maturingEconomy || !mineralMarket ||
                host.AgriculturalProduction?.BasicResources is not { } basic ||
                basic.WoodWholeTurnOutput != 2_000_000UL || basic.StoneWholeTurnOutput != 2_000_000UL))
                throw new InvalidOperationException("Balanced preview did not install the certified basic output reference.");
            FoundationInventoryDemandProjector? inventoryProjector = null;
            FoundationInventoryDemandProjector? fixedProjector = null;
            if (mineralMarket)
            {
                var geography = _r123FineGeography ?? throw new InvalidOperationException("Missing signed inventory geography.");
                var signature = GlobalArena.World.FoundationFineFirstWorldgenCanonicalSignature.ComputeWithMinerals(
                    host.Session.GeneratedWorld, host.Incidence, geography);
                inventoryProjector = new FoundationInventoryDemandProjector(host.Session.GeneratedWorld, host.Incidence,
                    geography, signature, maturingEconomy ? FoundationInventoryDemandPolicy.CreateMaturingCandidate() :
                        FoundationInventoryDemandPolicy.CreateCandidate());
                if (maturingEconomy)
                    fixedProjector = new FoundationInventoryDemandProjector(host.Session.GeneratedWorld, host.Incidence,
                        geography, signature, FoundationInventoryDemandPolicy.CreateCandidate());
                if (inventoryProjector.Project(start).Count != 0)
                    throw new InvalidOperationException("Singleton opening must not start with installed inventory demand.");
            }
            if ((host.MineralProduction is not null) != mineralMarket ||
                start.ProductiveInfrastructure.References.Count != (mineralMarket ? 15 : 3))
                throw new InvalidOperationException("Unexpected productive market deployment.");
            if (!host.PurchasedDemographyEnabled || !host.ProductiveInfrastructureEnabled ||
                !host.DefaultAutomaticBaseEnabled || host.StateHash.FormatVersion != (mineralMarket ? 35U : 32U) ||
                start.Workers.Workers.Count != 2 ||
                owners.Any(c => start.Workers.Workers.Count(w => w.Owner == c) != 1) ||
                start.Treasury.Accounts.Any(a => !a.CashScaled.IsZero) ||
                start.Workers.Workers.Any(w => w.BirthWaitTurns != 0UL))
                throw new InvalidOperationException("Integrated demographic opening must be singleton and zero cash.");
            FoundationPersistentWorkerSlice? openingProduction = null;
            if (balancedEconomy)
            {
                var founder = start.Workers.Workers.Single(w => w.Owner == human);
                var beforePreview = host.StateHash;
                var forecast = host.GetHumanProjectedCalendar(human);
                if (forecast.Any(x => x.Worker != founder.Id) ||
                    forecast.Aggregate(0UL, (sum, x) => sum + x.DurationMicro) != 1_000_000UL)
                    throw new InvalidOperationException("Private opening calendar census/time mismatch.");
                openingProduction = forecast.Single(x => x.Activity == PhysicalWorkerActivity.Producing);
                if (!openingProduction.Crop.HasValue && !openingProduction.Mineral.HasValue &&
                    openingProduction.Occupation is not (PhysicalWorkerOccupation.Forestry or PhysicalWorkerOccupation.Mining))
                    throw new InvalidOperationException("Opening production lacks a named item.");
                FocusCityProductionSmokeSite(host, founder.TacticalTileId!.Value);
                _cityWorkersTabs!.CurrentTab = 3;
                AssertCityWorkerList(host, founder.TacticalTileId.Value);
                var row = _cityWorkersList!.GetChildren().OfType<Button>().Single();
                if (!row.Text.StartsWith($"Worker #{founder.Id.Value} | {DescribeProjectedWorkerSlice(openingProduction)}\n", StringComparison.Ordinal))
                    throw new InvalidOperationException("Opening worker row differs from private calendar.");
                _cityWindowLayer!.Visible = false;
                _tacticalPreview!.ExerciseContextualResidentArt(founder.Id.Value);
                if (host.StateHash != beforePreview)
                    throw new InvalidOperationException("Opening preview mutated canonical state.");
                GD.Print("GA_NEXT_R238H1_OPENING_PASS item=true own_only=true centered=true hidden_resident=true read_only=true");
            }
            var price = new FoundationPurchasedDemographicPricePolicy(
                start.PurchasedDemography.InitialMoneyMicro, start.PurchasedDemography.ReferenceAcquisitions);
            OpenCivilizationWindow();
            if (_demographicTabs is null || _demographicTabs.GetTabTitle(2) != "Population")
                throw new InvalidOperationException("Missing Population controls.");
            _demographicTabs.CurrentTab = 2;
            _demographicQuoteButton!.EmitSignal(Button.SignalName.Pressed);
            if (!_demographicQueueButton!.Disabled)
                throw new InvalidOperationException("Opening purchase cannot be funded.");
            ulong humanPurchaseCycle = 0UL, firstAiPurchaseCycle = 0UL;
            int peakAiSites = 1, aiProductive = 0, aiLogistics = 0, aiMoves = 0;
            var elapsed = new List<long>();

            // 29 closes leave the interactive session at turn 30, matching
            // the prior R235 Windows checkpoint. Timing is observational.
            for (ulong cycle = 1UL; cycle <= 29UL; cycle++)
            {
                var before = host.Snapshot;
                var beforeHash = host.StateHash;
                bool humanQueued = false;
                if (humanPurchaseCycle == 0UL && !_demographicQueueButton.Disabled)
                {
                    _demographicQueueButton.EmitSignal(Button.SignalName.Pressed);
                    if (host.StateHash != beforeHash ||
                        host.GetHumanDemographicQuote(human, 1UL).PendingQuantity != 1UL)
                        throw new InvalidOperationException("Human purchase was not staged privately.");
                    humanQueued = true;
                }

                _integratedPurchasedReceipt = null;
                var timer = System.Diagnostics.Stopwatch.StartNew();
                EndFineCollectiveTurn();
                timer.Stop();
                elapsed.Add(timer.ElapsedMilliseconds);
                var receipt = _integratedPurchasedReceipt ??
                    throw new InvalidOperationException($"Integrated demographic close rejected at cycle {cycle}.");
                var after = host.Snapshot;
                if (after.WorldBinding != binding ||
                    !receipt.ReplayMatched || receipt.Hash != host.StateHash ||
                    receipt.Hash == beforeHash || receipt.Turn.Value != cycle ||
                    host.NextTurn.Value != cycle + 1UL ||
                    after.Treasury.LastSettledEconomicCycleOrdinal != cycle ||
                    receipt.PersistentTimeline is null || receipt.TemporalEconomicSettlement is null ||
                    host.GetLastClosedEconomicTradeView(human).EconomicCycleOrdinal != cycle ||
                    host.PendingOrderCount != 0)
                    throw new InvalidOperationException($"Committed turn/replay mismatch at cycle {cycle}.");

                if (cycle == 1UL && openingProduction is not null &&
                    !receipt.PersistentTimeline.Slices.Contains(openingProduction))
                    throw new InvalidOperationException("Unchanged opening forecast differs from the actual first calendar.");

                // Independently reconstruct both demand sources from the original
                // opening and committed worker-time; never from reported demand.
                var installed = inventoryProjector?.Project(before) ?? Array.Empty<FoundationPhysicalPresenceDemand>();
                var installedByKey = installed.ToDictionary(r => (r.Owner, r.Node, r.Commodity), r => r.DemandMicro);
                ulong installedTotal = installed.Aggregate(0UL, (sum, row) => checked(sum + row.DemandMicro));
                int ownInventoryRowsChecked = 0;
                var ownWoodGross = System.Numerics.BigInteger.Zero;
                var ownStoneGross = System.Numerics.BigInteger.Zero;
                var ownObservedGross = System.Numerics.BigInteger.Zero;
                var people = before.Workers.Workers.Where(w => w.Owner == human).ToDictionary(w => w.Id);
                foreach (var node in receipt.PersistentTimeline.Slices.Where(s => people.ContainsKey(s.Worker)).GroupBy(s => s.Node))
                {
                    ulong Expected(ulong intensity) => node.GroupBy(s => s.Worker).Aggregate(0UL, (sum, workerTime) =>
                        checked(sum + (ulong)((UInt128)people[workerTime.Key].DemandMultiplierMicro * intensity *
                            workerTime.Aggregate(0UL, (time, s) => checked(time + s.DurationMicro)) /
                            1_000_000_000_000UL)));
                    var local = host.GetLastClosedLocalEconomics(human, node.Key) ??
                        throw new InvalidOperationException("Missing own demand evidence.");
                    if (local.Commodities.Count() != commodityCount ||
                        !local.Commodities.Select(r => r.Commodity.Value).OrderBy(v => v)
                            .SequenceEqual(Enumerable.Range(1, commodityCount).Select(v => (uint)v)) ||
                        local.Commodities.Any(r => r.DemandMicro != checked(Expected(r.Commodity.Value <= 2U ? (balancedEconomy ? 1_599_984UL : 799_992UL) : r.Commodity.Value <= 8U ? 999_990UL : 33_333UL) +
                            installedByKey.GetValueOrDefault((human, node.Key, r.Commodity)))))
                        throw new InvalidOperationException($"Independent per-item demand mismatch at cycle {cycle}.");
                    ownInventoryRowsChecked += local.Commodities.Count(r => installedByKey.ContainsKey((human, node.Key, r.Commodity)));
                    if (balancedEconomy)
                        foreach (var row in local.Commodities)
                        {
                            ownObservedGross += row.GrossSalesScaled;
                            if (row.Commodity.Value == 1U) ownWoodGross += row.GrossSalesScaled;
                            if (row.Commodity.Value == 2U) ownStoneGross += row.GrossSalesScaled;
                        }
                }
                if (mineralMarket)
                    GD.Print($"GA_NEXT_R238E6B3_INVENTORY_PASS cycle={cycle} rows={installed.Count} total_micro={installedTotal} own_rows_checked={ownInventoryRowsChecked} opening=true replay=true");
                GD.Print($"GA_NEXT_R238E1B_DEMAND_PASS cycle={cycle} commodities={commodityCount} primitive=true worker_time=true");
                if (balancedEconomy)
                {
                    // Only the existing human-scoped observed nodes, never
                    // the server-only global commodity/owner evidence.
                    if (ownWoodGross < 0 || ownStoneGross < 0 ||
                        ownWoodGross + ownStoneGross > ownObservedGross ||
                        ownObservedGross > receipt.TemporalEconomicSettlement.GrossSalesScaled)
                        throw new InvalidOperationException("Observed own gross sales do not reconcile with the receipt.");
                    GD.Print($"GA_NEXT_R238E6E5_BALANCED_CYCLE cycle={cycle} own_wood_gross={ownWoodGross} own_stone_gross={ownStoneGross} own_observed_gross={ownObservedGross} gross={receipt.TemporalEconomicSettlement.GrossSalesScaled} demand=true output_reference=true hash={host.StateHash.HexDigest} replay=true");
                }
                if (maturingEconomy)
                {
                    var fixedRows = fixedProjector!.Project(before);
                    bool differs = !fixedRows.SequenceEqual(installed);
                    ulong maxProductive = before.ProductiveInfrastructure.Projects.Where(p => p.IsActivated)
                        .GroupBy(p => (p.Target, p.Investor)).Select(g =>
                            g.Aggregate(0UL, (sum, p) => checked(sum + p.FundedMoneyMicro))).DefaultIfEmpty(0UL).Max();
                    ulong maxLogistics = before.Transport.Edges.Select(e =>
                        e.CommittedInvestmentMoneyMicro.GetValueOrDefault()).DefaultIfEmpty(0UL).Max();
                    if (maxProductive <= 50_000_000UL && maxLogistics <= 100_000_000UL && differs)
                        throw new InvalidOperationException("Maturity changed demand below every transition threshold.");
                    var sale = receipt.TemporalEconomicSettlement;
                    var food = sale.FoodIntake ?? throw new InvalidOperationException("Missing food intake.");
                    int zeroFood = food.GroupBy(r => r.Worker).Count(g => g.All(r => r.ConsumedMicro == 0UL));
                    ulong foodTotal = food.Aggregate(0UL, (sum, r) => checked(sum + r.ConsumedMicro));
                    GD.Print($"GA_NEXT_R238E6D5_CYCLE cycle={cycle} differs={(differs ? 1 : 0)} installed={installedTotal} max_productive={maxProductive} max_logistics={maxLogistics} food={foodTotal} zero_food={zeroFood} hash={host.StateHash.HexDigest} replay=true");
                }

                if (mineralMarket && (host.StateHash.FormatVersion != 35U ||
                    after.ProductiveInfrastructure.References.Count != 15 ||
                    receipt.TemporalEconomicSettlement.ProducedGoodsMicro == 0UL ||
                    receipt.TemporalEconomicSettlement.TotalCivilizationCreditsScaled +
                        receipt.TemporalEconomicSettlement.PhysicalFreightScaled != receipt.TemporalEconomicSettlement.GrossSalesScaled))
                    throw new InvalidOperationException("Full market close did not conserve real output and revenue.");
                var oldIds = before.Workers.Workers.Select(w => w.Id).ToHashSet();
                var newborns = after.Workers.Workers.Where(w => !oldIds.Contains(w.Id)).ToArray();
                if (after.Workers.Workers.Count != before.Workers.Workers.Count + newborns.Length ||
                    newborns.Any(w => w.BirthWaitTurns != 0UL || !w.NatalNode.HasValue ||
                        w.NatalNode != w.TacticalTileId ||
                        after.WorkerOrders.Queues.Single(q => q.Worker == w.Id).Orders.Count != 0 ||
                        receipt.PersistentTimeline.Slices.Any(s => s.Worker == w.Id)))
                    throw new InvalidOperationException("Unexpected free/lost worker or same-cycle newborn activity.");

                foreach (var owner in owners)
                {
                    var oldLedger = before.PurchasedDemography.Get(owner);
                    var ledger = after.PurchasedDemography.Get(owner);
                    var oldCash = before.Treasury.Get(owner);
                    var cash = after.Treasury.Get(owner);
                    ulong births = (ulong)newborns.Count(w => w.Owner == owner);
                    var expectedDebit = GlobalArenaMoneyScale.FromMoneyMicro(
                        price.QuoteBatchMoneyMicro(oldLedger.NextHistoricalIndex, births));
                    if (ledger.InitialWorkers != 1UL ||
                        ledger.PurchasedWorkers != checked(oldLedger.PurchasedWorkers + births) ||
                        (ulong)after.Workers.Workers.Count(w => w.Owner == owner) != ledger.HistoricalAcquisitions ||
                        cash.TotalDemographicPurchaseDebitsScaled - oldCash.TotalDemographicPurchaseDebitsScaled != expectedDebit ||
                        cash.CashScaled.Sign < 0 ||
                        cash.CashScaled != cash.TotalSettledEconomicIncomeScaled -
                            cash.TotalInfrastructureInvestmentScaled - cash.TotalNavalFareDebitsScaled -
                            cash.TotalDemographicPurchaseDebitsScaled)
                        throw new InvalidOperationException($"Historical census or cash mismatch at cycle {cycle}.");
                    var oldPeople = before.Workers.Workers.Where(w => w.Owner == owner).ToDictionary(w => w.Id);
                    int resets = 0;
                    foreach (var person in after.Workers.Workers.Where(w => w.Owner == owner && oldIds.Contains(w.Id)))
                    {
                        var oldWait = oldPeople[person.Id].BirthWaitTurns!.Value;
                        if (person.BirthWaitTurns == 0UL && oldWait > 0UL) resets++;
                        else if (person.BirthWaitTurns != checked(oldWait + 1UL))
                            throw new InvalidOperationException("Existing waiting counter did not advance or reset.");
                    }
                    if ((ulong)resets != births)
                        throw new InvalidOperationException("Number of distinct parent resets does not match births.");
                }

                int humanBirths = newborns.Count(w => w.Owner == human);
                int aiBirths = newborns.Count(w => w.Owner == ai);
                if (humanBirths != (humanQueued ? 1 : 0) || aiBirths > 1 ||
                    host.GetHumanLastPurchasedNewborns(human).Count != humanBirths)
                    throw new InvalidOperationException("Human/AI birth authority or own read boundary failed.");
                if (humanBirths != 0)
                {
                    humanPurchaseCycle = cycle;
                    if (_demographicSummary?.Text.Contains("Last births: 1", StringComparison.Ordinal) != true)
                        throw new InvalidOperationException("Population readout did not reflect the committed birth.");
                }
                if (aiBirths != 0 && firstAiPurchaseCycle == 0UL) firstAiPurchaseCycle = cycle;
                int aiSites = after.Workers.Workers.Where(w => w.Owner == ai &&
                    w.TacticalTileId.HasValue && w.Activity != PhysicalWorkerActivity.Traveling &&
                    !after.EdgeTravels.Pending.Any(p => p.Worker == w.Id))
                    .Select(w => w.TacticalTileId!.Value).Distinct().Count();
                peakAiSites = Math.Max(peakAiSites, aiSites);
                aiProductive += receipt.ProductiveFunding.Count(e => e.Investor == ai);
                aiLogistics += receipt.PersistentFunding.Count(e => e.Investor == ai);
                aiMoves += receipt.PersistentEdits.Count(e => e.Edit.Issuer == ai &&
                    e.Edit.OrderKind == GlobalArena.Runtime.PersistentOrders.FoundationWorkerOrderKind.Move);
                GD.Print($"GA_NEXT_R236G_CYCLE cycle={cycle} hash={host.StateHash.HexDigest} human_workers={after.PurchasedDemography.Get(human).HistoricalAcquisitions} ai_workers={after.PurchasedDemography.Get(ai).HistoricalAcquisitions} ai_sites={aiSites} human_births={humanBirths} ai_births={aiBirths} replay=true");
                GD.Print($"GA_NEXT_R236G_TIMING cycle={cycle} elapsed_ms={timer.ElapsedMilliseconds}");
                // After exercising the real population controls, return to
                // the map and avoid repeated private UI calendar quotations.
                if (humanPurchaseCycle != 0UL && _civilizationWindowLayer is not null)
                    _civilizationWindowLayer.Visible = false;
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            var final = host.Snapshot;
            var aiPurchased = final.PurchasedDemography.Get(ai).PurchasedWorkers;
            if (!mineralMarket && (humanPurchaseCycle == 0UL || firstAiPurchaseCycle == 0UL ||
                aiPurchased == 0UL || host.StateHash.FormatVersion != 33U))
                throw new InvalidOperationException("Both singleton civilizations must complete a paid birth.");
            var sorted = elapsed.OrderBy(v => v).ToArray();
            GD.Print($"GA_NEXT_R236G_OBSERVATION first_human={humanPurchaseCycle} first_ai={firstAiPurchaseCycle} ai_purchased={aiPurchased} ai_peak_sites={peakAiSites} ai_moves={aiMoves} ai_productive={aiProductive} ai_logistics={aiLogistics} median_ms={sorted[sorted.Length / 2]} max_ms={sorted[^1]}");
            GD.Print($"GA_NEXT_R238D4C_REPLAY_PASS cycles=29 binding={binding.WorldSignatureFormatVersion} digest={binding.WorldSignatureSha256Hex} stable=true");
            if (mineralMarket)
                GD.Print($"GA_NEXT_R238E5B_INTEGRATED_PASS cycles=29 turn=30 commodities=20 productive_types=15 cash=true replay=true hash_v=35 human_first={humanPurchaseCycle} ai_first={firstAiPurchaseCycle}");
            else
                GD.Print("GA_NEXT_R236G_INTEGRATED_PASS cycles=29 turn=30 human_paid=true ai_paid=true cash=true replay=true hash_v=33");
            if (maturingEconomy)
                GD.Print("GA_NEXT_R238E6D5_MATURITY_PASS cycles=29 turn=30 replay=true");
            if (balancedEconomy)
                GD.Print("GA_NEXT_R238E6E5_BALANCED_PASS cycles=29 turn=30 replay=true");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"GA_NEXT_R236G_INTEGRATED_FAIL {ex}");
            GetTree().Quit(1);
        }
    }
}
