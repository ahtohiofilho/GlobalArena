# WORLDGEN-HOLDOUT-01 — Independent final-geography validation

Base #1563 exact head 109e8f7ce4ae2bd229a72f5f503071232a94ee95: all four workflows green (4/4 focused; Godot smoke; depth/hash explicitly skipped). User reports the new visual result passed very well. Treat 8/16/32M as accepted visual calibration; no further tuning at this gate.

Matched calibration witnesses, 4/8/16M versus 8/16/32M:

| Seed | Canonical reaches | Ocean mouth edges | Lake inlet edges | Junction branches |
|---|---:|---:|---:|---:|
|123456789|1130 / 700|25 / 17|34 / 20|27 / 6|
|20261013|1322 / 750|36 / 19|18 / 10|29 / 6|
|104729|330 / 132|14 / 6|12 / 6|5 / 1|
|4294967291|1330 / 948|29 / 17|15 / 6|25 / 17|
|Total|4112 / 2530|104 / 59|79 / 42|86 / 30|

The exact 16 holdout seeds from WORLDGEN-AUDIT-01 are reused without alteration. One final G48 preparation per seed; reuse the identical physical source to compare the older selection thresholds. No production or viewer changes. Verify raw and residual water conservation, basin balance, identical physical terrain, lake geometry and effective moisture, principal-ocean connectivity, canonical selection threshold and subset contracts, and physical signature. Record latitude-normalized mountain counts, frozen land, relief and crossing quantiles, ocean components, retained inland water, lake tile counts, one-tile components, large-supply one-tile basins with overflow, canonical reaches/mouth edges/junctions, runoff, losses, effective moisture and preparation timing.

Descriptive metrics are not quotas. No required river count, mountain distribution, lake size or visual quality assertion; worlds can legitimately be dry. Counts are graph elements, not named river systems or physical SI measurements. An overflow basin with a single mapped lake tile is not necessarily a terminal lake. No post-hoc seed exclusion or adjustment based on the holdout. If a physical contract fails, diagnose before changing code. Finite-outlet connected expansion is still experimental, not integrated into the final candidate; evaporation has a warm-climate plateau. These remain explicit limitations rather than hidden acceptance claims.

This is a test-only increment. Run focused independent panel, skip Godot/depth/hash because no runtime or renderer changed. The next decision gate is review of actual holdout results and transition to LOGISTICS-PHYSICAL-01 if no blocking physical regression is found. No merge.
