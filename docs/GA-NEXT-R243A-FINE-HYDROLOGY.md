# R243A — Fine-first hydrology: analytical drainage

Certified base #918 HEAD 33be764: 30/30 returned workflows, 59 consolidated tests. R242A evaluated 3242 nodes (541 observed positive, 1621 unknown, 1054 inapplicable, 26 observed zero). Strategic AI expansion/calibration is deferred until structural layers mature; #913 remains available independently as read infrastructure, #906 unchanged.

## Existing contract and gap

M3.4 in docs/ROADMAP.md records completed strategic drainage and accumulation. WorldGenerationResult already builds StrategicHydrologyFields; StrategicHydrologyFieldGenerator selects the strictly lower adjacent cell with lowest elevation, then canonical index, propagating water availability in descending elevation order. Geological water is terminal; inland minima are sinks. Fine-first physical geography has independent elevation, moisture, temperature and sea level but no corresponding hydrology field. Do not transfer old coarse values to the fine world.

## First structural increment

Reuse the existing deterministic algorithm on the canonical fine topology and the signed fine inputs. Fine moisture is a dimensionless runoff proxy, not discharge in physical units. Geological sea (including firm sea ice) is a terminal, not a runoff contributor. Preserve all inland sinks and raw accumulated flow, no lake creation, depression filling, evaporation or seasonal simulation. Source identity is the existing mineral-signed geography; no new save/hash format or runtime installation. Detached read model, generated on demand for this gate only, not per economic turn.

**River boundary constraint:** user previously specified rivers run along shared polygon edges, not center-to-center cell links. The raw cell drainage transfers are analytical adjacency relations, not river paths. Do not render them as rivers or interpret a transfer as a longitudinal boundary segment. Future work must establish connected vertex/edge routing, then apply a flow threshold for canonization; preserve the underlying hydrological data. Threshold, runoff area weighting, depression/lake behavior, irrigation, navigation, river crossing cost, hydroelectric potential and visual conventions remain open. No arbitrary gameplay coefficients.

One contract in existing consolidated workflow checks real fine fixture inputs, strict downhill canonical choice, local and global runoff conservation, water/sink terminals, determinism and unchanged state hash. No new workflow or local compilation, no merge. Future scope proposal: terminal/basin identity and diagnostics, boundary river network, visual acceptance, then separately approved physical/economic integration. No further AI work.
