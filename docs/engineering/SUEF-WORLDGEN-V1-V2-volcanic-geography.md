# WORLDGEN-V1/V2 — Volcanic geography

Base: ENERGY-07 (#1427), CI green. One functional increment, opt-in recipe 8; no changes to the historical default geography.

The existing independent-scale relief remains the baseline (folding abstraction). Generate 2–5 winding belts (9–18 foci each), 2–6 hotspot chains (3–7 each, ordered age) and 3–12 isolated foci on the sphere. Counts, coordinates and sizes do not depend on resolution, surface or civilization. Age index controls growth to maturity then erosion; heat declines separately. Project compact uplift, localized subsidence rings and broad geothermal envelopes once, before climate, sea percentile, terrain, drainage and retention. All arithmetic in the volcanic kernel after center quantization is integer; clipping preserves the legacy elevation domain. No forced islands, ocean-only foci, volume compensation or minerals redistribution. Depression rings are not a simulation of subduction trenches.

Enable **Volcanic geography (experimental)** on the existing electrical preview's new-game setup. Recipe 8 binds both volcanic field and final physical geography in the SUEF digest; recipe 7 remains reconstructible. Both use the existing electrical save slot and accepted/pending-order encoding; replacing the slot is still explicit. Electricity performance itself is unchanged; geothermal field is not yet applied to generation. No eruptions, tectonics or per-turn weather.

Validation: bounded seed-stable foci/chain ages; actual G48 seeds 20261013/20261014 compare baseline, final relief and independent heat, verify runoff and identity; new-game recipe save after one accepted turn and restore; existing physical composition and selected electrical contracts; Godot electrical regression. Focused CI uploads actual fine-cell diagnostic SVGs (original, volcanic terrain with focus markers, geothermal). Red: belt; yellow: hotspot; white: isolated. The maps are point-sampled review views, not the final game renderer.

Initial counts, amplitude, radius, heat, and subsidence are calibration candidates. Visual review must precede adoption or generation efficiency tuning. No full-suite run or merge.
