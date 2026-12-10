# LAB-03D — Retention terrain projection (2026-12-10)

Base #1044 / 1f76b2d97d7f9c3673e32b8f83808c93f141329c: 3 workflows / 4 jobs green (hash Windows 149059653577, Ubuntu 149059654067; R118 149059655224; focused 149059656187, 381/381).

| Fine / seed | Land | Whole exposure | Half-or-more exposure |
|---|---:|---:|---:|
| G48 / 20261012 | 8064 | 91 | 337 |
| G96 / 20261012 | 32256 | 546 | 1106 |
| G48 / 20261013 | 7702 | 145 | 301 |
| G96 / 20261013 | 30763 | 707 | 980 |

Example category exposure: G96 seed 20261012 forest plain 219/2846 (7.69%) at half-or-more, vs 3.43% of all land. No geometric exposure alone establishes wetness.

## Experimental projection, not activation

One level per retention component, based on its assigned >=half-corner candidate tiles. Reuse LAB-03C stable assignment. Local supply = B.2 outlet flow minus all incoming cross-component flows (including inflow from vertices outside retention components). This is conservative: omits imported water instead of double-counting upstream runoff. It does not model diversion, storage, evaporation, groundwater, residence time, or a conserved downstream balance after losses. Existing drainage remains untouched.

Floor proxy = twice the minimum candidate tile elevation. Loss proxy = sum over assigned candidates of B * (1 + max(0, temperatureRaw)/1000000), using integer arithmetic. Level = floor + (spill-floor) * localSupply/(localSupply+loss), rounded down. Depth = level - twice tile elevation. If depth <=0, leave original terrain. Whole corner coverage at potential spill level plus depth >=50000 (two-bank-sum raw units) proposes OpenWater or FrozenWater by existing water temperature threshold. Otherwise positive depth and >=half corner coverage proposes Wetland only if nonfrozen land and not mountain, respecting LAB-02C/02D precedence. No new terrain types. The actual coverage at the projected level is unknown; corner membership is only a geometric proxy. The sea-ice threshold is reused provisionally for inland ice, not a physical claim. No quotas, no category-specific supply or loss coefficients.

Compare B = 250000, 500000, 1000000; minimum lake depth held at 50000 to isolate sensitivity to loss. These values and the functional form are exploratory decisions, not selected production calibration or real units. No requirement that any specific number of lakes/wetlands emerge. Candidate selection may bias toward lower terrain; use per-category telemetry. No raw depth/flow modifiers in tactical rules.

## Gates
Four G48/G96 seed combinations reuse the LAB-03C fixtures. Tests check deterministic unique proposals, levels bounded by floor/spill, local supply sum not exceeding total liquid runoff, monotonic loss sensitivity, positive depth, whole coverage for water, discrete frozen/mountain precedence, source terrain and immutable world. Report actual candidate lake/wetland counts and residual category counts per profile. No local compile performed; CI pending.

The result is an isolated proposed terrain overlay, NOT a second authoritative surface. Do not feed it into gameplay or claim completed hydrology. Before activation, reconcile lake boundaries, inlet/outlet connectivity, edges with two land banks, geological vs surface elevation semantics and water accounting; choose calibrated profile after telemetry and visual review. River SVG review and cutoff remain pending. No changes to existing drainage, worldgen, military, economy, Godot, workflows or production. No merges. Integrated economic baseline remains due before LAB-08.
