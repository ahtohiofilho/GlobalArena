# PERF-04E — inexpensive vegetation display LOD

Base #1928 3d46376289b887d970e9ce83acd71587f6049736: four workflows passed. Both ocean windows passed exact protected geometry, area, coverage and sampled identity gates. Original to final face counts D 119988 -> 25822 (-78.5%); reported A 296857 -> 126383 (-57.4%). F10 uploads now 1710642 conventional and 1430310 hybrid vs pre-ocean 2722644/2149434; separate CI timings are not local hardware measurements.

## Decision
Advance the cheaper reversible vegetation concession before a general dry-terrain topology LOD, which has coast, lake, river, cliff and selection risks. Do not change canonical vegetation, forest production, climate, disclosed data, or actual site placement. No new shader, texture, model, dynamic mesh rebuild or asynchronous work.

## Implementation
Calibrated full-geography strategic-camera tactical review with scoped lakes only. At zoom <= .65 (experimental presentation threshold), show one existing deterministic crown per tile with at least one valid tree site, without individual trunks. At higher zoom restore every existing trunk and crown. Reorder the existing crown batches at rebuild so the first valid site per tile forms the visible prefix across the two tree types; keep full native instance buffers and original sites resident. Use MultiMesh VisibleInstanceCount and trunk visibility; on lens-only reuse change these flags only when the mode changes. B still hides all vegetation and restores the appropriate level. Other gameplay views retain full existing tree presentation.

This intentionally makes vegetation less detailed in wide view and may weaken the distinction between sparse and dense forest. Existing terrain/biome tint is unchanged. The threshold is a discretionary starting value and needs operator UX review. No claimed CPU rebuild allocation reduction: all sites and transforms remain prepared, prefix construction adds small managed work and full buffers stay resident. This primarily lowers submitted draw instances while retaining cheap zoom reuse; actual GPU timing is unmeasured.

## Qualification
Use existing peak window zoom round trip, outside the previous performance timing. Verify actual visible instance counts, full buffer counts, representative tile count, trunk/crown visibility, and restoration at zoom 1.0 and 1.8, followed by wide zoom again. Existing eight-reuse/no-rebuild assertion, terrain/picking/river/fault/statehash checks remain. Require positive wide count in both retained scenes. No new world startup. Local visual and performance validation pending. No merge.
