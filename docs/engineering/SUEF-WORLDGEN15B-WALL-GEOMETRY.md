# WORLDGEN-15B — Detached radial wall geometry

Base #1606 corrected head a1f9a80c80cb2bc6a7978c3718c760464c9a23dd: four workflows green and 10/10 focused tests. G48 examples: 56 and 58 split edges out of 69,120 (0.081% and 0.084%); 580 and 845 common-profile overrides. Sparse representation is exact; temporary dense construction remains.

## Geometry contract

Use the same five physical samples per incident bank and the original spherical edge endpoints. A wall occupies the space between the two actual profiles. Ordinary edges emit no triangles. Between successive samples, interpolate heights linearly along normalized chord fractions. Where the height ordering reverses, split at the interpolated intersection instead of crossing the two profiles. Where the jump tapers to zero, emit a triangle rather than a degenerate quadrilateral. At a shared physical vertex, subdivide each vertical boundary at any intervening height belonging to an incident cell. The same cell corner must agree across its incident edges. No random wall shape, width, cliff category, resampling, or extra global mesh resolution.

The output is detached radial geometry: unit direction, raw height, parametric winding, lower-bank identity. Parametric area is a test witness, not true surface area; raw height is an index, not meters. The renderer will choose its existing height scale and face orientation/culling; no actual Godot wall has been drawn yet. Junction subdivisions ensure consistent vertical endpoints, not a claim that the complete terrain mesh including water is already watertight.

## Validation

Synthetic continuity, taper, sign reversal and junction cases; three regional matched G18/G48 examples verify no walls on disabled terrain, exact split-edge coverage, profile endpoints, lower-side ownership, positive parametric triangle area and area conservation. Previous sparse bank and dense fault tests retained. No generation, hydrology, identity, economy, navigation or Godot changes.

Next: wire this geometry into an isolated physical-relief visual review with bank-aware tile boundary fans, explicit wall faces and the unchanged ordinary terrain path. Do not present fault walls against unmodified shared-bank tiles. Water and channel geometry remain a separate integration gate. No merge.
