# R238D.1 — Planetary mineral field V2

User-approved planetary matrix: Gold 6, Silver 8, Copper 12, Tin 7,
Iron 18, Coal 12, PetroleumGas 10, Aluminum 14, Phosphate 12,
Lithium 7, Nickel 8, Uranium 5 (119 foci). Fixed number of global
focus-generation attempts, not a floor on terrestrial deposits.

Generate directions by deterministic rejection of fixed-point cube samples
outside the unit ball and normalize with integer square root. Uniform
volumetric sampling yields isotropic directions, subject to quantization.
Seed, mineral ID and focus ordinal alone identify the streams; no mesh,
land, ownership or habitability conditions. Coincident/overlapping foci
are allowed. A focus is retained regardless of eventual water or sea ice.

Candidate nominal cap envelopes in millionths of the whole sphere:
500 very small, 1000 small, 1750 small-to-medium, 2500 medium,
5000 large, 10000 very large. Per-focus area varies by a common
75–125% multiplier. Spatial fill parameters reuse the V1 retention
values as candidates only; they are not applied yet and do not control
peak extractive grade. All minerals share the same V1 peak grade
distribution of 700000–1000000; future within-deposit grade variation
must also be independent of mineral identity/rarity.

Tests measure 200 seeds (23800 foci), coordinate normalization,
catalog identity, area/grade bounds, mean directional components and
repeatability. Windows and Linux CI pending. These are focus-field
statistics, not yet land-availability or tile multiplicity statistics.

Next: discretize the same continuous field against actual spherical tile
boundaries, preserve nonzero overlaps for small deposits on large tiles,
keep area/coverage separate from extractive grade, and distinguish
submerged geology from economically accessible terrestrial deposits.
Use signed fine geography for accessibility; no underwater resource
may leak to UI or economy. Audit G12/G18 and tiny meshes, 200 seeds
per supported resolution. Spatial fill and extent are calibration
candidates, not balance guarantees. No compensatory redistribution.

V1 remains untouched as historical evidence. V2 is a standalone candidate
and has not been activated by world generation, signed world identity,
economy, saves, or the UI. No changes to climate rules or economic
fixtures. Integration depends on R238C.5 and this field's CI.
