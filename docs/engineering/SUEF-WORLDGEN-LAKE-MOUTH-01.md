# WORLDGEN-LAKE-MOUTH-01 — Lake receiving body and tributary attribution

## Gate and calibration decision

PR #1550 corrected exact head 4c92ba415a32ecbb53f9cb6c2c39176aa65817cd: all four workflow wrappers green, actual focused CI 21/21. The fixed thermal response restores exact V3 temperature, frozen terrestrial counts and liquid runoff on all four native witnesses.

| Seed | Frozen centers (V3 / calibrated) | River reaches (V3 / calibrated) |
|---|---:|---:|
| 104729 | 3122 / 3122 | 306 / 303 |
| 123456789 | 1942 / 1942 | 1105 / 1087 |
| 4294967291 | 1541 / 1541 | 1305 / 1305 |
| 20261013 | 1066 / 1066 | 1304 / 1302 |

The user explicitly cautions against tuning on the most mountainous seed. Keep current 5/9 thermal response (equivalent positive-elevation coefficient 0.19444); defer proposed 0.160 until broader evidence supports it. Retain approved physical relief and isolated sea ice possibility. No more climate or geometry tuning in this PR. Holdout still reserved.

## Hydrographic policy

The user approved treating the lake as the main receiving body: tributary mouth at the actual entry, not a hidden junction on the submerged drainage graph. For each verified lake-to-outlet group, the largest entering residual flow (stable edge ID tie-break) continues the outlet course. Each other inlet gets min(its actual entry flow, inherited downstream branch mouth). Its upstream branches inherit the same normal weakest-mouth rule. The primary ocean-mouth attribution, local flow and 4/8/16M G48 reference cutoffs are unchanged. A one-edge tributary is valid if it meets the same flow rules; no length restriction.

Build on the existing edge-connected retained-water components, using the original directed residual graph. Reverse traversal from a dry-land outlet through same-component shore/submerged edges collects direct lake inlets. Distinct outlets of the same lake are kept separate unless physical connectivity is established; do not synthesize a merged discharge. Corner-only ambiguous contacts, components touching original ocean and paths involving visible dry lake-to-lake contacts remain on existing attribution. This conservative scope avoids inventing paths and is measured by coverage diagnostics. No flow rerouting, added runoff, altered lake footprint or evaporation, changes to sea ice, renderer or per-turn work. Classification-only mapping and canonical mask are tagged in the physical signature. Opt-in at the current DenseMicroReliefCalibrated mode; historical comparison modes and save recipes retain existing behavior.

## Tests and next step

Synthetic example: small inlet wins submerged junction owing to local accumulation; after attribution its own 6/8/10M entry decides the threshold. Preserve downstream branch exclusion despite larger inlets. Four matched native G48 retained worlds compare unchanged raw edges, lake geometry, losses, terminal discharge, signatures and actual inlet-to-outlet witnesses, main inlet ranking and canonical mask. Log resolved/total direct inlets, multi-inlet groups, small inlets removed, total added/removed. Not every lake is guaranteed a resolved group; confirm real coverage, not just synthetic success. Existing physical calibration native turns and continuous-volcanic regression retained. Test-only visual smoke not required for this kernel classification change; depth, hash and Godot wrappers skipped under explicit CI plan.

No merge; no visual claim about the originally annotated green reach, whose exact edge/flow was not identified. Next inspect CI diagnostics, independent 16-seed holdout on the current candidate, only high-ROI visual tweaks if warranted, WORLDGEN-13D, integrated review, LOGISTICS-PHYSICAL-01.
