# AGRICULTURAL-PALETTE-02 — Empirical visual band calibration

Base #1578 exact head f6fcf7b0ac39c4f12d4f1b58a017e3e0e6928aae: four CI gates green, 43/43 focused tests, actual Godot relief/player and military visual checks passed. Depth and cross-platform wrappers explicitly skipped.

## Observed snow-free ordinary land (tile counts)

Order: desert, semi-arid, fields, forest. Excludes wetland and snow overrides; counts are not area-weighted. G48 current sparse-river profile.

| Seed | Total | Pre-agricultural palette | Initial agricultural palette |
|---|---:|---|---|
| 20261012 | 4353 | 772,820,1055,1706 | 521,1725,1737,370 |
| 20261013 | 6894 | 752,1279,1984,2879 | 493,2843,2613,945 |
| 20261014 | 5948 | 826,1161,1376,2585 | 640,2280,2144,884 |
| 20261015 | 5964 | 217,908,1594,3245 | 141,2054,2285,1484 |

The first agricultural palette reduced forest dominance but left the semi-arid/fields classes dominant and desert scarce. Adjust the dry-side desert yield ceiling from 25% to 40% (effective moisture <=304762 micro), the fields yield floor from 85% to 90% (566667–766667 micro inclusive). Wet-side lower yield remains forest. Retain the existing four colors and tree counts; interpolate with the same class constants, midpoint of dry-side yield interval and forest anchor at 75% yield. No physical or economic curve is changed.

Estimated shares using uniform interpolation within observed 5%-moisture bins (not exact new-run measurements):

| Seed | Desert | Semi-arid | Fields | Forest |
|---|---:|---:|---:|---:|
| 20261012 | 22.6% | 34.6% | 29.9% | 13.0% |
| 20261013 | 14.8% | 39.6% | 28.6% | 17.1% |
| 20261014 | 16.9% | 36.6% | 26.9% | 19.6% |
| 20261015 | 5.7% | 36.4% | 28.4% | 29.4% |

The naturally wetter fourth seed remains less desert-like: no forced quantiles or per-seed reclassification. Native tests compare exact new counts to the initial thresholds on each reference seed and require a smaller maximum class, with all four represented. This is a fixture regression, not a universal distribution constraint. Exact arithmetic boundary tests and Godot smooth transition smoke are updated. Pending CI and visual evaluation; no merge. Resume naval position work after this visual increment is validated.
