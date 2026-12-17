# PLAY-VISUAL-07B — Relief amplitude and environmental palette

Base #1502 e9991bf7d6f45cbc5ecca3333435ccab25f8badd: graphical and focused CI passed; user confirmed both sliding grain and rectangular artifacts absent on Intel UHD. At turn 53, user reported artificially parallel river network (worldgen, not stroke styling), steep coastal geometry, and monotonous visual presentation.

Provisional default amplitude 1.2x; H cycles 1.2/1.0/1.8 independently of palette. Camera stays 45 degrees. Same shared vertex heights, rings and mesh construction; no coastal special case yet. P compares the new environmental palette against the old altitude-coded palette. Default groups arid, grass/vegetated, forest and frozen materials across height categories; keep bare rock, wetland and water distinct. Fog darkening, globe-fixed filtered texture, canonical footprints and flat/strategic palette preserved. No raw hidden moisture, new simulation attributes, artificial relief or terrain classification changes. Colors are experimental; vegetated highland provisionally shares grass material rather than inventing a biome. No new realistic texture assets yet.

CI exercises H/P, verifies unchanged canonical texture anchors and footprints, linear Y scaling, restored palette and picking, unchanged opening. Four new comparison captures; preceding graphical tests retained. User's steep coast is not in the opening scenario, so this does not assert coastline resolved. Local follow-up on expanded map required.

## Deferred design directions
- Audit actual hydrology from seed 20261013 and others: correlated global multiscale elevation, drainage graph/basin characteristics, convergence and parallelism. Existing radial additive impulses and spill-basin routing may contribute; no attribution established. Variability should be spatially structured and cross strategic-region boundaries; do not generate isolated region geology or change river rules cosmetically.
- If global height reduction insufficient, improve coastal slope geometry, preserve legitimate cliffs and investigate use of disclosed continuous elevation. No worldgen change in this PR.
- Geometry carries elevation; materials communicate substrate, moisture and vegetation. Incrementally enrich natural landscape and distinguish potential from actual production. Future economic thematic layers; concentrated revealed minerals may remain ostensibly visible, diffuse potential implicit. No immediate thematic UI redesign or art sprint.
- No quantitative Intel UHD benchmark, no merge.
