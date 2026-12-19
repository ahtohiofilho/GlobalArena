# WORLDGEN-13D — Effective soil moisture without an artificial headroom cap

Base #1556 corrected exact head: all four workflow wrappers green; focused diagnostic 1/1 and Godot smoke, depth/hash skipped. User accepts physically plausible exceptional configurations, emphasizes balanced terrain distribution and procedural rules rather than aesthetic fixes. Startup remains acceptable but must be monitored. Do not increase erosion or change 4/8/16M river thresholds.

## Candidate

Explicit DenseMicroReliefEffectiveMoisture uses the identical matured physical world, climate, drainage, retention equilibrium, and canonical river mask. Derive one immutable effective soil moisture field only AFTER drainage and retention. Residual flow witness is maximum incident edge discharge (including implicit channels, not a sum of repeated water). Normalize using eight reference-tile runoff units scaled by resolution, independent of gameplay materialization. Use saturating q/(q+reference). Retained wetland tile is a local full influence witness, immediate land neighbors of retained lake or wetland get half influence. No recursive diffusion; combine sources by maximum, not addition. Attenuate by shared within-tile relief using the existing hill-relief reference and by existing snow coverage. Use the full remaining moisture headroom multiplied by the existing supply/retained-water influence, relief retention and unfrozen fraction. No extra 20% multiplier or arbitrary incremental cap; the normalized 0–1 moisture domain is retained. Preserve water tiles, freeze response and original climate. This is a local availability proxy, not mass of stored soil water, measured infiltration or a hydrological loss. No feedback into rainfall, temperature, runoff or equilibrium.

Preserve all existing lake and wetland tiles EXACTLY. Do not create new lake or wetland tiles from flow alone; only the existing topographic retention/equilibrium mechanism may create them. This is a deliberate conservative first step, not a complete overbank floodplain model. Ordinary moisture-dependent land terrain can change using the original planetary climate quartiles, not recalculated quartiles or forced category quotas. Existing mountains and frozen classifications preserved. Climate remains in Source.World; effective moisture is available through Surface.EffectiveMoistureAt, with legacy fallback. Use the same field in agricultural projection, forestry, terrain classification, cartographic cover, nonchannel land logistics and shore/river-bank approach, and military cover/ground effort. Construction reference formula itself is unchanged; no claim of new wet-soil construction surcharge. Bind field in physical identity SOILMOI2; old modes unchanged. No additional persistent per-turn simulation.

## Gate

Four contrasting calibration seeds: 123456789, 20261013, 104729, 4294967291. Matched same-source control with moisture disabled. Assert unchanged raw/residual hydrology, balance, water/wetland mask, canonical river mask, normalized moisture domain, native cover and operating cost parity, identity and cartography; two native turn smokes. Report full terrain histogram before/after, mean/max moisture increase, changed categories, tree counts, rivers and lake count. The user explicitly rejected the extra 20% headroom multiplier. Compare the uncapped response with both the climatic baseline and the prior capped candidate. Log the number of tiles exceeding the former cap, exact saturation counts and former-capped tree count reconstructed by integer floor of uncapped gain / 5. A synthetic case proves saturation is attainable; a large local supply still has a smooth saturating response, not a hard discharge threshold. The reference flow, one-ring influence and relief/snow responses remain modeling assumptions, not calibrated physical laws. Do not add new caps or quotas to compensate for outcomes. Monitor relative representation of all terrain types and vegetation, not just aggregate wetness. No quotas, no optimization toward extreme seeds. Godot general relief-player smoke is not full G48 new-mode visual proof. No depth/hash execution in this focused plan. No merge.

Next: review actual histogram and visual ROI, then independent 16-seed holdout (do not use holdout to tune coefficients), integrated review and LOGISTICS-PHYSICAL-01. Only consider additional river-bank wetlands if physically supported by inundation/topographic evidence and the measured benefit warrants it. Startup instrumentation remains in place; defer optimization until a bounded performance cycle.

## Comparison baseline (prior head 328b8ae6e6a68541b326e5cca6f72bd3de6cae2c)

All four workflow wrappers green; actual focused tests 29/29. Prior 20% multiplier yielded these changes, not a production target:

| Seed | Changed terrain tiles | Mean land moisture gain (percentage points) | Representative trees before/after |
|---|---:|---:|---:|
| 104729 | 45 | 0.391 | 7433/7543 |
| 20261013 | 99 | 0.708 | 10885/11139 |
| 4294967291 | 36 | 0.522 | 9670/9861 |
| 123456789 | 97 | 0.676 | 11574/11792 |

The revised gain is five times the previous continuous response before integer rounding, so distribution and economic consequences need fresh measurement. No visual acceptance or uncapped CI result yet. If excessive wetness emerges, diagnose water residence, transport and drainage assumptions rather than restore an arbitrary multiplier. Keep historical matured comparison mode and existing water footprint unchanged in this experiment.
