# PERF-03E3C — remove redundant rebuild allocations before broadening GPU residency

Base #1921 ae255513534423e14650781adca939161936f563: four workflows green. Matched three-anchor ocean replay across five real G96 cases:
- conventional 6889.86 ms, 815671808 cumulative managed bytes, 7007091 terrain vertices submitted;
- hybrid 6756.61 ms, 1133041616 cumulative managed bytes, 4976589 terrain vertices submitted.
Thus submissions fall 28.98%, but managed allocation rises 38.91%, and synchronous time improves only 1.93% in the aggregate. The fixed-order replay is not a hardware FPS benchmark. On the reported seed alone, elapsed 2740.16 -> 2559.91 ms, allocation 331650408 -> 449725744 bytes.

Canonical normal audit: 689112 submitted vertex occurrences across both anchors, three rejected under the 0.01 normal-distance tolerance (all in the shifted B/C/D windows). Maximum error 0.09714206; common exact canonical coefficient keys 58528, stable 55445. This is promising but not complete normal equivalence; window-dependent contributions still require explicit seam contracts.

## Decision and implementation

Do not immediately extend the GPU path to slopes given the mixed ROI. First remove recurring CPU allocations: reuse sector grouping lists from the previous active window, drop empty groups, compare contiguous payload spans without allocating an enumerator, and limit retained scratch capacity to twice the flat vertex budget (1.2 million slots; not bytes). On budget overflow use the complete conventional mesh. Clear scratch along with native-sector invalidation. No change to the existing ordered payload or native sector reuse decision.

For calibrated full scoped review, materialize site anchors only for actual disclosed active productive, industrial, generator, infrastructure endpoint or military tile consumers. Materialize bank-half paths only for active edge/electrical endpoints. Other scopes retain their original anchor coverage. Avoid creating a temporary generic site for scoped bank tiles where own-corner geometry replaces it. Skip military river-index construction when there are no projected military units. Preserve ground, water, vegetation and infrastructure behavior.

## Qualification

Repeat the existing matched replay and normal audit, retaining prior geometry, picking, coverage, shader and accepted-state gates. Require positive sector scratch reuse, retained scratch capacity within budget, and exact expected infrastructure/military figure scope at the end of each actual G96 replay. Log actual auxiliary site/half counts and scratch capacity. Compare managed allocation, synchronous time and submitted vertices against the #1921 baseline, without promising speedups or forcing timings to pass. Some fixtures may contain no active infrastructure; this does not replace separate normal gameplay asset tests.

This is a targeted reduction in rebuild overhead, not full persistent sloping terrain or elimination of CPU rebuilds. Retained scratch can increase resident memory; actual peak memory, hardware FPS and pixel-equivalence still need local evidence. No merge.
