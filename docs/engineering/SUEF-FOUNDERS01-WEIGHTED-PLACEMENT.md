# FOUNDERS-01 — Weighted founder placement (opt-in)
 
Base CAMERA-UX-03 #1819, d9fd22c04eee1598d2aec7e45866feb84493dad8; user reported four checks green and 51/51 local/targeted tests accepted. WORKER-NAMES-01 remains suspended.

This gate implements the weighted opening distribution on the shared native/recomposed founder path, without changing the default opening, world generation, movement, trade, diplomacy, recipes or save format. An explicit distribution profile opts into agricultural-only founder candidates; the existing positive crop output, optional nutrition minimum, land-neighbor and region-incidence rules remain in force.

Reference: draw from all terrestrial cells (including barren or isolated land) using a seed-derived SplitMix64 finalizer. Choose the farthest eligible cell; discard all distances to the reference before inserting the first actual founder. The reference is not permanently forbidden as a future founder. Subsequent choices maximize minimum weighted shortest-path distance to existing founders, breaking ties by stronger crop output then stable tile ID.

Metric: strongest local natural crop quote per land tile; normalize against the mean positive land crop quote, in thousandths, with a floor of 50. Nonland cells use the marine coefficient. Every topology edge is one nominal geometric step in this initial experiment; edge weight is the arithmetic mean of endpoint weights plus an independent coast barrier for mixed land/nonland edges. The integral representation stores twice this value to avoid edge rounding. Lakes/nonland ice use the same water coefficient for now. These are placement distances only, not the economic or military travel costs. Incremental Dijkstra relaxes only paths that improve the existing nearest-founder field.

Candidate profiles (marine, coast barrier), in thousandths of the reference crop productivity:
- (25, 0), (125, 0), (250, 0), (500, 0), (1000, 0)
- (125, 500), (125, 1000)

No candidate has been calibrated or approved. FOUNDERS-02 will compare the same seeds and planet morphologies, including viable crop output, continental/island occupancy, coast distance, minimum founder separation and performance. More than one distribution style may be accepted if each has a distinct useful behavior. No premature production default or random style selection. The next gates are circular ordering and mandatory bilateral war, including extinction, persistence and small-roster cases.

Tests: synthetic graphs for reference discard, productive-space expansion, barren reference, eligibility, symmetry, coefficients and profile-sensitive placement; real native and recomposed bound founder paths in the existing CurrentParent geography fixture. Existing historical paths remain default. CI and local validation are not yet reported at commit time.

## CI admission correction

The initial PR head compiled successfully (zero errors) but all four workflows rejected the missing explicit head-commit CI plan before running tests. This correction supplies the required exact-head trailers against CAMERA-UX-03. Focused weighted-placement and recomposed geography tests plus cross-platform state hash are selected; Godot and depth diagnostics are explicitly skipped because this increment does not change the viewer, default opening or terrain generation. No test expectations or implementation are weakened.
