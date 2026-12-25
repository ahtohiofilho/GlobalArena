# ECON-PERF-01 — Exact known-market index and provincial research decision

Base #1850 / d81c36a452033cf94105ba1eaf9704e28bebb6f3: all four workflows successful, focused 4/4 (51800291674); other expensive scopes explicitly skipped.

## Loaded G96 decision evidence

600 workers, 20 owners, 597 physical lots, freight divisor 10. Canonical four-close post-opening median 961.130 ms (range 868.957–1022.081 ms). Expanded detached seller knowledge: 1088 -> 2441 unique tiles, 1100 -> 2532 seller-tile pairs. Hypothetical 40 ground crossings and 11 coastal assets; 6039 profiles. Two warm fine closes produced actual congestion/learning history. Same frozen loaded opening for all four balanced comparisons:

| Mode | Median ms | Median cumulative thread allocation MB | Delivery L1 micro vs fine |
|---|---:|---:|---:|
| Fine |990.189|905.465|0|
| Pooled |999.713|921.625|6240958|
| Order-only |989.917|920.930|13989048|
| Joint |1008.974|922.983|14460900|

All 293826880 goods micro conserved. Fine had 16966 sales, international goods 5534630, long terrestrial goods 87180397, mixed goods 9118815, road-using goods 73297202. Price keys reduce 12000 -> 1260 but physical search count stays 597. Separate profiled fine replay: search 414.601 ms / 402.888 MB, native marginal distribution 43.945 ms / 7.313 MB, route audit 128.862 ms / 134.532 MB, accounting 28.745 ms / 20.072 MB. Inclusive phases overlap; cumulative allocations are not RSS. First-stage consolidation is not targeting the main observed cost.

Three independent logistics-feedback closes from warm history: fine median 960.188 ms, pooled 966.071 ms, joint 1266.521 ms. All conserve goods and reconcile money. Joint buyer/tile/commodity redistribution (half L1 divided by sold goods) grows from 2.46% to 2.63%; pooled from 1.06% to 1.07%. Joint international volume remains nonzero but below fine in this run. Supply and demand fixed; not a mature economic trajectory. Timing sample counts small, ranges overlap and GC/runner conditions vary. No demonstrated consistent provincial computational advantage across G48, G96 300, G96 600 expanded. Recommendation: retain exact native economic allocator and fixed province identity, keep research modes detached rather than promote approximations. Provincial administration and presentation remain independent. No approval inferred for new gameplay architecture, no merge. A future mature workload or a genuine reduced routing model may warrant reopening this experiment.

## First exact optimization

In the exact native allocator, the existing FindKnownRoutes method already excludes unknown ground destinations before invoking the actual search, then returns null entries for them. Previously each productive origin still constructed a global target list, allocated null route-cache entries and iterated global same-commodity demand rows. Index the existing ordered demand rows once per productive seller using the very same frozen ground membership predicate, then use that seller/commodity index for both the union of requested targets per origin and per-lot buyers. Keep all known ground endpoints including those unreachable from a particular source; native route search still decides reachability. No change to frontier, tie-break, route rates, local reserve, cargo, price, lot sequence, settlement or shared resource audit. Explicitly reject unknown productive origins as before. No cross-turn caching, no distance restriction, no province-boundary criterion. Non-exact paths retain their existing global demand enumeration. The internal referenceGlobalTargets option restores previous enumeration for paired detached tests only; normal exact close uses the indexed path.

Extend matched scale audit with a fifth mode (fine_global_reference). One warm-up per mode, five cyclic timed rotations, separately profiled replay. Independently count global/known demand visits and target slots (counts of work candidates, not measured allocations), compare exact indexed and original global fine sale identities, prices, all monetary fields, chronological exact steps and physical links, demand totals, owner accounts, physical quotes, memory and references. Preserve other provincial experiments for comparison. Run existing baseline G48/G96 300 and expanded loaded G96 600, recomposed default economic close/consecutive civilian regressions and cross-platform state hash. Godot/depth skipped because no viewer/frontier algorithm changes. This increment touches the default native path; require exact equivalence before promotion. No timing guarantee or estimated speedup represented as measured. New head not locally compiled or executed. Fixed provinces, existing physical rights and commercial opportunities unchanged. No merge.
