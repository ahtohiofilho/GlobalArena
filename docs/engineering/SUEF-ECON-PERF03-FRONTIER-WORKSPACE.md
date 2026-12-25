# ECON-PERF-03 — Exact frontier workspace reuse

Base #1852 / a19ce25c68207e9a8f4ee1ee99ec82e0d2acd773: all four workflows successful, focused 11/11 (51802448027), Linux and Windows state hash passed (51802447978). Godot and depth explicitly skipped.

## Observed ECON-PERF-02 results

Median detached close milliseconds and cumulative thread allocation MB, six balanced samples:

| Workload | Original indexed witness ms | Shared witness ms | Original MB | Shared MB |
|---|---:|---:|---:|---:|
| G48 300 natural |79.553|66.981|63.878|62.847|
| G48 300 installed |79.776|76.231|64.044|62.994|
| G96 300 natural |86.022|85.660|66.535|65.492|
| G96 300 installed |83.124|88.850|66.686|65.624|
| G96 600 expanded loaded |685.145|679.098|551.749|544.134|

All five exact matched arms retain identical physical/financial results. The isolated witness increment removes 7.615 MB (1.38%) cumulative allocation in the larger workload; wall-time difference only 0.88%, with overlapping ranges. One smaller arm slower. Retain this modest memory improvement for now; no robust standalone speedup claim. Same-run global-target reference (with new witness representation) 876.229 ms / 893.848 MB versus 679.098 ms / 544.134 MB. The global-target reference is not the pristine pre-PERF-01 implementation because subsequent witness reuse is also enabled there. Separate profiled replay: exact indexed search 277.847 ms and 153.778 MB, route audit 135.232 ms / 132.023 MB, 597 searches. Physical settlement remains exact.

## Increment

Each exact source search previously allocates new ground label dictionary, water state dictionary, per-search sea quote dictionary and priority queue. The frozen seller solver already services multiple productive origins. Retain one empty collection workspace per solver and lease it exclusively using atomic exchange; simultaneous or reentrant searches allocate independent workspaces. Return an empty workspace using compare-exchange in a finally block, including after exceptions. Clear all entries and queue items, including references to parent labels; no quote, label, route, stop, history, or economic result crosses search boundaries. No reuse across frozen seller solvers or turns. Each water dominance bucket is still independently allocated; returned routes and exact witnesses do not reference workspace collections. Legacy non-exact and fresh-reference searches use newly allocated buffers. Same algorithm, order, dominance, costs and witness materialization.

Retained capacity is bounded to 65536 combined collection slots per solver, measured using backing capacity, not element count or bytes. Oversized workspaces are discarded after use, not prevented from growing. This is an experimental memory retention budget, not a search limit or maximum peak RAM. Clearing retained arrays may have a CPU cost; retained empty capacity can increase live memory even if cumulative allocated bytes decline. No claimed speedup before comparison.

## Validation

Add fine_workspace_reference with fresh buffers but indexed targets and shared witness representation to isolate this change; existing reference modes retain the newer workspace behavior. Seven balanced rotations after warm-up, separate profiling, identical sales, chronological exact steps, owner accounts and physical history required. Existing 300/600 worker scenarios, mixed routes, maritime regressions and cross-platform hash. Synthetic test alternates origins and directional prices, verifies unreachable/self targets, injects an interruption during search and retries, checks empty and invalid endpoints, compares repeated and concurrent callers against fresh workspace with exact step and search-counter equality. Existing prefix immutability and wide-money regression retained. No performance assertion. New head not compiled or executed locally. Fixed provinces, no balance or routing law changes, no merge. Next review actual allocation and timing ROI before physical route audit optimization.
