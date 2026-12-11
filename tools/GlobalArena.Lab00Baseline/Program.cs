using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using GlobalArena.Godot;
using GlobalArena.Runtime;
using GlobalArena.Simulation;
using GlobalArena.Simulation.Foundation;

#if DEBUG
Console.Error.WriteLine("LAB00B requires Release.");
return 2;
#else
try
{
    CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
    CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

    // Isolated executable process: reproduce the exact R244J launcher flags,
    // never inherit unrelated QA settings. No change to parent environment.
    foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        if (entry.Key is string key && key.StartsWith("GA_NEXT_", StringComparison.OrdinalIgnoreCase))
            Environment.SetEnvironmentVariable(key, null);
    foreach (string flag in new[] {
        "FINE_FIRST_INTERACTIVE_PREVIEW", "INTERACTIVE_ECONOMY_PREVIEW",
        "QA_LOCAL_SITE_MARKERS", "CONSTRUCTION_PREVIEW", "PERSISTENT_ORDERS",
        "CROP_PREVIEW", "LOCAL_ECONOMY_PREVIEW", "R235_PRODUCTIVE_PREVIEW",
        "R233E_AUTONOMOUS_AI", "R238_MATURITY_PREVIEW", "R238_BALANCED_PREVIEW",
        "R239_AUTOMATIC_BIRTHS", "R244_MIXED_TRADE",
        "R245A_RIVER_CONSTRUCTION_WIDTH", "R245C_CONTINUOUS_RIVER_RESISTANCE",
        "R232_TURN_PROFILE" })
        Environment.SetEnvironmentVariable("GA_NEXT_" + flag, "1");
    Environment.SetEnvironmentVariable("GA_NEXT_R246_LOGISTICS_QA", "integratedreduced");

    const ulong closes = 15;
    var human = new CivilizationId(1UL);
    using var process = Process.GetCurrentProcess();
    Console.WriteLine($"LAB00B_ENV os={RuntimeInformation.OSDescription} runtime={RuntimeInformation.FrameworkDescription} arch={RuntimeInformation.ProcessArchitecture} processors={Environment.ProcessorCount} cpu={Environment.GetEnvironmentVariable("PROCESSOR_IDENTIFIER") ?? "unreported"} gc_available_bytes={GC.GetGCMemoryInfo().TotalAvailableMemoryBytes}");
    Console.WriteLine("LAB00B_SCOPE kernel_checkpoint=bb0f67060312eb4b8901ef22b3ed6e519020063f build=Release headless=true seed=20261012 coarse=G3 fine=G18 civilizations=2 founders_per_civ=1 closes=15 orders=none profile=integratedreduced full_map_qa=true");
    var startup = GaGoldbergStartupConfiguration.FromEnvironment(false, true);
    var timer = Stopwatch.StartNew();
    var demo = FoundationConcentratedWorkforceScenario.CreatePreview(startup.WorldRequest, 3, startup.Refinement);
    startup.VerifyWorldAndIncidence(demo.Session.GeneratedWorld, demo.Incidence);
    double worldAndIncidenceMs = timer.Elapsed.TotalMilliseconds;
    timer.Restart();
    var prepared = GaExplicitEconomicQaConfiguration.PrepareFineFirst(demo,
        enableConstructionPreview: true, enablePersistentOrders: true,
        enableCropPreview: true, enableLocalEconomy: true);
    var host = prepared.Host;
    startup.VerifyWorldAndIncidence(host.Session.GeneratedWorld, host.Incidence);
    if (host.Snapshot.Workers.Workers.Count != 2 ||
        host.Snapshot.Treasury.HasClosedEconomicCycle || host.NextTurn.Value != 1UL)
        throw new InvalidOperationException("Expected the fresh two-worker opening.");
    Console.WriteLine($"LAB00B_OPEN world_incidence_and_demo_ms={worldAndIncidenceMs:F3} signed_opening_ms={timer.Elapsed.TotalMilliseconds:F3} world_digest={prepared.Identity.Sha256Hex} hash={host.StateHash.HexDigest}");

    var times = new List<double>();
    for (ulong cycle = 1; cycle <= closes; cycle++)
    {
        int before = host.Snapshot.Workers.Workers.Count;
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        long started = Stopwatch.GetTimestamp();
        FoundationTacticalCollectiveReceipt receipt;
        IReadOnlyList<FoundationTurnProfiler.Sample> samples;
        using (var profile = FoundationTurnProfiler.Begin(true)!)
        {
            host.SetHumanReady(human);
            receipt = host.TryCloseTurn() ?? throw new InvalidOperationException("Missing real temporal close.");
            samples = profile.Read();
        }
        double ms = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        times.Add(ms);
        var sale = receipt.TemporalEconomicSettlement ?? throw new InvalidOperationException("Missing temporal sale.");
        var view = host.GetLastClosedEconomicTradeView(human);
        if (receipt.Turn.Value != cycle || host.NextTurn.Value != cycle + 1 ||
            host.Snapshot.Treasury.LastSettledEconomicCycleOrdinal != cycle ||
            receipt.Hash != host.StateHash || !receipt.ReplayMatched ||
            receipt.Hash.FormatVersion != CanonicalWorldStateHasher.ReducedTransferCostsFormatVersion ||
            sale.UniversalConsolidation is not { VirginPenaltyMicro: 250_000U, RelaxationDenominator: 2U, SeaLearningCargoMicro: 500_000UL } ||
            !sale.ProceduralRiverNavigation || !sale.ProgressiveNaturalCosts || !sale.ReducedTransferCosts ||
            !sale.UsesMixedFreight || sale.GrossSalesScaled != sale.PhysicalFreightScaled + sale.TotalCivilizationCreditsScaled ||
            host.Snapshot.Treasury.LastSettledCargoUnitCode != sale.CargoUnitCode ||
            view.EconomicCycleOrdinal != cycle || view.PublishedHash != receipt.Hash || view.MixedSegments is null)
            throw new InvalidOperationException("Temporal close/replay/financial/publication mismatch.");
        process.Refresh();
        Console.WriteLine($"LAB00B_TURN cycle={cycle} host_ms={ms:F3} thread_alloc_bytes={allocated} working_set_bytes={process.WorkingSet64} process_peak_working_set_bytes={process.PeakWorkingSet64} managed_heap_estimate_bytes={GC.GetTotalMemory(false)} workers_before={before} workers_after={host.Snapshot.Workers.Workers.Count} occupied_nodes={host.Snapshot.Workers.Workers.Select(w => w.TacticalTileId).Distinct().Count()} produced_micro={sale.ProducedGoodsMicro} cargo_unit={sale.CargoUnitCode} gross_scaled={sale.GrossSalesScaled} freight_scaled={sale.PhysicalFreightScaled} credits_scaled={sale.TotalCivilizationCreditsScaled} visible_edges={view.UsedEdges.Count} participant_segments={view.MixedSegments.Count} replay=true hash_v={receipt.Hash.FormatVersion} hash={receipt.Hash.HexDigest}");
        foreach (var sample in samples)
            Console.WriteLine($"LAB00B_PHASE cycle={cycle} phase={sample.Phase} calls={sample.Calls} elapsed_us={sample.ElapsedMicroseconds} allocated_bytes={sample.AllocatedBytes}");
        // Existing authorized, already committed read model. No re-clearing.
        int rowCount = 0;
        foreach (var node in host.Snapshot.Workers.Workers.Where(w => w.Owner == human && w.TacticalTileId.HasValue)
                     .Select(w => w.TacticalTileId!.Value).Distinct().OrderBy(n => n.FineStrategicCellId.Value))
        {
            var local = host.GetLastClosedLocalEconomics(human, node);
            if (local is null) continue;
            if (local.EconomicCycleOrdinal != cycle || local.CommittedWorldHash != receipt.Hash)
                throw new InvalidOperationException("Price evidence belongs to another close.");
            foreach (var row in local.Commodities)
            {
                rowCount++;
                Console.WriteLine($"LAB00B_LOCAL cycle={cycle} viewer=1 node={node.FineStrategicCellId.Value} item={row.Commodity.Value} produced_micro={row.ProducedMicro} demand_micro={row.DemandMicro} sold_micro={row.SoldMicro} received_micro={row.ReceivedMicro} price_micro={row.LocalPriceMicro?.ToString(CultureInfo.InvariantCulture) ?? "null"}");
            }
        }
        Console.WriteLine($"LAB00B_LOCAL_COUNT cycle={cycle} rows={rowCount} scope=human_current_presence");
    }
    var sorted = times.OrderBy(x => x).ToArray();
    Console.WriteLine($"LAB00B_SUMMARY closes={closes} median_host_ms={sorted[sorted.Length / 2]:F3} max_host_ms={sorted[^1]:F3} first_host_ms={times[0]:F3} final_hash={host.StateHash.HexDigest} samples=one_evolving_trajectory no_warmup=true");
    Console.WriteLine("RESULT=PASS_LAB00B_INTEGRATED_BASELINE");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex);
    Console.WriteLine("RESULT=FAIL_LAB00B_INTEGRATED_BASELINE");
    return 1;
}
#endif
