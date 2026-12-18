# WORLDGEN-13C — Hydrographic diagnosis after mountain amplification

Base #1543 corrected head: 14 focused tests passed, four workflows green. Measured G48 control/mountain comparisons: seed 20261013 land altitude p50 285820/320844, p90 586944/890250, p99 682997/1160909, maximum 722750/1289062; relief p50 54886/78592, p99 209666/268010; canonical rivers 1787/1770; runoff 3563934220/3551773750. Seed 20261014 altitude p50 217310/232703, p90 461360/608663, p99 558698/820289, maximum 577613/866682; relief p50 56034/71738, p99 191717/210316; canonical rivers 1189/1160; runoff 3110691723/3074462492.

## Diagnostic gate, before changing the river mask

Compare both existing modes for both seeds. On the full residual directed flow graph, trace canonical reaches through terrestrial reaches to their first directly identifiable lake inlet. Report distinct inlet count, canonical reaches attributed, and how many inlets/reaches fall below the existing local, tributary, and primary thresholds. Stop at ambiguous shore/submerged or lake-contact edges; geometric contact is not proof of a contracted lake routing model. No new hydrological rule or threshold is selected on incomplete evidence.

For forest plains/hills, report forest tile count, tiles bounded by multiple canonical reaches, and tiles with pairs of disjoint reaches that are not on the same downstream path. Report absolute chord-direction dot product mean/p90 for such pairs. This is a local one-tile spacing/alignment proxy, not a basin-scale measure of river parallelism; distinct branches can merge downstream. No new orientation-based cut or biome-dependent drainage rule. Report both controls so changes in forest composition can be considered. Runoff conservation remains checked. No change to runtime, graphics or canonical mask.

Use diagnostic results and local visual review of #1543 to decide whether an immediate receiving-water mouth criterion or a deeper physical routing correction is warranted. No speculative cut in this diagnostic PR.

CI: run only the two-seed diagnostic and the existing three-cut contracts; skip optional expensive workflows because no runtime code changes. Raw GA_WORLDGEN13C rows are emitted in test logs.
