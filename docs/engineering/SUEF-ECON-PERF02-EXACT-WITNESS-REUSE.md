# ECON-PERF-02 — Exact chronological witness reuse

Base #1851 / 98c48c909e88b7c3ac782aae58c20ddb217bd09e: all four workflows successful, focused 6/6 (51801454588), Linux and Windows state hash passed (51801454585). Godot and depth explicitly skipped. Indexed and global reference arms matched all sales, exact route steps, financial accounts and physical history.

## Measured ECON-PERF-01 results

Matched frozen closes, five balanced timed repeats, median ms and cumulative thread allocation MB:

| Workload | Global reference ms | Indexed ms | Reference MB | Indexed MB |
|---|---:|---:|---:|---:|
| G48 300 natural |196.969|100.436|145.733|63.755|
| G48 300 installed |167.189|100.704|145.898|63.919|
| G96 300 natural |139.137|101.165|148.460|66.411|
| G96 300 installed |170.889|99.701|148.611|66.562|
| G96 600 expanded loaded |1015.245|791.527|899.554|549.840|

Loaded G96 demand visits and target slots 358200 -> 18727 (-94.77%); this is removed candidate enumeration, not fewer actual frontier searches (597 in each arm). Median close -22.04%, allocated bytes -38.88%. All 16966 sales and 293826880 goods micro identical, including international and mixed trade. Profiled search phase 580.564 -> 298.190 ms and 402.886 -> 159.240 MB in separate replays, with route audit still around 132 MB. Timing samples are noisy and not full-turn or peak-memory measures. No economic law changed. Retain exact native allocation and fixed provinces; provincial pricing/joint planning remain detached research.

## Increment

The exact frontier retains immutable winning labels with a single parent and all chronological price information. Previously every settled requested destination constructed a fresh list of step records, reversed it and retained its backing storage. Multiple requested destinations often have common predecessor labels; each repeated prefix carries identical arrival, cost, physical resource, capability and sea-distance evidence.

Add one nullable cached exact step to each search-local label. Only when reconstructing a winning route, lazily materialize its step and reuse the same immutable record for any later requested witness through that exact label. Count the winning path and fill an exact-sized array backward, expose a read-only collection in chronological order. The empty route remains empty. Do not share by tile ID or by cost: distinct labels reaching the same water node may carry different autonomy/arrival state, and must remain distinct. No cache across origins, searches, sellers, or turns. No changes to frontier transitions, dominance, search order, wide-money arithmetic, stationary stop semantics, route selection or independent audit. Each route retains its own ordered collection; only immutable step values are shared. Legacy non-exact reconstruction unchanged; all labels acquire one additional reference field, including unused labels. The extra field and two-pass walk may offset savings, so measure rather than assume benefit.

Keep old list materialization via internal referenceExactWitness option. Add a sixth matched mode fine_witness_reference (indexed targets, original reconstruction) to isolate this increment. fine_global_reference retains global enumeration with new witness representation; not the independent control for this increment. Six balanced rotations after warm-up, median average of middle pair, separate profiling. Verify exact indexed-reference equivalence of sales, quantities, costs, chronological steps, links, accounting and resource memory/history. New focused synthetic branching graph includes a wide money sum above UInt64, shared prefix and diverging suffix, source self-target, unreachable target, target-order reversal, reference equality only within one search and read-only result. Existing maritime tests and expanded actual loaded mixed-market fixture exercise naval routes; no new naval law or range restriction.

## Scope

Native default exact reconstruction changes; run focused synthetic, existing maritime autonomy, paired G48/G96 300 and loaded G96 600, economic close/consecutive civilian regressions and cross-platform state hash. Godot/depth skipped because no viewer or frontier algorithm change. New head not locally compiled or executed. No performance guarantee, gameplay approximation, border change, or merge. Retain the optimized form only if measured ROI supports it; if not, remove it or keep only direct exact-sized reconstruction. Subsequent work should target remaining search and physical audit costs without changing settlement.
