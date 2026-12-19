# LANDCOVER-05 — Four visual ground identities

Base #1557 exact head 01ed7e756f42713bb3b3566019591e4d92a36f4a: four workflow wrappers green, 29/29 focused tests and Godot smoke; depth/hash skipped. User approved uncapped effective soil moisture visually and accepts physically plausible rivers that do not visibly reach the sea or a large lake. No further hydrological adjustment requested. User approved four visual identities, removing the former sand/dry-soil subdivision.

## Presentation

Keep the existing four reference bands of natural wood potential, not new planet-wide percentile quotas. For ground color use the existing snow-free forestry moisture response on the disclosed effective moisture (same reference as the earlier semi/green anchors); use actual thermally adjusted wood potential for the unchanged 0/1/1/3 representative trees. The reference bands do not imply precisely equal land area, nor alter economic wood productivity. The original planetary climate quartiles used by terrain classification remain untouched.

| Reference band | Visual identity | Ground anchor | Trees in snow-free reference |
|---|---|---|---|
| 0–25% | Desert | #d3b77d | 0 |
| 25–50% | Semi-arid firm ochre soil | #aa9874 | 1 |
| 50–75% | Fertile-looking fields | #8fa36b | 1 |
| 75–100% | Humid forest | #506e4d | 3 |

Entire first reference band uses one sand tint up through moisture 262500 raw (the exact 25% reference boundary; tree count retains its existing exclusive upper boundary). Other anchor tints at band centers 37.5%, 62.5%, 87.5%; smoothstep interpolation between anchors, plateau at the two extremes. This intentionally avoids hard biome seams, so transition zones are blends, not additional categories. Wetland base tint and existing canopy shading retained; snow overrides the soil progressively. Water/ice, fog, geometry, hydrology, economic/physical classifications, and tree count/positions unchanged. Both flat/strategic globe and relief use the shared continuous tint for disclosed land. Legacy no-cover/altitude-coded palette retained; P still compares environmental with original altitude-coded relief, not the immediately preceding environmental palette.

This is a tint-only material refinement using the existing anchored grain texture, not new dune or grass texture assets, new shader branches, extra meshes or texture samples. Color anchors are presentation choices, subject to local visual approval. No change to game state or generation cost expected; no measured local FPS claim.

## Validation

Extend existing Godot palette smoke: all first-band samples must match sand, distinct exact center anchors and continuous boundaries, tree counts unchanged, snow and wetland overrides preserved; existing geometry, texture-anchor, picking, P restoration and opening-authority checks remain. Run existing land-cover tests for unchanged projection and representative tree behavior. No full-map GPU benchmark or full new-mode visual approval inferred from CI. No new worldgen work, no merge.

Next: evaluate the palette locally on varied climate and tactical/strategic scales. Then independent 16-seed holdout and approved LOGISTICS-PHYSICAL-01 (universal cargo load, shared physical crossing, construction width and subsequent nautical compatibility). Startup instrumentation remains; optimization deferred. No additional geography tuning absent clear ROI.
