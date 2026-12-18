# WORLDGEN-13C — Hydrographic diagnosis after mountain amplification

Base #1543 corrected head: 14 focused tests passed, four workflows green. Measured G48 control/mountain comparisons: seed 20261013 land altitude p50 285820/320844, p90 586944/890250, p99 682997/1160909, maximum 722750/1289062; relief p50 54886/78592, p99 209666/268010; canonical rivers 1787/1770; runoff 3563934220/3551773750. Seed 20261014 altitude p50 217310/232703, p90 461360/608663, p99 558698/820289, maximum 577613/866682; relief p50 56034/71738, p99 191717/210316; canonical rivers 1189/1160; runoff 3110691723/3074462492.

## Diagnostic gate, before changing the river mask

Compare both existing modes for both seeds. On the full residual directed flow graph, trace canonical reaches through terrestrial reaches to their first directly identifiable lake inlet. Report distinct inlet count, canonical reaches attributed, and how many inlets/reaches fall below the existing local, tributary, and primary thresholds. Stop at ambiguous shore/submerged or lake-contact edges; geometric contact is not proof of a contracted lake routing model. No new hydrological rule or threshold is selected on incomplete evidence.

For forest plains/hills, report forest tile count, tiles bounded by multiple canonical reaches, and tiles with pairs of disjoint reaches that are not on the same downstream path. Report absolute chord-direction dot product mean/p90 for such pairs. This is a local one-tile spacing/alignment proxy, not a basin-scale measure of river parallelism; distinct branches can merge downstream. No new orientation-based cut or biome-dependent drainage rule. Report both controls so changes in forest composition can be considered. Runoff conservation remains checked. No change to runtime, graphics or canonical mask.

Use diagnostic results and local visual review of #1543 to decide whether an immediate receiving-water mouth criterion or a deeper physical routing correction is warranted. No speculative cut in this diagnostic PR.

CI: run only the two-seed diagnostic and the existing three-cut contracts; skip optional expensive workflows because no runtime code changes. Raw GA_WORLDGEN13C rows are emitted in test logs.

## Local review and revised candidate

User review: relief still insufficient in mountain massifs, plains/hills good, slope naturalness not yet assessed, ice boundary good, navigation adequate but not excellent. Requested local/tributary/primary mouth cuts 4/8/16M (latest correction supersedes 4/6/16). Retain both previous modes; add DenseMicroReliefHighMountains with H'=H*(1+5*(H/1000000)^3) for positive sea-relative elevation. Relative to 13B this reduces amplification below H=300000, equals it there, and strengthens upper relief. Examples at 100k/200k/300k/500k/700k: +0.5/4/13.5/62.5/171.5 percent, respectively. This is a first-pass mathematical calibration, not observed output. Preserve bathymetry, coastline, all foci, shared physical sampling and extended elevation path. No renderer height boost or extra meshes. Canonical cuts now 4M local, 8M tributary, 16M ocean mouth in the new mode only. Lake-specific rule still deferred until audit evidence. Compare old and new cuts on the exact same new physical field to isolate mask changes.

Initial diagnostic failed compilation because the spherical geometry generator is internal. Use the existing public IWorldGenerator pattern from SuefHistoricalTerrainAuditTests; run diagnostic for all three modes and native startup/turn checks for both mountain modes. Updated CI supersedes the diagnostic-only plan above: focused contracts plus relief-player smoke. No full suite or optional expensive depth/hash execution. Pending CI and local evaluation.
