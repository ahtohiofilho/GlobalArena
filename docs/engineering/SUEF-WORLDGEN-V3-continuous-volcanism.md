# WORLDGEN-V3 — Reconnect existing volcanism to continuous geography

Base #1546: four workflows green, 17 tests; visual mountain morphology not approved. User identified missing volcanism and seed selection bias. Suspend further changes to macro uplift until geological composition and diverse seeds can be assessed. Optimize UX ROI, not literal realism.

## Composition

The historical WORLDGEN-V1/V2 volcanic field remains unchanged: existing deterministic belts, hotspot age sequences, isolated formations, uplift, subsidence and independent geothermal heat. Extract the same V1 integer sample kernel for arbitrary spherical points and use it for both legacy center projection and continuous center/vertex/boundary sampling. No new foci, new geological coefficients, mesh resolution, runtime eruption simulation or extra per-turn work.

Explicit mode DenseMicroReliefVolcanic starts from DenseMicroReliefHighMountains (13C), not the unapproved elongated-foci candidate. Add existing volcanic uplift minus subsidence to the amplified background field without re-amplifying volcanic peaks or clipping composed heights. Keep the original background sea reference for the amplification, then calculate the final sea percentile from composed centers (35% land target). Coastlines may change; no forced island, emergence or mountain quota. Legacy volcanic recipes retain their original bounded composition. Preserve existing nonvolcanic modes. Pass the actual center volcanic projection into the recomposed world, derive climate/terrain and hydrology from the resulting physical field. Existing geothermal atlas reads the existing volcanic heat field; no new electrical dispatch or mineral rebalance. Shared identity already binds volcanic foci, center projections and sampled relief in its tagged stream; no save recipe migration. The generic legacy continuous+volcanic flag pair remains guarded; use the named integrated comparison mode.

## Validation

Four matched G48 seeds: 20261013, 20261014, 104729, 314159265. Check exact center and vertex composition, existing volcanic fields, sea percentile, climate moisture parity, runoff conservation, canonical 4/8/16M river mask, natural geothermal and hydro consumer binding, native startup/turn on the two established seeds. Log emerged uplift tiles, land/submerged uplift tiles (not individual volcano counts), land and mountain category counts, connected mountain components and largest component, river count, preparation wall time. Components are graph-connected category clusters, not tectonic chains. The timing includes all preparation and is only a CI diagnostic, not a hardware benchmark. Existing legacy volcanic tests and continuous controls remain in focused CI. No visual approval yet.

## Follow-up

WORLDGEN-AUDIT-01: predeclare 16 calibration and 16 holdout seeds, compare matched modes and record coverage, percentiles, components, largest share, local relief, emergence, hydrology and generation time; use staged CI to avoid a huge single workload. Keep two historical regression seeds. Do not force geological variety by quotas. Select visual witnesses based on measured distinct profiles. Only recalibrate mountains if the broader sample supports it. Then perspective UX comparison, lighting/river presentation, effective wetland moisture, integrated review, approved LOGISTICS-PHYSICAL-01.

No merge. Four-seed smoke is not the full planned multiseed audit. Local Intel UHD UX validation and visual mountain homologation remain pending.
