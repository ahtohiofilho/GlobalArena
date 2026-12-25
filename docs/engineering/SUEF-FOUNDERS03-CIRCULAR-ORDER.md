# FOUNDERS-03 — Circular founder ordering, detached

Base #1821 / 92b617896e6e6eb2b6a3be37a222987d8a3d1fff: four green workflows (three explicit skips), 11/11 focused tests. All 168 founder calibration scenarios emitted and every tested site met the configured 1,000,000 minimum natural crop output. Each of the six worlds produced seven distinct ordered site sequences.

## Distribution evidence (means over six matched worlds, 24 founders)

| Marine / coast barrier (milli) | Occupied land components | Coastal founders | Mean steps to ocean | Mean minimum pair angle (degrees) | Mean minimum output / land mean |
|---|---:|---:|---:|---:|---:|
| 25 / 0 | 4.00 | 0.00 | 6.95 | 12.16 | 0.955 |
| 125 / 0 | 5.00 | 0.00 | 5.99 | 14.30 | 0.940 |
| 250 / 0 | 6.00 | 0.33 | 4.92 | 15.39 | 0.953 |
| 500 / 0 | 7.17 | 4.83 | 3.43 | 18.70 | 0.933 |
| 1000 / 0 | 9.33 | 15.00 | 1.70 | 23.72 | 0.888 |
| 125 / 500 | 4.67 | 0.17 | 5.87 | 14.99 | 0.924 |
| 125 / 1000 | 5.00 | 0.00 | 5.82 | 15.54 | 0.962 |

The marine coefficient alone spans markedly distinct continental/inland to island/coastal styles. Coast-barrier variants are less differentiated in these aggregate indicators; retain them as experimental comparators rather than introduce an additional production dimension prematurely. Recommend the 25, 250, 500 and 1000 zero-barrier profiles as representative candidates, with 125 as an optional intermediate. None is activated; visual/operator review and production profile admission remain distinct gates. Mean measured placement time for the entire 96-founder call was 22–46 ms depending on profile on CI Linux; no local hardware claim.

## Ring construction

Given a positive symmetric distance matrix, anchor the first founder, start with first two, then insert each successive founder into the interval minimizing change in the sum of squared distances, including wraparound. Stable first interval wins a tie. Optionally apply deterministic best-improvement 2-opt for at most N passes. This may alter the initial ordering but not the founding locations or identifiers. It minimizes a heuristic objective, not the exact traveling-salesman problem, worst edge, or all individual nearest-neighbor ranks. A two-member mathematical tour counts both directed traversal legs; future diplomacy must represent one bilateral war only. One member has no links.

Compare great-circle angle rounded to millidegrees and topology hop count including water. Neither is a gameplay travel quote; no turn-dependent movement or congestion enters this test. Use the seven original profiles on the six existing worlds and 7/24/48/96 founder prefixes (336 metric/scenario combinations). Measure objective before/after refinement, max/mean/min enemy angle, max/mean hops, baseline maximum angle in founder insertion order, and geographic rank of each mandatory neighbor. Emit GA_FOUNDER_RING and selected GA_FOUNDER_RING_ORDER lines. All rings must preserve the permutation and not worsen their chosen objective. BFS distances for the largest prefix are reused for smaller rosters.

No change to active game recipes, saves, diplomatic relationships, rendering, color/worker names or world generation. The ring remains a detached kernel helper until FOUNDERS-04 defines canonical diplomacy, elimination and persistence. Evaluate actual distance results before selecting the production ordering metric. CI pending, no merge.
