# PROVINCE-ECON-01 — Fine-first baseline and provincial research admission

Base #1838 / 697bf19a1c7d486b7ce32139beeee7e804aeb28c: 24/24 focused lexical tests, four successful workflows. Preserve NAMES-01; pause NAMES-02 until spatial economic direction is evaluated. No merge.

## Product direction (operator, 2026-12-25)

Restore the province as a genuine economic scale, not a cosmetic aggregation. Production, people, geography, installed assets and physical movement remain detailed. Most commerce beyond approximately two or three tactical steps should depend economically on substantial, expensive infrastructure. This is a scale and economic tendency, not a prohibition on longer unbuilt routes, a fixed maximum distance, or a hard volume cutoff. Do not introduce a new tariff, price formula, movement law, mandatory transport mode or infrastructure balance coefficient in this baseline.

Candidate architecture has two complementary route families using the same cost, admission, capacity and congestion contracts:
1. Main network of derived logistics anchors and transit interfaces, supported by established infrastructure and effective geography. Multiple anchors where justified; no universal one-anchor assumption, no mandatory physical central-market building. Compact provincial subgraphs preserve actual path witnesses, resource sharing, direction, access/knowledge, ports, bottlenecks and relevant maritime autonomy.
2. Short-range direct access between productive/consuming nodes and neighboring areas, independent of the provincial boundary and independent of whether they access the main network. A bounded local exploration (initial trial radius 2–3 physical edges, not a law of commerce), with sparse longer exceptions admitted where economically meaningful. Parallel paths can carry significant flows when actual cost, capacity and demand justify it; no arbitrary per-route volume quota or automatic prohibition on a naturally cheap route. Preserve shared resource load so shortcut and main network cannot double-count capacity. No exhaustive global search for every possible local OD pair; test adaptive extension and fallback before making an approximation canonical.

Province identity stable initially; geographical adjustment and dynamic economic catchments are separate experimental choices, not approved border mutations. Never create trade connectivity merely because two nodes share a province. Reuse existing ADR-002 and ADR-053 principles and current accepted economic laws. Compare A: current fine-first, B: same fine markets with hierarchical logistics, C: provincial market aggregation plus hierarchical logistics, with direct local exceptions. B must match A's reachability, costs and relevant witnesses on controlled cases before evaluating approximation; C is a different spatial market model and must satisfy conservation, accounting, geography, and owner/worker attribution rather than a false promise of identical outcomes.

## First implementation: baseline only

New focused test creates the actual calibrated/conserved-lake recomposed civilian provider, a fixed 20-owner roster and G12 provincial partition. CurrentParent seed 104729, 35% target land, physical G48 by default. Use actual weighted founder placement and a deterministic laboratory census at positive-output land; for larger workloads expand around each founder by land BFS, reserve one worker per tile, use actual production quotes and alternate agricultural, forestry and stone work where viable. If the land component cannot supply enough sites, explicitly count detached fallback settlements. Larger counts are nested subsets of the same generated census for a given run. Neutral diplomacy, no construction, no population purchase, no military, no AI planning or viewer. No simulated growth history or full-map knowledge; one-ring actual scout observations. The controlled 20/100/300-worker initial census isolates economic close costs, but is not a mature commercial economy and may have little long-haul trade. A later fixture must add real established infrastructure, loaded corridors and evolved visibility, plus AI-inclusive turn measurement. Do not infer whole-game latency or scalable maritime commerce from this baseline.

Default focused CI: physical G48, 20 owners x 1 worker, two real consecutive accepted closes, plus matched replay of the second with existing diagnostic counters. Explicit scale opt-in: G48 or G96 with G12 fixed; 20 x 1, 5, 15; four consecutive closes each, first separated as opening, three subsequent timed samples, then repeat final prior with profiling. Timed windows exclude validation/logging and explicit counters; include actual publication/forking, not world preparation or census setup. Record individual elapsed microseconds, current-thread allocations (not peak RSS), managed heap approximation, GC counts, actual workers, occupied provinces, known tiles, supply lots, demand lines, sales, remote and interprovincial goods, freight/credits, and route search counters/phase inclusive time separately. Do not sum inclusive phases. No timing-based pass/fail threshold; verify actual production/sale conservation, treasury revision, same census, immutable source, and repeat hash. Cross-resolution geography is regenerated, not exact physical equivalence; compare observed scaling with separate within-resolution workloads. No timing or hash claims until execution is verified.

## Run locally after focused CI

From a clean worktree on the diagnostic branch, with installed SDK and no Godot session required:

```powershell
$env:GA_SUEF_PROVINCE_SCALE = '1'
try {
    foreach ($resolution in @('48','96')) {
        $env:GA_SUEF_PROVINCE_PHYSICAL = $resolution
        dotnet test GlobalArena.Tests/GlobalArena.Tests.csproj -c Release --filter 'FullyQualifiedName~SuefProvinceEconomicBaselineTests' --logger 'console;verbosity=detailed' 2>&1 | Tee-Object -FilePath "province-econ-G$resolution.log"
        if ($LASTEXITCODE -ne 0) { throw "Province economic baseline failed at G$resolution" }
    }
} finally {
    Remove-Item Env:GA_SUEF_PROVINCE_SCALE,Env:GA_SUEF_PROVINCE_PHYSICAL -ErrorAction SilentlyContinue
}
```

Record exact commit, hardware and .NET version. Keep GA_PROVINCE_BASE rows. Do not modify game defaults, save format, simulation, renderer or names. Focused CI executes only the small actual-close fixture, not full opt-in scale. No architectural replacement; no new benchmark workflow; no merge. Next gate: inspect timings and build a mature infrastructure / parallel local-trade workload before changing the routing representation.
