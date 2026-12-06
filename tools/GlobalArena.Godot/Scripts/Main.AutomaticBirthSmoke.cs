using Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation.Foundation;
using GlobalArena.World;

namespace GlobalArena.Godot;

public partial class Main
{
    private FoundationTacticalCollectiveReceipt? _automaticBirthReceipt;

    private async Task ExerciseAutomaticBirthSmoke()
    {
        try
        {
            for (int i = 0; i < 6; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var host = _tacticalHost ?? throw new InvalidOperationException("Missing automatic birth host.");
            var fine = _r123FineGeography ?? throw new InvalidOperationException("Missing signed geography.");
            var human = _humanCivilization;
            var start = host.Snapshot;
            if (host.PurchasedDemographyEnabled || !host.InstalledInventoryDemandEnabled ||
                !host.DefaultAutomaticBaseEnabled || host.MineralProduction is null ||
                start.Workers.Workers.GroupBy(w => w.Owner).Any(g => g.Count() != 1) ||
                start.Workers.Workers.Any(w => w.BirthWaitTurns != 0UL) ||
                start.Treasury.Accounts.Any(a => !a.CashScaled.IsZero))
                throw new InvalidOperationException("Automatic birth singleton opening mismatch.");
            int[] expectedHumanOpening = { 1, 1, 2, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11 };
            int globalCloses = 0;
            int aiProductiveFunding = 0, aiLogisticsFunding = 0, aiMoves = 0, tradeCloses = 0;
            bool humanFundingObserved = false, humanCapitalActivated = false;
            var founder = start.Workers.Workers.Single(w => w.Owner == human);
            if (System.Environment.GetEnvironmentVariable("GA_NEXT_R245F_SINGLE_MOVE_AUDIT") == "1")
            {
                await ExerciseSingleMoveBirthContinuity(host, founder);
                GetTree().Quit(0);
                return;
            }
            var ai = host.AiCivilizations.Single();
            var target = new FoundationProductiveTarget(founder.TacticalTileId!.Value, FoundationProductiveActivity.Agriculture);
            int civilizationCount = start.Civilizations.Civilizations.Count;
            var candidate = GaExplicitEconomicQaConfiguration.SustainabilityCandidateDemandMicro;
            bool longNutrition = System.Environment.GetEnvironmentVariable("GA_NEXT_R240N4_LONG_AUDIT") == "1";
            if (longNutrition && (!candidate.HasValue || start.HumanEfficiency is null))
                throw new InvalidOperationException("Long nutrition audit requires explicit canonical primitive candidate.");
            int closeCount = candidate.HasValue && !longNutrition ? 29 : 99;
            bool liveEfficiency = start.HumanEfficiency?.AppliesToProduction == true;
            if (liveEfficiency && !candidate.HasValue) throw new InvalidOperationException("Live efficiency is restricted to the primitive candidate experiment.");
            bool efficiencyAudit = System.Environment.GetEnvironmentVariable("GA_NEXT_R240N31_CONTINUITY_AUDIT") == "1";
            bool mixedSmoke = System.Environment.GetEnvironmentVariable("GA_NEXT_R244_MIXED_TRADE") == "1";
            bool mixedAtlasPixels = false, mixedTacticalPixels = false, riverFrame = false;
            bool riverAudit = mixedSmoke && System.Environment.GetEnvironmentVariable("GA_NEXT_R244L_RIVER_FRAME") == "1";
            bool mixedGraphicalCapital = mixedSmoke && System.Environment.GetEnvironmentVariable("GA_NEXT_R244K_CAPITAL_FRAME") == "1";
            if (mixedGraphicalCapital)
            {
                if (longNutrition || string.IsNullOrWhiteSpace(System.Environment.GetEnvironmentVariable("GA_NEXT_R244J_FRAME_DIR")))
                    throw new InvalidOperationException("R244K requires the finite mixed graphical audit.");
                closeCount = 36;
            }
            bool integratedHydrology = System.Environment.GetEnvironmentVariable("GA_NEXT_R245E_INTEGRATED_AUDIT") == "1";
            if (integratedHydrology && (!mixedGraphicalCapital || !riverAudit ||
                    System.Environment.GetEnvironmentVariable("GA_NEXT_R245A_RIVER_CONSTRUCTION_WIDTH") != "1" ||
                    System.Environment.GetEnvironmentVariable("GA_NEXT_R245C_CONTINUOUS_RIVER_RESISTANCE") != "1"))
                throw new InvalidOperationException("R245E requires the explicit full continuous hydrology profile.");
            int mixedRiverCloses = 0;
            if (mixedSmoke && (!liveEfficiency || !efficiencyAudit || !GaExplicitEconomicQaConfiguration.BoundedTradePreviewEnabled))
                throw new InvalidOperationException("R244J smoke requires explicit bounded live efficiency profile.");
            FoundationWorkerEfficiencyObservation? priorEfficiency = null;
            PhysicalWorkerId[] priorNewborns = Array.Empty<PhysicalWorkerId>();
            for (int index = 0; index < closeCount; index++)
            {
                ulong cycle = (ulong)index + 1UL;
                var before = host.Snapshot;
                var beforeHash = host.StateHash;
                var opening = before.Workers.Workers.ToDictionary(w => w.Id);
                if (!liveEfficiency && index < expectedHumanOpening.Length && opening.Values.Count(w => w.Owner == human) != expectedHumanOpening[index])
                    throw new InvalidOperationException("Unexpected human opening population.");
                // Preserve the previously certified 29-close trajectory, then
                // exercise a real human investment using earned treasury.
                if (cycle == 30UL)
                    host.QueueHumanProductiveFunding(human, target, 100_000UL,
                        new[] { new FoundationFundedWorkerInsertion(founder.Id, 0) });
                var forecast = host.GetHumanProjectedCalendar(human);
                if (forecast.Any(s => opening[s.Worker].Owner != human) ||
                    host.StateHash != beforeHash)
                    throw new InvalidOperationException("Private forecast changed authority or leaked another owner.");
                _automaticBirthReceipt = null;
                EndFineCollectiveTurn();
                var receipt = _automaticBirthReceipt ?? throw new InvalidOperationException("Missing automatic close.");
                var timeline = receipt.PersistentTimeline ?? throw new InvalidOperationException("Missing calendar.");
                var sale = receipt.TemporalEconomicSettlement ?? throw new InvalidOperationException("Missing economy.");
                var birth = receipt.BirthBatch ?? throw new InvalidOperationException("Missing post-close birth event, even for zero births.");
                var parents = birth.SelectedParents ?? throw new InvalidOperationException("Missing selected parent evidence.");
                var after = host.Snapshot;
                var newborns = after.Workers.Workers.Where(w => !opening.ContainsKey(w.Id)).ToArray();
                if (!receipt.ReplayMatched || receipt.Hash != host.StateHash || receipt.Turn.Value != cycle ||
                    host.NextTurn.Value != cycle + 1UL || after.Treasury.LastSettledEconomicCycleOrdinal != cycle ||
                    after.PurchasedDemography.IsInitialized ||
                    after.Treasury.Accounts.Any(a => !a.TotalDemographicPurchaseDebitsScaled.IsZero) ||
                    sale.TotalCivilizationCreditsScaled + sale.PhysicalFreightScaled != sale.GrossSalesScaled ||
                    parents.Count != parents.Distinct().Count() || parents.Count != newborns.Length ||
                    !birth.Newborns.SequenceEqual(newborns) ||
                    after.Workers.Workers.Count != opening.Count + newborns.Length)
                    throw new InvalidOperationException("Automatic birth replay/census/accounting mismatch.");
                if (efficiencyAudit)
                {
                    if (priorEfficiency is not null)
                    {
                        var readings = priorEfficiency.Project(cycle, before,
                            timeline.Slices.Where(s => s.Activity == PhysicalWorkerActivity.Producing)
                                .Select(s => (s.Worker, (ulong)s.DurationMicro)), priorNewborns);
                        if (readings.Count != opening.Count ||
                            readings.Count(r => !r.EfficiencyMicro.HasValue) != priorNewborns.Length ||
                            readings.Any(r => r.EfficiencyMicro.HasValue &&
                                r.EffectiveWorkNumerator != r.EfficiencyMicro.Value * r.ProductiveTimeMicro))
                            throw new InvalidOperationException("Invalid prior worker efficiency evidence.");
                        GD.Print($"GA_NEXT_R240N31_CONTINUITY cycle={cycle} observed={readings.Count - priorNewborns.Length} newborns={priorNewborns.Length} productive_observed={readings.Count(r => r.EfficiencyMicro.HasValue && r.ProductiveTimeMicro > 0)} zero_efficiency={readings.Count(r => r.EfficiencyMicro.HasValue && r.EfficiencyMicro.Value.IsZero)} shadow=true");
                        var projection = priorEfficiency.ProjectProduction(cycle, before, timeline.Slices,
                            priorNewborns, host.AgriculturalProduction ?? throw new InvalidOperationException("Missing agriculture."),
                            host.MineralProduction ?? throw new InvalidOperationException("Missing minerals."),
                            1_000_000UL); // Historical fallback only; inherited H is independently checked against origin diet.
                        if ((liveEfficiency ? projection.CandidateGoodsMicro : projection.BaselineGoodsMicro) != sale.ProducedGoodsMicro ||
                            projection.ProductionGroups != projection.ObservedGroups + projection.BootstrapGroups)
                            throw new InvalidOperationException("Production bridge differs from executed baseline.");
                        if (liveEfficiency)
                            GD.Print($"GA_NEXT_R240N34_LIVE cycle={cycle} baseline_micro={projection.BaselineGoodsMicro} actual_micro={sale.ProducedGoodsMicro} observed_groups={projection.ObservedGroups} bootstrap_groups={projection.BootstrapGroups} zero_groups={projection.ZeroEfficiencyGroups} exact=true replay=true");
                        else
                            GD.Print($"GA_NEXT_R240N32_SUPPLY cycle={cycle} baseline_micro={projection.BaselineGoodsMicro} candidate_micro={projection.CandidateGoodsMicro} observed_groups={projection.ObservedGroups} bootstrap_groups={projection.BootstrapGroups} zero_groups={projection.ZeroEfficiencyGroups} baseline_exact=true shadow=true");
                    }
                    else if (cycle != 1UL)
                        throw new InvalidOperationException("Missing prior nutrition observation.");
                    priorEfficiency = FoundationWorkerEfficiencyObservation.Capture(cycle, before,
                        sale.FoodIntake ?? throw new InvalidOperationException("Missing closed food evidence."));
                    priorNewborns = newborns.Select(w => w.Id).ToArray();
                }
                if (longNutrition && liveEfficiency)
                {
                    var quantum = FoundationProductionQuantumAudit.Evaluate(before, timeline.Slices,
                        host.AgriculturalProduction ?? throw new InvalidOperationException("Missing agriculture."),
                        host.MineralProduction ?? throw new InvalidOperationException("Missing minerals."),
                        sale.FoodIntake ?? throw new InvalidOperationException("Missing food evidence."),
                        sale.ProducedGoodsMicro);
                    GD.Print($"GA_NEXT_R240N43_QUANTUM cycle={cycle} groups={quantum.Groups} positive_quotes={quantum.PositiveQuoteGroups} zero_quotes={quantum.ZeroQuoteGroups} zero_h={quantum.ZeroEfficiencyGroups} actual_quantized={quantum.ActualQuantizedGroups} min_h_quantized={quantum.MinimumHQuantizedGroups} min_h_full_zero={quantum.MinimumHFullTurnZeroGroups} probes={quantum.BoundaryProbes} min_quote_micro={quantum.MinPositiveQuoteMicro} max_min_h_duration_micro={quantum.MaxMinimumHDurationMicro} actual_goods_micro={quantum.ActualGoodsMicro} zero_food_workers={quantum.ZeroFoodWorkersWithPositiveWorldFood} world_food_micro={quantum.WorldFoodMicro} exact=true replay=true");
                }
                if (liveEfficiency && cycle == 1UL)
                    GD.Print($"GA_NEXT_R240N34_GENESIS cycle=1 actual_micro={sale.ProducedGoodsMicro} bootstrap=true replay=true");
                if (start.HumanEfficiency is not null)
                {
                    var ledger = after.HumanEfficiency ?? throw new InvalidOperationException("Lost canonical efficiency ledger.");
                    if (ledger.AppliesToProduction != liveEfficiency || ledger.SourceCycle != cycle || ledger.Records.Count != opening.Count ||
                        !ledger.Records.Select(r => r.Worker).ToHashSet().SetEquals(opening.Keys) ||
                        ledger.Records.Any(r => r.Owner != opening[r.Worker].Owner) ||
                        newborns.Any(w => ledger.Records.Any(r => r.Worker == w.Id)) ||
                        before.HumanEfficiency?.SourceCycle != cycle - 1UL ||
                        host.StateHash != new GlobalArena.Simulation.CanonicalWorldStateHasher().Compute(after))
                        throw new InvalidOperationException("Canonical efficiency census, timing or hash mismatch.");
                    if (ledger.InheritsNewbornEfficiency)
                    {
                        if (!ledger.Inherited.Select(r => r.Worker).ToHashSet().SetEquals(newborns.Select(w => w.Id)))
                            throw new InvalidOperationException("Incomplete inherited newborn census.");
                        for (int i = 0; i < birth.Newborns.Count; i++)
                        {
                            var child = birth.Newborns[i];
                            var inherited = ledger.Inherited.Single(r => r.Worker == child.Id);
                            var origin = ledger.Records.Single(r => r.Worker == parents[i]);
                            if (inherited.Origin != origin.Worker || inherited.Owner != origin.Owner ||
                                inherited.EfficiencyMicro != origin.EfficiencyMicro ||
                                ledger.ReadProductionEfficiency(child, cycle) != origin.EfficiencyMicro)
                                throw new InvalidOperationException("Newborn inherited H differs from origin's current close.");
                        }
                        GD.Print($"GA_NEXT_R240N63_INHERITED cycle={cycle} newborns={newborns.Length} zero={ledger.Inherited.Count(r => r.EfficiencyMicro.IsZero)} above_one={ledger.Inherited.Count(r => r.EfficiencyMicro > 1_000_000)} exact=true replay=true");
                    }
                    GD.Print($"GA_NEXT_R240N33_LEDGER cycle={cycle} rows={ledger.Records.Count} newborns={newborns.Length} source_exact=true replay=true");
                }
                var landPresence = timeline.Slices.Where(s =>
                {
                    int tile = checked((int)s.Node.FineStrategicCellId.Value - 1);
                    return s.DurationMicro > 0U && s.Activity != PhysicalWorkerActivity.Traveling &&
                        fine.SurfaceAtIndex(tile) == FoundationFineSurfaceKind.Land && fine.CanTraverseOnFoot(tile);
                }).ToLookup(s => s.Worker);
                var eligible = opening.Values.Where(w => w.BirthWaitTurns > 0UL &&
                    landPresence.Contains(w.Id)).Select(w => w.Id).ToHashSet();
                if (parents.Any(id => !eligible.Contains(id)))
                    throw new InvalidOperationException("Selected a zero-weight or physically ineligible parent.");
                if (cycle <= 12UL)
                {
                    foreach (var owner in opening.Values.Select(w => w.Owner).Distinct())
                    {
                        int expected = eligible.Any(id => opening[id].Owner == owner) ? 1 : 0;
                        if (parents.Count(id => opening[id].Owner == owner) != expected)
                            throw new InvalidOperationException("Initial parity pool mismatch.");
                    }
                }
                else
                {
                    globalCloses++;
                    if (parents.Count != Math.Min(civilizationCount, eligible.Count))
                        throw new InvalidOperationException("Global birth budget or exhaustion mismatch.");
                }
                var selected = parents.ToHashSet();
                foreach (var w in after.Workers.Workers.Where(w => opening.ContainsKey(w.Id)))
                    if (w.BirthWaitTurns != (selected.Contains(w.Id) ? 0UL : checked(opening[w.Id].BirthWaitTurns!.Value + 1UL)))
                        throw new InvalidOperationException("Waiting counter did not advance/reset.");
                for (int n = 0; n < parents.Count; n++)
                {
                    var child = birth.Newborns[n];
                    if (child.Owner != opening[parents[n]].Owner || child.BirthWaitTurns != 0UL ||
                        child.NatalNode is null || child.NatalNode != child.TacticalTileId ||
                        !landPresence[parents[n]].Any(s => s.Node == child.NatalNode) ||
                        timeline.Slices.Any(s => s.Worker == child.Id) ||
                        after.WorkerOrders.Queues.Single(q => q.Worker == child.Id).Orders.Count != 0)
                        throw new InvalidOperationException("Invalid natal location, newborn activity or owner.");
                }
                foreach (var account in after.Treasury.Accounts)
                    if (account.CashScaled.Sign < 0 ||
                        account.CashScaled != account.TotalSettledEconomicIncomeScaled -
                            account.TotalInfrastructureInvestmentScaled - account.TotalNavalFareDebitsScaled -
                            account.TotalDemographicPurchaseDebitsScaled)
                        throw new InvalidOperationException("Treasury does not reconcile to actual income and investment.");
                var trade = host.GetLastClosedEconomicTradeView(human);
                if (trade.EconomicCycleOrdinal != cycle)
                    throw new InvalidOperationException("Trade read model not bound to current economic close.");
                if (trade.UsedEdges.Count > 0) tradeCloses++;
                if (mixedSmoke)
                {
                    if (!sale.UsesMixedFreight || !sale.UsedSafeProgressiveRoutes || !sale.UsedBoundedSafeProgressiveRoutes ||
                        sale.FoodIntake is null || trade.PublishedHash != host.StateHash ||
                        trade.Availability != FoundationEconomicTradeOverlayAvailability.AuthorizedSubset ||
                        trade.MixedSegments is not { } segments)
                        throw new InvalidOperationException("Missing verified mixed economic publication.");
                    var tactical = _tacticalPreview ?? throw new InvalidOperationException("Missing tactical view.");
                    var globe = _strategicGlobe ?? throw new InvalidOperationException("Missing globe view.");
                    if (globe.R243WCartography is null ||
                        tactical.PresentedEconomicCycleOrdinal != cycle || globe.PresentedSphericalTradeCycle != cycle)
                        throw new InvalidOperationException("Mixed profile lost signed river cartography or current publication.");
                    tactical.AssertMixedTacticalPublication(segments);
                    globe.AssertMixedSphericalPublication(host.Incidence.FineTopology, segments);
                    int river = segments.Count(x => x.A.Kind == FoundationMixedTradeAnchorKind.RiverMidpoint ||
                        x.B.Kind == FoundationMixedTradeAnchorKind.RiverMidpoint);
                    if (river > 0) mixedRiverCloses++;
                    if (riverAudit)
                    {
                        var reaches = segments.Where(GaRiverTradeFrameQa.Longitudinal).ToArray();
                        GD.Print($"GA_NEXT_R244L_RIVER cycle={cycle} midpoint_segments={river} half_reaches={reaches.Length} replay=true");
                        if (!riverFrame && reaches.Length > 0)
                        {
                            var output = System.Environment.GetEnvironmentVariable("GA_NEXT_R244J_FRAME_DIR")
                                ?? throw new InvalidOperationException("Missing river frame directory.");
                            await AssertPublishedRiverFrame(host, reaches, Path.Combine(output, "river"));
                            riverFrame = true;
                        }
                    }
                    GD.Print($"GA_NEXT_R244J_CLOSE cycle={cycle} segments={segments.Count} river={river} resident={tactical.VisibleSettledTradeCrossings} goods={sale.ProducedGoodsMicro} bounded=true replay=true");
                    var directory = System.Environment.GetEnvironmentVariable("GA_NEXT_R244J_FRAME_DIR");
                    if (!string.IsNullOrEmpty(directory))
                    {
                        if (!mixedTacticalPixels && tactical.VisibleSettledTradeCrossings > 0)
                        {
                            await AssertMixedTacticalPixels(host, directory);
                            mixedTacticalPixels = true;
                        }
                        if (!mixedAtlasPixels && segments.Count > 0)
                        {
                            await AssertRenderedStrategicTrade(host, directory);
                            mixedAtlasPixels = true;
                        }
                    }
                }
                if (System.Environment.GetEnvironmentVariable("GA_NEXT_R239F_TRADE_AUDIT") == "1")
                {
                    // Inspect the actual viewer after the regular close and
                    // refresh. Do not call Present again, which could mask a bug.
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    var tactical = _tacticalPreview ?? throw new InvalidOperationException("Missing tactical view.");
                    var globe = _strategicGlobe ?? throw new InvalidOperationException("Missing globe view.");
                    var expected = tactical.ExpectedResidentTradeEdges(trade);
                    var drawn = tactical.DrawnTradeEdgeIds;
                    var spherical = globe.SphericalTradeEdgeIds;
                    bool match = trade.PublishedHash == host.StateHash &&
                        tactical.PresentedEconomicCycleOrdinal == cycle &&
                        globe.PresentedSphericalTradeCycle == cycle &&
                        drawn.SequenceEqual(expected) &&
                        spherical.SequenceEqual(trade.UsedEdges.OrderBy(e => e.Edge.FineStrategicEdgeId.Value).Select(e => e.Edge));
                    GD.Print($"GA_NEXT_R239F_VIEW cycle={cycle} owner={human.Value} authorized={trade.UsedEdges.Count} resident_expected={expected.Count} tactical_drawn={drawn.Count} globe_drawn={spherical.Count} tactical_layer={tactical.IsSettledTradeLayerVisible} match={match}");
                    if (!match)
                        throw new InvalidOperationException($"Trade publication/render geometry mismatch at cycle {cycle}.");
                }
                aiProductiveFunding += receipt.ProductiveFunding.Count(e => e.Investor == ai);
                aiLogisticsFunding += receipt.PersistentFunding.Count(e => e.Investor == ai);
                aiMoves += receipt.PersistentEdits.Count(e => e.Edit.Issuer == ai &&
                    e.Edit.OrderKind == GlobalArena.Runtime.PersistentOrders.FoundationWorkerOrderKind.Move);
                if (cycle == 30UL)
                {
                    humanFundingObserved = receipt.ProductiveFunding.Any(e => e.Investor == human &&
                        e.Target == target && e.MoneyMicro == 100_000UL);
                    if (!humanFundingObserved)
                        throw new InvalidOperationException("Human productive funding did not close.");
                }
                humanCapitalActivated |= after.ProductiveInfrastructure.Projects.Any(p =>
                    p.Investor == human && p.Target == target && p.IsActivated);
                if (longNutrition)
                {
                    var ledger = after.HumanEfficiency!;
                    var humanAccount = after.Treasury.Get(human);
                    var aiAccount = after.Treasury.Get(ai);
                    GD.Print($"GA_NEXT_R240N4_LONG cycle={cycle} live={(liveEfficiency ? 1 : 0)} workers={opening.Count} produced_micro={sale.ProducedGoodsMicro} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} h_min_micro={ledger.Records.Min(r => r.EfficiencyMicro)} h_max_micro={ledger.Records.Max(r => r.EfficiencyMicro)} h_sum_micro={ledger.Records.Aggregate(System.Numerics.BigInteger.Zero, (sum, r) => sum + r.EfficiencyMicro)} zero={ledger.Records.Count(r => r.EfficiencyMicro.IsZero)} human_cash_scaled={humanAccount.CashScaled} ai_cash_scaled={aiAccount.CashScaled} trade_closes={tradeCloses} ai_productive={aiProductiveFunding} ai_logistics={aiLogisticsFunding} ai_moves={aiMoves} human_funding={(humanFundingObserved ? 1 : 0)} human_activated={(humanCapitalActivated ? 1 : 0)} replay=true");
                }
                if (cycle == 29UL || cycle == 49UL || cycle == 99UL)
                {
                    var humanAccount = after.Treasury.Get(human);
                    var aiAccount = after.Treasury.Get(ai);
                    GD.Print($"GA_NEXT_R239E_CHECKPOINT turn={cycle + 1UL} human={after.Workers.Workers.Count(w => w.Owner == human)} ai={after.Workers.Workers.Count(w => w.Owner == ai)} human_cash_scaled={humanAccount.CashScaled} ai_cash_scaled={aiAccount.CashScaled} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} produced_micro={sale.ProducedGoodsMicro} trade_closes={tradeCloses} ai_productive={aiProductiveFunding} ai_logistics={aiLogisticsFunding} ai_moves={aiMoves} human_funding={humanFundingObserved} human_activated={humanCapitalActivated} hash={host.StateHash.HexDigest} replay=true");
                }
                if (cycle == 29UL)
                    GD.Print("GA_NEXT_R239D_GLOBAL_PASS cycles=29 parity_closes=12 global_closes=17 zero_weight_skip=true counters=true natal=true purchases=false replay=true");
                GD.Print($"GA_NEXT_R239C_CYCLE cycle={cycle} human_opening={opening.Values.Count(w => w.Owner == human)} pool={(cycle <= 12UL ? "owner" : "global")} human_births={newborns.Count(w => w.Owner == human)} total_births={newborns.Length} replay=true");
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            if (mixedSmoke)
                GD.Print($"GA_NEXT_R244J_PASS cycles={closeCount} river_closes={mixedRiverCloses} atlas_pixels={mixedAtlasPixels} tactical_pixels={mixedTacticalPixels} replay=true");
            if (riverAudit) GD.Print($"GA_NEXT_R244L_PASS river_frame={riverFrame} replay=true");
            if (mixedGraphicalCapital)
            {
                if (globalCloses != 24 || !humanFundingObserved || !humanCapitalActivated || !mixedAtlasPixels || !mixedTacticalPixels)
                    throw new InvalidOperationException("R244K requires actual activated capital and both real framebuffer checks.");
                GD.Print($"GA_NEXT_R244K_PASS cycles={closeCount} capital=true atlas_pixels=true tactical_pixels=true river_closes={mixedRiverCloses} replay=true");
                if (integratedHydrology)
                    GD.Print($"GA_NEXT_R245E_PASS cycles={closeCount} width=true resistance=true replay=true");
                GetTree().Quit(0);
                return;
            }
            if (longNutrition)
            {
                if (globalCloses != 87 || !humanFundingObserved || !humanCapitalActivated)
                    throw new InvalidOperationException("Long nutrition audit requires real funded and activated capital.");
                GD.Print($"GA_NEXT_R240N4_LONG_PASS total_micro={candidate!.Value} live={(liveEfficiency ? 1 : 0)} cycles=99 investment=true replay=true treasury_legacy=true");
                GetTree().Quit(0);
                return;
            }
            if (candidate is { } total)
            {
                if (globalCloses != 17)
                    throw new InvalidOperationException("Missing candidate global pool closes.");
                if (liveEfficiency)
                    GD.Print($"GA_NEXT_R240N34_LIVE_PASS total_micro={total} cycles=29 replay=true treasury_legacy=true");
                else
                    GD.Print($"GA_NEXT_R240B2_DYNAMIC_PASS total_micro={total} cycles=29 basket=primitive replay=true treasury_legacy=true");
                GetTree().Quit(0);
                return;
            }
            if (globalCloses != 87 || !humanFundingObserved || !humanCapitalActivated)
                throw new InvalidOperationException("Missing long-horizon global closes or human capital activation.");
            GD.Print("GA_NEXT_R239E_LONG_PASS cycles=99 turn=100 parity_closes=12 global_closes=87 treasury=true investment=true replay=true");
            if (System.Environment.GetEnvironmentVariable("GA_NEXT_R239F_TRADE_AUDIT") == "1")
                GD.Print("GA_NEXT_R239F_VIEW_PASS cycles=99 exact_publication=true");
            GetTree().Quit(0);
        }
        catch (Exception ex)
        {
            GD.PrintErr($"GA_NEXT_R239C_AUTOMATIC_FAIL {ex}");
            GetTree().Quit(1);
        }
    }
}
