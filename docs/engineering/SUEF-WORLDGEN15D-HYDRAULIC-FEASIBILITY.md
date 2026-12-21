# WORLDGEN-15D — Hydraulic feasibility, not activation

## Recovery contract

User decision 2026-12-21: geological discontinuities have appreciable aesthetic/tactical value (waterfalls, canyons, sea cliffs), but must not endanger the playable baseline or be integrated at any cost. No cliff-specific smoothing; any future organic boundary treatment is map-wide. Work slowly and reversibly.

Immutable commit references and dedicated recovery branches, created before this experiment:
- WORLDGEN-14 end: c6dd4f806cfe2499265f974c0ac2c951a624d5b3 — checkpoint/suef-worldgen14-20261221 (before WORLDGEN-15)
- WORLDGEN-15C corrected/green: fba827c71943325240173c01f1245eabdd102aec — checkpoint/suef-pre-fault-integration-20261221 (before hydraulic experiments)

Both refs include prior stacked unmerged work. Do not merge, reset, rewrite, or delete them. No save or player changes in this PR. Revert strategy: abandon the experimental branch and create a new branch/worktree from the desired exact checkpoint, preserving all existing user work. This preserves repository code; it is not a backup of local uncommitted work or save files. Before future canonical activation, separately verify saved-game compatibility and preserve local saves.

## Existing contract and bounded alternative

The existing minimax flood and basin consolidation consume one floor per vertex and one maximum sill per edge (doubled raw units). The primary risk is collapsing the distinct incident bank heights into an artificial single hydraulic junction. Duplicating the entire graph is not a prerequisite to study this.

Try a detached lower-envelope channel: one potential floor at the lowest actual corner, sill equal to the highest point of the lower bank profile including between-sample intersections. No average, no extra arbitrary threshold, no new topology. Reuse the original FoundationFineSpillBasinDrainage without modifying it. Use same reference center elevations, sea datum (35% land target), land mask and fixed synthetic runoff/gradient allocation for both arms; this isolates channel geometry. Normal continuity reproduces exact existing floor/sill inputs. This is not actual hydrology after climate, volcanism, ocean connectivity, retention or erosion. An elevated bank can drain to a lower one in reality but this quotient loses perched routes and exact bank transfers; the current coast terminal can also bypass elevated coastal contact. No claim of waterfalls or navigability. A change in flows is not necessarily a defect; report extent.

Four matched cases G18/G48, compare conservation, downhill spill head, acyclic flow, disabled exact inputs, affected floors/sills/levels/flows, basin count, collapsed junctions, lower-bank switches and elevated coastal corners. Measure projection and solve times, not memory or production turn time. Use bounded diagnostic pass only. If the loss of information is significant, evaluate a sparse expanded junction graph with explicit vertical transfer edges locally and a compatibility adapter, not a wholesale rewrite. If that is disproportionate, stop and retain the visual/physical prototype. No canonical activation until water contact, basin storage, incision, source allocation, physical identity, renderer and logistics are consistent. No merge.
