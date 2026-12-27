# PERF-04D — simplify planar water surface topology

Base #1927 fe57a90f1527cd1d53c4471271924e25bc1cc997: four workflows green. Opaque seabed omission retained exact remaining faces and 81 sampled picks in each world:
- profile D: 119988 -> 65392 faces, 54596 omitted (45.5%);
- reported seed A: 296857 -> 198341 faces, 98516 omitted (33.2%), one successful edge-pick repair.
The prior reported-seed coverage failure is resolved in the tested window. Matched F10 uploads in the reported seed fell from the previous 2722644/2149434 to 2126892/1553682 (conventional/hybrid); separate CI timings are not hardware benchmarks.

## Decision
Before adding a general distance-dependent terrain LOD with new transition and cache-invalidation rules, exploit the simplest exactly planar surface. A quarter-subdivided open ocean bank has the same intended horizontal domain as one triangle from its center to the edge endpoints. Reduce topology independently of zoom, retaining the existing zoom-reuse contract. This is not a reduction in physical G96 resolution.

## Implementation
Preclassify the existing opaque-ocean-eligible resident cells once per build, excluding sites and infrastructure halves. For each eligible bank, use one triangle instead of four only if both incident cells are in this same eligible resident set. Preserve the four quarters on the boundary with any noneligible cell or absent resident neighbor. No T-junction introduced by mixing subdivision counts on shared edges. Keep the same surface height, endpoints, tint, canonical texture anchors, tile identity and opaque material. Normal remains up in the interior; interpolation and floating-point triangulation can differ. Keep the previous edge-pick retry. No change to dry land, lakes, frozen water, faults, coastal bed, disclosed physical banks, economic data or normal player view. Report omitted surface faces separately from omitted bed faces.

## Qualification
Preserve the original PERF-04C exact retained-face comparison by disabling the new coarsening for that witness. In the same broad ocean window add one coarsened rebuild, require positive reduction with exact accounting, identical eligible set, exact protected face sequence, horizontal water faces and per-tile projected area within 0.0001 local square units or relative tolerance (whichever is greater), existing coverage rays and 81 identical sampled picks. Continue prior GPU resource and replay checks. No new world startups; focused D + reported A. No claim of exact pixels, measured hardware improvement or proven equivalence for every screen ray. Full geographic regression at milestone. General dry-terrain LOD and vegetation simplification remain separate decisions. No merge.
