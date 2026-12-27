# PERF-03C — bounded resident pan and bearing reuse

Base #1915 6d393046a71c7b789920a6033f99f79d5f2eff29: four workflows passed. Across 875 paired picking rays, exact triangle tests decreased from 57,454,775 to 41,010; indexed elapsed 56.361 ms versus exhaustive 5367.149 ms in CI. Picking parity passed. These timings are not local FPS.

## Decision
Before introducing a full sector cache, qualify a less invasive extension of resident mesh reuse in calibrated full review. Extend permitted displacement from 2 to 4 resident tile-width units (about 2.63 degrees at G96), and remove the fixed five-degree bearing veto for this scope only. Preserve the existing signed-height frustum guard against the actual original resident rectangle and the two-unit boundary margin. Other view paths retain their existing limits. The guard may still require rebuilding at low zoom, near a window boundary, or after moving farther; do not increase mesh size to force reuse. Tangent-plane distortion remains bounded but needs visual confirmation. The change neither implements chunks nor guarantees that rebuilds are halved.

## Local benchmark provenance
Operator reported changing launcher Ambiente only for the latest performance battery, unlike earlier visual inspections. Earlier samples must not be treated as a controlled A/B against this battery. GA_PERF_CONTEXT records seed, profile, model, civilization count, founder style, physical/regional resolution and calibration flag per measurement. Preserve comparable source, environment, camera path, zoom, viewport and vegetation settings on retest.

## Gate
Retain all previous G96 coverage, atlas, picking and zoom contracts. Add seven camera-only updates from a wide resident anchor at close zoom: four successive pans up to .036 radians, return, rotate 15 degrees and restore. Require no mesh rebuilds, then require exactly one rebuild on a .08 radian distant focus. Eight configurations x 25 rays per actual case; five cases give 1000 sampled rays, with 35 reuses and 5 required reanchors. No claim of local performance improvement until measured. No kernel, climate or economic change, no merge.
