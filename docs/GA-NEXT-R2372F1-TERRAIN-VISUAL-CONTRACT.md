# R237.2F.1 — Terrain visual language (production contract)

Baseline #764 / 76ac1bf, all five triggered checks passed. Owner-approved direction recorded in #747. This increment establishes an executable presentation-only classification; it does not change the rendered UI or map yet.

## Signed inputs and categories

- Use FoundationFineFirstPhysicalGeography.SurfaceAtIndex, FineElevationRaw, SeaLevelRaw and FineMoistureRaw. No new climate generator, no strategic projection of fine values, no independent biome classifier.
- Surface has priority. Water and Frozen Water retain their existing artwork; altitude and humidity visual bands apply only to Land. Sea ice remains the canonical firm sea ice surface. Land snow remains a separate existing temperature-driven map treatment.
- Relative altitude = (elevation - sea level)/(global maximum fine elevation - sea level). Reuse 0.35 and 0.70 transition points from CanonicalEconomyReliefPalette; Flat below 0.35, Highland from 0.35 to below 0.70, Mountain from 0.70. These are artistic relative-altitude names, not local slope, literal mountain height or guaranteed terrain morphology. The maximum is computed once per signed world when integrated, never per tile/frame.
- Moisture raw is 0..1,000,000. Arid <250,000; Fertile 250,000..749,999; Humid >=750,000. Reuse the extreme boundaries of ExperimentalRandomMoisturePatchGenerator and collapse its middle two categories for presentation only. Fertile is an artwork label, not agricultural suitability or production. Humid does not assert actual forest coverage.
- Nine land art keys plus two unchanged water/ice keys. No change to canonical surface, temperature, moisture, altitude, agriculture, traversability, trade, worldgen, save/hash/replay or privacy.

## F.2 composition

Use the approved isometric terrain art as baseline. Compose a shared tile base with relief geometry (flat, hills, mountains) and a moisture-specific palette/surface motif (dry soil, middle green, dense vegetation suggestion). Cache at most nine land variants per art revision, not per tile. Preserve the original sea/ice art and neutral city icon. Use consistent 144x144 artwork and 72x72 logical portrait slots initially; no literal crop fields or buildings implied. Validate all nine combinations for legibility and visual cohesion.

## F.3 tactical experiment

Start color-only, reversible and viewer-only. Preserve the original continuous altitude palette and current snow treatment. For land, signed smoothstep weight is zero throughout raw moisture 250,000..750,000 inclusive, negative toward the dry extreme and positive toward the wet extreme; use subtle ochre/olive and cool green accents, provisionally cap blend at 15%, apply before existing snow overlay. No water/ice changes; no strategic globe change in this experiment. Reuse signed data and existing mesh/color rebuild paths. No per-frame field sampling, extra mesh, material, texture or shader initially. Later evaluate procedural trees or textures only with demonstrated ROI and cost. Do not claim measured performance without a benchmark. Provide comparative Windows captures and an easy off switch in the experiment.

## F.4 Worker

Replace pictorial portrait with original stylized strategy-game unit artwork matching the terrain/entity miniatures, inspired by Civilization III/IV's readability, not a copy of its assets. No relation to the 20 city naming languages. Map sprite remains separate.

## Gates

F.1 native smoke: nine land keys, exact boundaries, actual signed surface precedence, monotone continuous humidity weight and unchanged neutral range. Existing tests retained. F.2/F.3/F.4 require actual rendered visual review. R237.2E.5 assignment and Ctrl multiselect remain open, required before integrated Windows acceptance and GA-Explorer. No merge authorized.
