# LAB-07D — Gate B measured scale evidence and decision (2026-12-11)

Operator log supplied in chat, checked out exact detached SHA 39d14fb4ea8a77e9c72f5ba9eb453bcbe1de0056, Windows 10.0.26300, .NET 10.0.13, 12 logical processors, Release, seed 20261013, three paired samples after one warmup. CPU model and RAM not independently reported in this log. One selected test passed, test run total 18.0003 s. Both CI workflows on same SHA green; focused job 149809231862, 111/111, 58.2692 s tests, 24 classes, zero extensive economic cases. Local opt-in actually executed both scales.

| Metric | G8/G48 | G12/G96 |
|---|---:|---:|
| Regions / physical tiles | 642 / 23042 | 1442 / 92162 |
| World generation ms | 2423.247 | 5274.069 |
| Board preparation ms | 334.297 | 1132.374 |
| Center preparation ms | 94.477 | 228.032 |
| Exploration fixture ms | 30.404 | 25.231 |
| Visited land / known | 2752 / 3219 | 10993 / 11994 |
| Known graph undirected edges | 7746 | 31928 |
| Graph preparation ms | 18.843 | 132.710 |
| Four separate queries median ms | 14.009 | 61.657 |
| Four routes, shared tree median ms | 5.002 | 6.376 |
| Separate query bytes | 15399408 | 64153840 |
| Shared tree bytes | 1979864 | 8482336 |
| Route effort sum / traversals | 250 / 163 | 416 / 304 |
| Distinct resources | 135 | 285 |
| Load projection + resource updates median ms | 0.844 | 1.700 |
| Resource update bytes | 402360 | 789272 |

Raw sample ms (repeated / shared / update): G48 14.009/4.953/0.814, 17.392/5.002/0.844, 12.775/5.125/1.097; G96 60.685/6.376/1.700, 68.793/11.374/1.711, 61.657/5.803/1.477. Setup allocated bytes G48 world 655486824, boards 132554816, centers 88315328, explore 3271968, graph 5709920; G96 world 2607081568, boards 489981656, centers 348521808, explore 12893280, graph 22511008. Current-thread cumulative allocations, not peak or live RAM. Setup single observations, not medians. All six measured route batches matched the existing categorical effort oracle. The small LAB05F cases also reproduced effort parity.

## Decision and limitations

Accept the tested terrestrial architecture as the principal LAB hypothesis. Prepared tree reuse saves about 2.80x / 9.67x query time and 87.1% / 86.8% query allocations for these batches; no cold-end-to-end speedup claim. G96 cold prepare+shared median ~139.086 ms vs 61.657 ms repeated. Approximate crossover under fixed measured costs is 3 batches at either scale, excluding invalidation and geometry, requiring unchanged graph and comparable queries. Do not regenerate geometric membership or a known graph per individual economic route. Prepare static incidence once for a world; investigate cache provenance and selective invalidation for actual topology/known access and changed weights, not unconditional reuse of stale paths. Existing event-driven economic recalculation preference retained. This screen does NOT demonstrate cache correctness under dynamic congestion/consolidation, differentiated capital, direction-dependent aquatic weights, fog changes or whole-world economic load. No performance target invented. Multiple-anchor hypothesis remains primary, center-to-center fallback.

Gate B terrestrial scale screen passed; broader integrated operational performance still open. Before LAB-08 obtain LAB-00 integrated baseline on immutable original checkpoint bb0f67060312eb4b8901ef22b3ed6e519020063f, not main. Use representative actual temporal close with recorded config and seed, timing distribution, memory, routes, population, prices, production and state/replay evidence. Existing synthetic fine-economic benchmark alone cannot satisfy this. Inspect a bounded representative workload and instrument only missing telemetry rather than run all expensive economic contracts. No repeat of G96 screen without a material architecture change. No activation, merge, cache implementation or CI policy change. This documentation-only increment does not require application regression, existing path filters remain unchanged.
