# WORLDGEN-17I1 — Canonical geometric terrain reference

Base #1706 `a2313c0b`: all four workflows successful. User approves the two deferred physical improvements before resuming civilian integration.

Compute four planar triangles per incident bank from final fault-adjusted center and five bank samples. Use the existing tangent-plane shore gradient and continuous rock response as a shared World primitive; retain the historical thresholds 1/8 to 3/8 and midpoint 1/4. Store compact per-tile horizontal and surface areas, horizontal-area-weighted mean gradient, maximum gradient and rock fraction once during world preparation; individual triangles remain reconstructible from the bound field. Fault walls remain separate vertical crossing geometry, not additional agricultural plan area. No 60-degree threshold or tile-resolution increase.

Length reference: fixed horizontal sphere radius 480/11 GA length units (the already used calibrated G48 rendering conversion M/1.1 at M=48), height 1,000,000 raw units per GA length unit. This is an explicit initial GA scale choice, not an Earth radius or conversion to kilometres/metres. Fixed reference prevents the same physical segment acquiring a different measurement simply because mesh M changes. The existing G48 shore material wrapper keeps its input and response. Other resolutions still need coordinated renderer vertical scaling before presentation parity can be asserted. Physical candidate format increments to 2 and signs the recipe constants and existing source data, rather than hashing floating-point derived area/angle caches. No state serialization format change; previous checkpoint is preserved. Before these floating-point summaries feed economic integer quantities, define deterministic quantization and validate across platforms.

Focused tests: analytic slope including 60 degrees (not a threshold), rotation and datum invariance, shared coastal response, actual G48 fault fan area and extrema, repeatability, existing binding/player regressions, actual Godot coastal material regression. Log actual maximum angle and count of land tiles with a face above 60 degrees. Acceptance pending CI; no measurements asserted yet.

## Approved dependency order
1. Geometric reference (this PR).
2. Generalize land rock/vegetation presentation with the same metric and ensure projection-scale parity.
3. Replace equivalent abstract economic slope penalties with geometric area/rock and directional traversal effects; avoid double charging and preserve climate, geology and existing wall obstacles.
4. Reconstruct water surface connectivity, wet apertures and internal bottlenecks from clipped fans, including depth and distinct channels. No arbitrary tile-width proxy or river-vazao-as-depth claim.
5. Integrate finite aquatic corridor capacity using shared existing congestion law, separate thermal/hydraulic admissibility, river current and port resources; preserve open-water learning. Calibrate river flow-derived capacity against geometry before replacing it.
6. Visual and economic acceptance across morphologies and resolutions; measure initialization and turn overhead.

No military reintegration before operator's new design directives. Civilian roadmap paused only for this approved physical block. No merge, recovery checkpoint movement, new economic coefficient or changed production/movement law in this increment.
