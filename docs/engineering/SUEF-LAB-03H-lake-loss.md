# LAB-03H — Climate-sensitive lake loss (2026-12-10)

Base #1048 / 0af58e9be00a0637a8718c1602b621aa24b3065c: three green workflows, focused job 149140152917, 382 tests. Exact zero-loss replay and all conservative stress cases passed.

| Fine / seed (intermediate geometry) | Local-loss stress / total | Full-capture stress / total |
|---|---:|---:|
| G48 / 20261012 | 0.84% | 6.23% |
| G96 / 20261012 | 0.88% | 8.57% |
| G48 / 20261013 | 0.91% | 4.45% |
| G96 / 20261013 | 0.79% | 2.77% |

## Candidate loss law

Keep each LAB-03E discrete footprint fixed. For each proposed OpenWater tile, request floor(C * thermal / Scale) runoff units, where thermal is the existing R243Q liquid response evaluated at full moisture (Scale). This reuses a monotone normalized temperature response as a proxy, not a physically validated evaporation law. C is a maximum demand in runoff units per tile, independent of the LAB-03D geometry loss proxy. Compare C = 0, 250000, 500000, 1000000; no coefficient selected. FrozenWater requests zero provisionally (no sublimation model); wetlands and original ocean are excluded. Tile count is an area proxy, not exact spherical area. Runoff and demand both scale by tile count in this experiment; resolution invariance remains unproven.

Split each tile's demand among its corners in canonical vertex ID order, preserving integer remainder exactly. Shared vertices sum demands once per incident tile. Apply LAB-03G bounded requests to the original vertex DAG. Requested = applied + unmet; original runoff = applied + coastal residual. No added source, no graph contraction or routing mutation.

The surface geometry is NOT recomputed from residual flow. Unmet demand is diagnostic; it may indicate incompatible geometry, spatial allocation, or an excessive coefficient. Do not claim lake equilibrium, realistic evaporation or physical mixing. The original-land runoff mask remains unchanged. Wetland exchange, lake precipitation, spill activation, water balance feedback and shore semantics remain open. No gameplay modifiers or continuous tactical terrain.

## Gate

12 geometry scenarios x 4 demand coefficients, including zero. Check monotonic thermal response, exact per-tile and vertex allocation, frozen-water exclusion, conservation, zero baseline, monotonic per-edge residual, deterministic replay of a representative case and invalid rate rejection. Report requested/applied/unmet demand, capped vertices, original runoff, coastal residual and five existing river cutoffs. No local compilation performed; CI pending.

Next: inspect unmet-demand and river impact before selecting or rejecting the loss law; reconcile shore/river presentation and perform visual review. Avoid activating an inconsistent surface or tuning toward quotas. No merge, production, Godot, economy, military or workflow changes. Integrated economic baseline remains due before LAB-08.
