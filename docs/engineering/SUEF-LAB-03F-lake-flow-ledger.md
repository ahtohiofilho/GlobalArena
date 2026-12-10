# LAB-03F — Lake interface flow ledger (2026-12-10)

Base #1046 / d7d33d8512f4f12f66e6cb82a02f9fc968e9e09e: all three workflows green; focused job 149088700657, 382 tests.

## LAB-03E evidence

Intermediate loss profile (500000), original land tile denominator:

| Fine / seed | LAB-03D proposals | LAB-03E lakes / wetlands | Refined share | Lake components / largest |
|---|---:|---:|---:|---:|
| G48 / 20261012 | 185 | 19 / 75 | 1.17% | 10 / 4 |
| G96 / 20261012 | 509 | 104 / 251 | 1.10% | 24 / 12 |
| G48 / 20261013 | 162 | 40 / 72 | 1.45% | 8 / 21 |
| G96 / 20261013 | 504 | 163 / 246 | 1.33% | 7 / 83 |

No cross-basin or original-water contact reported in all 12 scenarios. G96 seed 20261012 forest plain conversion fell from 142 to 107 of 2846 (3.76%), still above overall 1.10%. The G48/G96 total conversion share gap narrowed on both seeds at intermediate loss; two seeds are not enough to establish resolution invariance. No profile or river cutoff selected. Counts are tile counts, not physical area measurements.

## Baseline ledger, not retained water budget

For each edge-connected proposed lake, assign its physical corner vertices to that lake. A corner belonging to multiple components or an original terminal fails closed; these require explicit semantics rather than arbitrary attribution. Existing B.2 raw directed edges crossing this vertex set provide gross inlet/outlet flow. Internal edges cancel. Reconstruct local vertex runoff independently using the existing R243Q thermal runoff and canonical cell/edge/endpoint integer allocation. Verify exact gross incoming + local = gross outgoing per lake and sum of disjoint local contributions <= original total runoff. Gross flux may count the same water at multiple interfaces; it is not a planetary water budget.

Trace each exit along the original DAG to its next lake or original coastal terminal. Report direct same-lake reentry, inter-lake links, multiple outlets and unresolved nodes after Kahn processing (cycle members or nodes downstream of cycles). This tests whether collapsing each lake to one node is even a valid routing abstraction; do not resolve cycles by deleting arbitrary edges. All raw flows and terrain remain unchanged. Wetlands are not water nodes. Zero-flow edges are included in this topological audit; no materialization cutoff.

No subtraction of LAB-03D loss proxy from runoff: those quantities are not yet established as physically compatible. No actual evapotranspiration, storage, new lake outflow, diversion or authoritative graph contraction. Next gate: inspect reentry and multiple-outlet evidence, choose representation before a conserved post-retention candidate budget. Visual review remains open. No new numerical calibration, quotas, game rules, Godot, military, economy, production, workflows or merge.

## Validation

Reuse 12 scenarios. Verify exact balance, unique exit IDs, local runoff bound, owner vertex counts, lake identities, contact coverage, deterministic replay of one representative scenario, and immutable source. Report each lake and scenario summary. No local compilation; CI pending. Integrated economic baseline remains due before LAB-08.
