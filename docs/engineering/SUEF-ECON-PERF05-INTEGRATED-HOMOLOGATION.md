# ECON-PERF-05 — Integrated exact economic performance gate

Base #1854 / bdec01ae339f7dc31c19a01dda60a3082f2c2b14: all four workflows successful; focused 14/14 (51804801423), Linux and Windows canonical state hash passed (51804801392). Godot and depth explicitly skipped. Exact route and independent receipt comparisons and tampered witness tests passed.

## Verified PERF-04 results

Matched detached closes, eight balanced samples. Median elapsed ms and cumulative current-thread allocation MB:

| Workload | Original audit ms | Optimized audit ms | Original MB | Optimized MB |
|---|---:|---:|---:|---:|
| G48 300 natural |72.001|71.236|60.913|53.673|
| G48 300 installed |72.706|75.040|61.040|53.729|
| G96 300 natural |77.326|79.832|63.792|56.342|
| G96 300 installed |83.016|78.623|63.911|56.392|
| G96 600 expanded loaded |692.784|703.062|522.823|482.354|

All exact economic outcomes, independent receipts and physical resource history equivalent. Loaded allocation reduction 40.469 MB (7.74%) across the entire detached close; isolated median wall time 1.48% slower with overlapping ranges. First route-audit instrumented replay 132.024 -> 111.789 MB, separate time 154.401 -> 117.840 ms; single profile not a robust latency conclusion. Both independent audits retained. Keep storage optimization for consistent allocation benefit provisionally, not a guaranteed speedup.

Latest canonical full-turn median after first publication (three turns, freight divisor 10, seed 104729, CI .NET 10.0.16 x64 four processors): G48 20 workers 25.651 ms, 100 workers 90.541 ms, 300 workers 408.974 ms; G96 300 workers 190.316 ms, 600 workers 623.502 ms. G96 geography preparation 22.869–23.104 s. These are observed current timings, not a matched before/after full-turn experiment or the user's local PC. Different generated geography and discovery mean G48/G96 timings are not a controlled resolution comparison.

## Integrated comparison

Add fine_full_reference to existing matched gate. This control switches off all four exact optimizations simultaneously (global target enumeration, original list witness, fresh frontier buffers, original audit storage), retaining the same frozen seller graph, input order, economic equations and native physical settlement. This reconstructs the pre-PERF-01 behaviors via explicit reference paths, not a checkout or timing of the historical executable. Keep independent single-ablation and detached provincial research modes. Nine warmups and nine balanced timed rotations, each mode occupying each ordinal once; separate phase replay. Report direct aggregate reference-versus-optimized median elapsed time and allocated bytes, do not add the individual speedup percentages or compare runners. Require identical sales, price, exact chronological routes, directed receipt steps, physical cargo loads, owner accounts and resource history. No numerical timing threshold or automatic promotion.

Record generation 0/1/2 GC counts during each timed close (process-wide events), post-close managed heap estimate and working-set snapshots before assertions, plus process-lifetime peak working set. All modes share the test process, its existing world, warm-up reference results, and GC history. The maximum observed snapshots are not a measured per-mode peak or evidence of lower peak RAM. Process-lifetime peak includes all tests run before the measurement. For a controlled comparison of peak memory one would need separate fresh processes for each mode on the same workload. No forced collections or tracing inside timed intervals.

In the loaded 600-worker scenario, run a fourth independent three-close trajectory using all four reference switches, starting from the exact same warm history as optimized fine. Each mode feeds its own accepted physical history into the next freeze. Compare every sale and chronological witness, market totals, accounts, quotes, memory and references at every turn. Existing provincial trajectories remain detached. Production/demand/stock/knowledge are fixed in this experiment; only logistics feedback evolves. Real full-turn performance remains separately reported by the canonical baseline, not a paired full-turn reference switch.

## Exit decision

No new production changes. Keep provinces fixed, native fine economic allocation, both independent audits, and existing gameplay rules. Do not enable provincial price or joint-source approximations. Run focused regression suite and cross-platform state hash as final gate, Godot/depth skipped as unrelated to test-only changes. If integrated results support ROI, recommend closing this optimization cycle rather than indefinitely refining small bottlenecks. Return to functional roadmap (paused naming grammar and later toponyms remain candidates, not implemented here). G96 600 fixture is one seed with permissive freight, hypothetical expanded discovery and capital; not a 1000-worker mature-world or user-PC performance certification. New head not locally compiled or executed. No merge.
