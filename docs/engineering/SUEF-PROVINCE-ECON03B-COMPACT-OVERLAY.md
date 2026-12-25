# PROVINCE-ECON-03B — Compact exact ground overlay and scaling

Base #1841 / b6167150e5c96ac050f9b9d6b2743b72bcd9bf42: four successful workflows, focused 4/4 (run 51790473170). Other scopes explicitly skipped. Real G48/G12 12-region patch: 201 physical nodes, 948 directed physical arcs, 106 retained terminals, 234 directed interprovincial arcs, 1,000 local shortcuts and 2,700 cached physical link references. All 144 anchor pairs reachable and equal in cost to existing fine route provider. Overlay setup 574 us, existing provider batch 7,625 us, cold overlay batch 15,123 us, repeated overlay batch 3,133 us. Single exploratory sample, different implementations/result representations, no measured economic-turn speedup. Retaining every boundary interface can increase arc density; the cold cost is material.

## Increment

Keep the exact terrestrial interface and original physical edge identities. Compare four modes on identical directed additive quotes and query batches:
- Fine: direct physical search with the same wide cost and reconstructed-link result representation as the experimental overlay.
- Eager: exact overlay with explicit full path witnesses in its lazy per-source shortcut cache.
- Compact: exact overlay with shared local predecessor trees and lazy witness reconstruction.
- Bounded: compact overlay with deterministic FIFO retention of at most 32 local source trees. In-flight global search predecessors retain the references needed for exact unpacking even after eviction.

All query modes now stop once all requested targets have been settled, unless some remain unreachable; local cached trees still cover every reachable internal terminal. Same positive monetary weights, same boundary arcs, no approximate distance or trade radius, no invented connections. The compact mode reduces duplicated path storage, not necessarily total retained bytes or elapsed time. The bounded cache limits retained source count, not live in-flight trees or peak memory. FIFO 32 is an experimental setting, not a production default.

## Scaling and validation

Five focused tests: existing four exactness/resource tests and one new adversarial eviction/reconstruction case with a one-source budget. Real terrain case prepares G48/G12 once and tests nested patches of 12 and 48 primary provinces, all ordered pairs of one deterministic query anchor per province. Existing fine provider remains the independent cost/reachability oracle; every reconstructed route must be physically continuous with original directed cost and link identities. Compare compact/bounded witnesses with the eager overlay, including repeated cold/warm results. Equal-cost route choice need not match the existing provider; canonical market equivalence is not certified. Explicitly revealed diagnostic patches, not a simulated player territory or a mature market. No installed capital on the real patch; synthetic tests retain infrastructure and natural alternatives.

For each representation record setup time and allocation, one cold and two repeated query batches, current-thread allocated bytes, cached source/shortcut counts, explicit witness references, retained tree nodes and predecessors, FIFO evictions and settled-node counters. Counter totals are cumulative within each variant. Repeated batch mean is not a steady-state percentile. Fixed-order microbenchmark on shared CI hardware with no timing assertions; JIT/GC/order can affect the timings. Compare equal representations in the four experimental modes rather than treat the existing provider's separate measurement as a rigorous speedup estimate. Full G96 is explicit opt-in:

```powershell
$env:GA_SUEF_PROVINCE_OVERLAY_PHYSICAL = '96'
try {
    dotnet test GlobalArena.Tests/GlobalArena.Tests.csproj -c Release --filter 'FullyQualifiedName~SuefProvinceGroundOverlayTests' --logger 'console;verbosity=detailed'
    if ($LASTEXITCODE -ne 0) { throw 'Province overlay experiment failed' }
} finally {
    Remove-Item Env:GA_SUEF_PROVINCE_OVERLAY_PHYSICAL -ErrorAction SilentlyContinue
}
```

Default focused CI uses G48; G96 regenerates geography, not an identical physical graph at a larger resolution. Measure before selecting any cache policy or sparse-anchor approximation. Next gate: examine cold cost and density, evaluate infrastructure-first sparse overlay plus short natural cross-province paths with exact fallback and report approximation risk. No production source changes, economic calibration, market aggregation, maritime autonomy, save/hash changes, viewer or merge. This increment has not yet been executed or locally compiled; CI must establish results.
