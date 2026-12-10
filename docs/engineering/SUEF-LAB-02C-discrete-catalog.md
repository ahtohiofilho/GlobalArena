# LAB-02C — finite tactical terrain catalogue (2026-12-10)

Base #1039 / 7554090a857e46cc34e8041946cfa2591e1f9535, 3 workflows / 4 jobs green (hash Windows 148960310928, Ubuntu 148960311468, R118 148960311198, focused 148960310881). Manual SVG feedback: coast was a selection label, not a terrain; only land and water exist fundamentally. The user prefers a finite tactical vocabulary, with physical continuous parameters retained for economic and hydrological calculations. The initial 16-type experiment and sequence were accepted for implementation; final functional homologation is still open.

## Candidate catalogue

- Plains: AridPlain, GrasslandPlain, ForestPlain, FrozenPlain.
- Hills: AridHill, GrasslandHill, ForestHill, FrozenHill.
- Highlands: AridHighland, VegetatedHighland, FrozenHighland.
- Mountains: RockyMountain, FrozenMountain.
- Wetland, OpenWater, FrozenWater.

No Coast, Beach, River, Island, Isthmus or Strait type. Future river courses materialize as connected water tiles below a discharge cutoff (initially one tile wide, without prohibiting wider emergent geometry). Preserve drainage and discharge separately; no hydrology implementation here. Land ice does not change geological identity to water. Highland is not a synonym for extreme relief. Agricultural differences remain in continuous economic fields; no terrain-based economic penalty added.

## Explicit provisional classifier

Uses existing fine-only V2 raw elevation/moisture/temperature (seed and physical topology, no regional parameters). Sea-level equality is water. Relief is the range of elevations of a land tile and its adjacent land tiles, ignoring underwater depths. This is a local roughness proxy, not a calibrated slope or physical distance. Raw units:
- mountain relief >= 220000, irrespective of absolute altitude;
- otherwise nonfrozen wetland only if explicit hydrological witness is supplied;
- otherwise highland height above sea >= 350000;
- otherwise hill relief >= 80000;
- otherwise plain.
- Existing land freezing threshold -550000; existing firm water ice threshold -570000. Frozen land overrides vegetation; mountain classification takes precedence over wetland. For highlands, nonarid bands collapse into VegetatedHighland; for plains/hills, lowest planetary moisture quartile is arid, highest forest, middle two grassland. Moisture is not inferred from altitude. No wetland witness yet, hence 15 kinds potentially generated before LAB-03 (not a target that every seed produces every kind).
- No regional ownership, movement/combat rules, logistic or economic coefficients. Threshold values, ordering, palette and quartiles are provisional lab choices. A highland category must later justify tactical distinction independent of agriculture. LAB-02D will measure resolution-dependent relief, patch size and geographic irregularity before calibration; no promise of local-scale invariance yet.

## Checks and visual review

Synthetic inputs exercise all 16 categories, boundaries, precedence, distinction between altitude and roughness, and actual neighbor relief. Existing deterministic replay, physical surface and patch telemetry tests now use the new catalogue; previous baseline numbers remain in LAB-02B docs and branch. SVG metadata and legend use the new terrain enum. Run the same opt-in preview command from LAB-02C, outputs under artifacts/suef-lab02c; samples land-water-boundary, forest, hills, highlands, mountains at G48/G96, with missing categories explicitly reported/skipped. No change to production worldgen, economic kernel, Godot or workflows; previous lab PRs remain stacked and unmerged. Actual CI and new previews pending. Integrated economic baseline still pending before LAB-08.
