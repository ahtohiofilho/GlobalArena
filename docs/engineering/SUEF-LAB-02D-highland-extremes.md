# LAB-02D — highland extremes and architectural guardrails (2026-12-10)

Base #1040 / b0fb06f05b1fea2e72531962ee04222e78e4b41c: 3 workflows, 4 jobs green; focused 149003782796, 382/382. Manual review of G48 forest SVG: distribution considered sufficient to advance; color-only palette is diagnostic, not production UX. Production presentation should communicate terrain through recognizable shapes/symbols (trees, hills, mountains), not rely on a 16-color legend.

## LAB-02C evidence (seed 20261012)

| Physical | Land | Plains | Hills | Highlands | Mountains |
|---|---:|---:|---:|---:|---:|
| G48 | 8064 | 1117 | 4151 | 870 | 1926 |
| G96 | 32256 | 12051 | 14166 | 5027 | 1012 |

Counts include frozen variants. Wetland remains absent until a hydrological witness exists. Mountain share of land: 23.9% and 3.1%. Current relief proxy changes with physical resolution. User approved the observed distribution as a sufficient working reference, not a proof of local-scale invariance.

## LAB-02D targeted change

Keep all 16 types, existing continuous fields, land/sea cut, moisture bands and all numerical thresholds. Require height above sea >= HighlandHeightRaw (350000) AND local relief >= MountainReliefRaw (220000) for a mountain. Otherwise use existing classification order; steep lowland becomes hill, not mountain. A relatively flat high plateau remains highland even at high altitude. Mountain is a discrete extreme within the elevated geographic family, not an independent roughness biome. No requirement for every mountain to be adjacent to a classified highland; coast/valley transitions remain possible. This first gate is deliberately conservative; it does not guarantee ridges or isolated peaks. It does not introduce a new noise field, smooth or force topology.

Existing synthetic tests updated to protect both sides of the thresholds. Existing G48/G96 telemetry compares pre/post mountain counts on identical raw fields, asserts the new condition, and reports mountain tiles with zero, one/two or >=3 mountain neighbors and number touching highland. Neighbor degree is a shape proxy, not proof of a chain. Existing flood-fill metrics remain. No target percentages, no mandatory mountain occurrence for every seed. General coastline irregularity / local-scale invariance remain open; do not retune all fields before seeing this result. No new production art.

## Architectural invariant — user reaffirmed

Continuous geography is input to generation; tactical terrain is a finite functional type. Equal discrete tile types and equal discrete edge conditions under otherwise equal unit, infrastructure and game state imply equal natural tactical behavior. No hidden altitude/relief/moisture/temperature/discharge numerical modifiers in military movement or combat; no continuous edge altitude penalty. Economic and hydrological calculations may still consume their appropriate continuous physical fields. The same physical world and identifiers underlie both layers. No exceptions without explicit design approval. When LAB-04 adds tactical movement contracts, validate equivalent discrete terrain/edge transitions under varying underlying raw fields and keep the tactical rule interface independent of those fields; combat contracts when implemented. No tactical rules exist in this lab increment, so no claim those future behavioral tests have run.

## LAB-03 primary hypothesis — rivers on physical edges

User approved edge rivers as primary experimental hypothesis, superseding LAB-02C's proposed water-tile river course. Preserve continuous downhill drainage and discharge, choose a materialization cutoff, represent connected materialized river courses along the fine physical mesh edges, not regional borders. Keep water tiles for open water, ice and large water bodies. River is not a seventeenth terrain. Two banks remain adjacent physical tiles. Longitudinal routing and transverse crossings should be distinct, and tactical crossing conditions discrete; discharge can serve hydrology/economics, not hidden military penalties. Reuse existing hydrological foundations where appropriate; no requirement to reuse the old strategic geometry or exact routing algorithm. Investigate continuity, confluences, mouth/lake connection, navigation and bridge/port semantics when pertinent. Edge course feasibility and discrete edge taxonomy remain unvalidated; tile-water courses remain an alternative only if evidence warrants revisiting the main hypothesis. No width, cutoff, navigability or crossing values approved here.

No implementation of hydrology, military, logistics, economy, persistence, Godot or CI changes. No merges. CI and revised visual preview pending. Integrated economic baseline still required before LAB-08.
