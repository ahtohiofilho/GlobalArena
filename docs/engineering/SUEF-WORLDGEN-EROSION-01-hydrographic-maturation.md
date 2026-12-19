# WORLDGEN-EROSION-01 — Bounded hydrographic maturation

Base #1554 exact head green: 29 focused tests, Godot smoke wrapper green; depth/hash skipped. Actual equilibrium comparisons:

| Seed | Lake tiles | Lake components | Reaches | Lake loss raw | Coastal runoff raw |
|---|---|---|---|---|---|
| 123456789 | 83/106 | 27/29 | 1077/1028 | 29489109/82245384 | 3323278129/3270521854 |
| 20261013 | 28/28 | 10/10 | 1293/1293 | 14000000/24894167 | 3528958283/3518064116 |
| 104729 | 58/63 | 11/13 | 293/287 | 15996920/30729813 | 2280297530/2265564637 |
| 4294967291 | 55/59 | 24/25 | 1299/1293 | 24987614/45128178 | 2967568309/2947427745 |

Equilibrium increased retained-water area in three witnesses and did not reduce it in any. On 123456789 the newly visible western inland lake is consistent with the revised supply/footprint rules; screenshot alone does not identify its basin. Almost all modeled eligible basins overflow at some raw flow (186 of 188 balance rows across four seeds; one closed, one dry). This is not equivalent to 186 visible lakes or navigable ocean connections. No further cutoff or climate tuning.

## Candidate

New opt-in DenseMicroReliefMatured retains DenseMicroReliefEquilibrium as the exact matched control. Compute preliminary balance once. Assign a deterministic uniform effective maturity in [0,1] by original coastal drainage terminal (independent seed domain); all basin outlets with that terminal share age. This is a geological exposure proxy, not years or an independent age per reach. For each basin with positive area, storage and residual overflow, use all residual discharge, including nonmaterialized channels. Available incision head is outlet crest minus downstream escape level, bounded above the sea datum. The effective gradient uses this head over outlet angular length (normalized to reference G48 edge length). Candidate depth = min(head, floor(K * maturity * sqrt(normalized discharge) * normalized gradient)), K=250000 raw. Flow normalization is reference tile-equivalent runoff, not a river cutoff. Only one exploratory global coefficient, not yet calibrated.

Apply each incision to the actual shared procedural field: compact smooth notch with full weight over all outlet edge samples, falling to zero at 1.5 times midpoint-to-endpoint chord radius. Overlaps use max lowering, not summed cuts. Each notch is individually bounded by its original downstream escape level and sea+1; neighboring notches can overlap. All original submerged samples and land/sea sign preserved. Resample centers, corners and boundary positions together, recompose temperature, terrain, raw runoff allocation and drainage, then solve final equilibrium and canonical river mask. The volcanic field and geothermal potential remain geological inputs. No recurring cost per turn. No added water, arbitrary lake deletion, extra mesh or renderer exaggeration. Tag physical signature with EROSION1 and incision rows.

Limitations: one local pass on the selected outlet cannot guarantee lower final spill levels where another sill remains, nor monotonic lake count/area or coastal export after global rerouting. The initial effective head is an escape-level difference, not measured water-surface slope. No sediment transport, resistance-specific lithology, nested-basin reconstruction or calibrated real-world units. Existing sampled hydrological balance approximations remain. Re-running the whole procedural field adds worldgen cost, to be measured. No numerical acceptance claim until CI and visual comparison.

## Gate

Four matched G48 seeds, log cut count and depth, changed centers/vertices/boundaries, old/new lake footprints, components, rivers, runoff, ocean export, storage and preparation time. Verify monotone sample lowering bounded by max cut, each selected crest actually lowered, coast and volcanic projection unchanged, same kernel authority and conservation, exact identity and cartography, two native turns. Keep earlier equilibrium tests and physical calibration regressions. General Godot smoke only; no claim of complete mature-mode viewer coverage or Intel UHD benchmark. No merge.

Next: inspect exact-head CI and actual outcomes; if material benefit is absent, investigate remaining sills rather than force lake count. Independent 16-seed validation after candidate decision, effective moisture and approved physical logistics. Avoid indefinite visual tuning.
