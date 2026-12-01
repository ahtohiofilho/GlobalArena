# R238D.2 — Planetary mineral projection onto spherical tiles

Baseline #808 e8e9e6483abd3fd33398983dcb6244fe67dec402: all checks
successful; #807 climate reference also passed R213.

The approved 119-focus V2 field is unchanged. Project its fixed-point
directions onto actual spherical polygon boundaries, not planar maps
or nearest-center approximations alone. For each focus, 512 equal-area
cap quadrature positions are generated from its shape seed. A deterministic
subset models the previously proposed spatial fill; sample weights
sum exactly to envelope area times the nominal fill coefficient.
Every focus retains its total weighted mineralized area at every
resolution. No land-dependent resampling or reassignment.

The locator walks the canonical adjacency graph to a nearby center,
then tests oriented spherical boundary half-spaces, with an exhaustive
containment fallback. Points near shared boundaries use stable cell order.
Quantized coordinates and cross-platform projection digests are tested
before authoritative integration.

Separate per-tile records:
- summed mineralized area (pico fraction of sphere), additive across
  overlapping same-mineral foci, not a unique union footprint;
- maximum sampled extractive grade (common radial response for all
  minerals, from approximately half the focus peak to the peak).
- individual focus-to-tile contributions retained for audit.

This is finite quadrature, not exact spherical cap intersection.
A very small grazing overlap can be missed; a focus as a whole cannot
disappear during projection because all its retained samples are allocated.
A much finer grid than G18 may need adaptive quadrature or analytic
integration; no such scalability claim is accepted here. Spatial fill
is represented by a seed-stable subset of sample locations, not a
continuous geological boundary. Extents and grade response remain
calibration candidates. No artificial land-presence guarantees.

BuildGeology supports raw mesh projection independent of terrain.
Build validates seed and fine/coarse parameters and binds the signed
fine geography. GetGeological preserves all deposits, including below
open water and firm sea ice; GetTerrestrial returns zero on both
marine surfaces, and is unavailable without the signed access mask.
Frozen geological land remains accessible. No changes to production,
demand, price, transport, world identity, serialization or UI.

Dedicated test workflow: six raw resolutions G1/G2/G3/G6/G12/G18,
four signed worlds G12/G18 seeds 20261012 and 20261014; exact per-focus
conservation, repeatability, marine hiding, aggregate consistency and
ten exact SHA-256 digests compared between Linux and Windows. Actual
CI results pending. Next step: broader calibration (200 seeds per
resolution), including accessible presence, footprint, grade, overlap,
and runtime, before signed Worldgen and economic integration.
