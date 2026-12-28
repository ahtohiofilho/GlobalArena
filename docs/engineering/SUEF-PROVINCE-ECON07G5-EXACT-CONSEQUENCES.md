# PROVINCE-ECON-07G5 — Exact consequence projection reuse

## Verified G4 baseline
PR #1979 exact head acde0014503dcd930d3c08eaa2e99122d4517b6e: 4/4 workflow checks, 34/34 focused tests, 12/12 canonical hash tests on each OS. Godot and depth intentionally skipped. Hybrid and multi-anchor each qualified all 15 consecutive closes; original coarse 3/7 attempts. No fallback. In the same CI run:

| Workers | Refined median ms | Hybrid median ms |
|---:|---:|---:|
|20|37.924|63.491|
|100|113.404|126.249|
|300|427.112|248.117|
|600|717.387|577.281|
|1000|1591.710|1495.281|

At 1000 workers hybrid: 152 routing domains vs 1107, 70 global searches vs 1000, 1000 bounded regional searches, 20000 price pools unchanged. Median managed allocation 794880984 vs 1030058704 bytes (22.8% reduction). Median total time reduction 6.1%; three samples include warmup and CI/GC variance. Hybrid water trade was positive in cycles 2 and 3, but much lower than refined; not allocation equivalence and not proof of optimal logistics. Regional water refinement remains open. Large population fixtures installed no generation; not a mature grid stress test.

Measured hybrid 1000-worker cycle 2: consequences 182891 us / 167932776 bytes; hybrid market 308451 us / 174565000 bytes; physical audit 135601 us / 93683000 bytes; shared global routing only 2764 us / 1036992 bytes (nested in market). Consequences cycle 3 586147 us / 168262872 bytes. The remaining major opportunity is exact reduction of allocations and repeated processing, not abandoning the one-ring rule or changing individual outcomes.

## Change
The existing consequence adapter independently projects the same realized material shares into normalized asset/commodity fractions twice: for surviving-capital transition and for sustainability/finance. Read finance once, reuse its validated material vector for the native loss calculation. The native capital audit continues to select installed assets and check exact demand, weights and inertia. All individual receipt shares, material rows, denominators, financial balances and loss equations remain. Fuel and electrical capital are excluded from both material projections as before; industrial operating electricity is excluded from material loss. If a future nonindustrial electrical share is present, keep the separate historical loss projection, because its input differs from finance. This is not a fallback market or relaxed validation. Existing standalone native Advance/ReadFinance calls stay intact for comparison; only the provincial adapter selects shared projection. Split consequence profiler into consumption and material/finance/loss stages. No digest change intended.

## Qualification
Compare independent historical projection versus shared on identical accepted receipt evidence, at 100–1000 workers in the existing detached land-only benchmark (freight divisor 10 only for that historical fixture, not the full coupled benchmark). Measure three paired repetitions; require every material and finance row and capital ledger entry/denominator/cycle to match exactly. Check actual installed productive capital with nonzero loss/carry, and actual industrial/grid fixtures against independent projection. Re-run strict three-arm coupled G96 original-rate ladder and prior civilian/investment/electrical tests; cross-platform hash validation enabled. No speed assertion. Further allocation reductions in consumption attribution, quote representation and physical audit require measurement. No new physical or economic rule, no live activation, no merge; CI pending, no local test run claimed.
