# LAB-02A — fine-first terrain reference (2026-12-10)

LAB-01C #1037, SHA 66f3931f7e68e8bcc9df690007b201caebdba9a2: 3 workflows / 4 jobs green (R118 148941416907, hash Ubuntu 148941418181 / Windows 148941418278, focused 148941417909, 377/377). Geometry structural gate passed in all four configurations. Every board is connected, coverage/accounting correct, zero unclassified regional vertices or interior/coverage mismatches.

| Regions / physical | Board size min/max | References | Interior regional vertices | Boundary regional vertices | Missing triple at boundary |
|---|---:|---:|---:|---:|---:|
| G8/G48 | 36/55 | 30882 | 1280 | 0 | 0 |
| G12/G48 | 19/31 | 36002 | 2520 | 360 | 300 |
| G8/G96 | 126/181 | 107562 | 1280 | 0 | 0 |
| G12/G96 | 66/87 | 115562 | 2520 | 360 | 360 |

Proceed with geometric incidence as a lab reference, not production authorization. Do not force a shared ring or impose triple membership at every vertex. Exact area weights and optimized materialization deferred.

## First terrain candidate
The existing FoundationFineFirstPhysicalGeography already uses independent spherical elevation, moisture and temperature before regional projection, but the current public generation requires an approved coarse/fine incidence map. Reuse WorldGenerationV2PhysicalComposition directly on the existing fine topology geometry; no regional inputs or state. One immutable row per physical ID. Keep raw fields for future hydrology, agriculture and calibration. Reuse the V2 underlying biome labels only as a provisional discrete terrain vocabulary; separate geological ocean and functional sea ice. At exactly sea level choose water in this lab to match the established fine-first strict-land rule, not V2's visual classifier. No legacy change.

Use seed 20261012, target 35% land (existing default), G48 and G96. Measure number of tiles per underlying candidate category, connected components, singleton count, upper median and maximum component size, coastline edges, equal-terrain adjacent edges, firm ice and generation time. Small G12 replay checks deterministic same-seed rows. These are initial diagnostics, not numerical gameplay targets. The existing generator uses angular patch radii, so higher physical resolution may produce larger patches in tile counts; this is an explicit calibration risk, not an intended local scale change. Next: compare measured local structure, diversify seeds and build a read-only visual view before choosing a terrain taxonomy or recalibrating procedural patch scale. Same-map aggregation independence is by construction of the pure input contract here, not a new end-to-end regional viewer test.

No beach, river, mountain, swamp or other category mandated; river hydrology remains LAB-03. No movement costs, combat, economic projection, production activation, persistence or CI changes. New code not locally compiled; CI pending. Integrated economic baseline remains pending before LAB-08.
