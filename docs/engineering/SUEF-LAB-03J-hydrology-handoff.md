# LAB-03J — Hydrology handoff and categorical review (2026-12-10)

Base #1051 / f01e9b8c8dd92f716c2fcae91140441b57e63cec. Three workflows green, focused job 149171577691, scope lab03-fast, 109 selected tests passed. xUnit 60.47s; approximately 131s between first and last log timestamps, versus 951s before CI rationalization (86.2% lower for this focused job). Full regression still required at integration.

## Review of actual LAB-03I output

Recovered all four compressed SVGs from the successful focused log and inspected their polygon and river geometry, rasterized as a contact sheet. These are real kernel previews, not proposed illustrations.

| Fine / seed | Focus | Visible tiles | Changed tiles in viewport | Visible river segments |
|---|---:|---:|---:|---:|
| G48 / 20261012 | 1798 | 61 | 5 | 16 |
| G96 / 20261012 | 46115 | 61 | 24 | 12 |
| G48 / 20261013 | 9121 | 58 | 30 | 9 |
| G96 / 20261013 | 36673 | 58 | 41 | 4 |

Lake and wetland footprints are visually identifiable as connected groups in these local views. Some rivers touch lakes; not every lake has a visible inlet at the reviewed cutoff. No additional line was forced to make an inlet appear. All 4 intermediate fixtures have zero unmet loss demand. This is not physical equilibrium. Color alone does not communicate relief or vegetation adequately; the local views do not cover all terrain categories.

With 4M G48 reference cutoff, raw vs normalized visible river edge counts globally were: G48 seed 12 862/862; G96 seed 12 5945/1652; G48 seed 13 1537/1537; G96 seed 13 11260/2758. Normalization reduces the growth ratio to 1.92 and 1.79 respectively, plausibly better for approximate total network length when segment length halves. Actual spherical network length has not been measured. Retain this reference solely for visual review; no new canonical cutoff or gameplay coefficient.

## Handoff

Expose TerrainAt and SurfaceAt on the existing detached integrated candidate, scoped to the same physical topology. IsProposedLake distinguishes provenance from pre-existing water without adding a terrain kind. Surface is derived exclusively from the discrete terrain enum. No extra continuous relief/height movement modifier, new terrain authority or production activation.

RenderForReview adds a deterministic overlay: trees, rounded hills, forest on hills, plateau, angular mountains and wetland reeds. Glyph selection depends only on the final discrete category; position and scale derive only from projected polygon geometry. River lines remain above glyphs. Existing Render remains untouched for diagnostic comparison. Palette and geometry remain the same. Symbols are review artwork, not final Godot assets.

Validate discrete lookup for every tile in the four intermediate fixtures; verify exact glyph coverage and kind for visible categories, unchanged SVG when overlay is removed, river layer priority, representative replay determinism, invalid ID rejection. Emit enhanced actual SVGs via the existing log mechanism. Mountain glyph code exists but the four lake-centered viewports did not contain mountain tiles in the prior evidence; do not claim mountain visual homologation. No local compilation; CI pending.

## Exit criteria

After the gate, review the actual enhanced previews, close the isolated hydrology design cycle if satisfactory, and carry the discrete candidate contract into the next roadmap milestone. Keep outstanding physical simplifications explicit: fixed geometry, no lake mixing or dynamic storage, frozen-water/wetland loss excluded, original land runoff source, and no final river cutoff. Revisit only if user-visible or gameplay evidence warrants it. Before activating or merging an integrated production candidate, run broad/full regression and resolve consumer binding. No changes to Godot, production, economy, military, shared generation, or workflow. No merge. Integrated economic baseline remains due before LAB-08.
