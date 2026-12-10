# LAB-03G — Conservative flow replay (2026-12-10)

Base #1047 / 22bb8c8246212ab0a36c81cab1509434f746cdab: three green workflows, focused job 149122686551, 382 tests.

## Evidence and decision

LAB-03F gross baseline interface balances passed in all 12 scenarios. In the intermediate profile:

| Fine / seed | Lakes | Multiple outlets | Same-lake exit reentry | Unresolved contracted nodes |
|---|---:|---:|---:|---:|
| G48 / 20261012 | 10 | 1 | 0 | 0 |
| G96 / 20261012 | 24 | 16 | 2 | 1 |
| G48 / 20261013 | 8 | 5 | 1 | 2 |
| G96 / 20261013 | 7 | 7 | 1 | 1 |

Six of twelve scenarios had unresolved nodes after contraction (cycles or downstream dependencies). Do not collapse each spatial lake into a hydraulic node on the existing B.2 graph. Do not delete exits to force acyclicity. Discrete surface lakes and generation-time flow vertices are distinct concepts. This is a provisional design choice, not a claim that the original graph models mixing or lake hydraulics.

## Conservative replay

Retain all original B.2 directed edges and terminal identities. Reconstruct local runoff once per replay using the canonical original-land cell/edge/endpoint allocation including remainder and coastal contributions. Walk the original DAG in topological order. At each vertex, available = local + incoming; applied loss = min(available, explicitly requested loss); remaining = available - applied loss. Send remaining down the original edge or, at original coastal terminals, into the coastal ledger. Loss requests must be nonnegative integer runoff units at nonterminal vertices; reject unknown/terminal requests. Fail closed on cycles, mismatched source allocation, increased flow or total imbalance. No modification to existing drainage, no recursion through aggregated lake nodes.

The original-land source mask is deliberate: this is a replay, not a recomputation of runoff from newly activated lake surfaces. A zero-loss replay must match every original flow and the original coastal total exactly. All other cases conserve original source = applied loss + coastal residual and balance each vertex exactly, including reentry. No use of LAB-03D's dimensionally unvalidated loss proxy as water removed.

## Stress scenarios (not calibration)

For each of the twelve existing geometry cases, run (a) no demand, (b) demand equal to original local vertex contribution at proposed lake corners, (c) unbounded demand at those same vertices, limited by available runoff. These are mathematical comparison bounds, not suggested evaporation rates or claims of realistic lakes; (c) can extinguish downstream rivers. No new selected coefficients. Wetland losses, lake precipitation, lake surface exchange, storage, hydraulic mixing, spill activation, and physical loss calibration remain unresolved. Gross interface flows must not be summed as independent global sources.

Gate: exact zero replay, monotonic per-edge flows across the three cases, unchanged topology, vertex and aggregate conservation, local loss accounting against LAB-03F, full capture at selected vertices, invalid demand rejection, representative deterministic replay. Report coastal and applied-loss totals plus five existing cutoff sensitivities, with no selected cutoff. No local compilation performed; CI pending.

Next: use evidence to decide whether a dimensionally consistent loss law and surface/shore reconciliation are justified; visual review remains open. No activation, merge, economy, military, Godot, workflow or production changes. Integrated economic baseline remains due before LAB-08.
