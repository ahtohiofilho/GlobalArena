# Gate B — LAB-07D opt-in scale screen (2026-12-11)

Base #1068 / 7ea08eef6509c9948278b0ac7e0f03813c091955. All three workflows green. Focused job 149803210989: 111/111, 62.916s test execution, approximately 139s complete; 24 classes, zero extensive economic cases. LAB07C five finite and seven memory keys; sea and mouth load 17, residual ground 763158, river/sea 770270, idle sea 827703; additive quote 119079 + 65610 = 184689. No production calibration.

## Gate B scale evidence, not full economy

Explicit opt-in extension of existing LAB test; normal CI keeps all existing assertions and does NOT generate G96 or execute extra benchmark. Same seed 20261013, retention and default resolution-scaled river cutoff; reuse ordinary G8/G48 generated world and full board references, generate G12/G96 once only on opt-in. Record worldgen, all-region positive-area incidence and center preparation separately. Deterministically identify largest terrestrial component, explore by actual scout steps on a DFS spanning tree and prepare known finite symmetric graph. This stress fixture is not starting-player visibility or actual route demand. Select five reached regional centers by ID quantile (four destinations from one origin); compare current four separate known-route queries with one shared shortest-path tree over prepared graph, verify equal physical effort and valid endpoints. No production optimizer. One warmup and three measured pairs, record individual timings and current-thread allocations. Measure actual ground route load projection, existing congestion and consolidation update together on synthetic cargo and reference numbers; no aquatic scale or whole-turn claim. Report graph/known size, visited tiles, route effort and traversals, distinct resources, time, cumulative allocations. Setup timing is one observation, not a median or live memory; shared query excludes graph preparation (reported separately). No arbitrary acceptance thresholds.

## Run once on operator reference hardware, after this PR CI is green

From a clean dedicated worktree on this branch, with the same local .NET SDK/hardware as the baseline:

```powershell
$env:GA_SUEF_GATE_B_SCALE = '1'
try {
    dotnet test GlobalArena.Tests/GlobalArena.Tests.csproj -c Release --filter 'FullyQualifiedName~FoundationSuefLab04AMovementExplorationTests.ScoutExploresPhysicalTilesAndCrossesRegionalBoardsWithoutTeleportation' --logger 'console;verbosity=detailed' 2>&1 | Tee-Object -FilePath gate-b-scale.log
    if ($LASTEXITCODE -ne 0) { throw "Gate B scale screen failed" }
} finally {
    Remove-Item Env:GA_SUEF_GATE_B_SCALE -ErrorAction SilentlyContinue
}
```

Record git rev-parse HEAD and hardware (CPU/RAM), retain GATEB rows, do not extrapolate synthetic ground-only timings to whole economic turns. Integrated baseline at original LAB-00 checkpoint still required before LAB-08 (real turns, population, prices, production, routes and memory); existing fine economic cycle harness is synthetic and insufficient by itself. No benchmark result claimed until executed. Gate B remains open. No extra daily CI stress run.

## CI preflight

Existing test class and documentation only, no app/workflow edits, no broad authorization, no added ordinary test case or world generation. Expect 24-class floor plus actual test consumers. CI compiles optional code and runs existing G48 contract; it does not certify opt-in execution. No local C# compilation/execution available from connector. Draft, no merge.
