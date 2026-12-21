# WORLDGEN-14B — Evidence and full-resolution morphology audit

Base #1598 exact head 255eadb445a4152d8635307e69ee8b6a7986edea: 55/55 focused tests and all four workflows green (two expensive scopes skipped, Godot ran). Focused run 50700094880 returned all 128 GA_PLANET_MODEL rows.

## Measured G18 results

Each row aggregates 16 identical calibration seeds. Percentages are cell proxies.

| Model | Largest landmass range at 35% land | Mean small+medium island land share | Mean coast edges per land cell | Largest landmass range with 20–55% varying land |
|---|---:|---:|---:|---:|
| CurrentParent | 37.0–80.6% | 5.12% | 0.833 | 36.4–88.4% |
| BalancedMultiscale | 21.8–87.6% | 4.36% | 0.785 | 40.0–98.9% |
| RiftedMultiscale | 30.2–87.9% | 5.35% | 0.845 | 31.0–98.0% |
| ArcBelts | 19.8–82.6% | 5.27% | 0.904 | 26.7–97.1% |

Balanced and ArcBelts broaden the continental concentration range at fixed land fraction; the variable sea percentile helps produce almost unified continents. The archipelago hypothesis is not yet strong: even ArcBelts has only about 5.27% mean small+medium island area at fixed land fraction, versus 5.12% control. ArcBelts improves coast density but does not prove island chains visually. Preserve the four controls/candidates instead of declaring a winner by a single metric.

Strong brown accent (weight >= 0.60) across the four snow-free/nonwetland review seeds fell from 3686 to 2093 cells (-43.2%), with unchanged onset. Seed 20261013 fell from 1959 to 1307; 20261014 from 759 to 184. Godot palette contract passed. No additional palette change here.

## Fifth morphology experiment

IslandChains weakens and shrinks the broad continental impulses, doubles the regional pair count at smaller radii, strengthens regional/local relief, and triples the number of paired curved arc chains. Seed-dependent strength remains continuous. Same positive/negative integral cancellation, not a land or island quota. This addresses the measured lack of a genuinely island-oriented alternative; it is a hypothesis pending results. Reuse the same G18 screening (160 rows with the fifth model).

## Full-resolution comparison

Use an explicitly detached PrepareMorphologyAudit entry, not an unversioned save option. Every model substitutes only the parent elevation field before existing nonlinear amplification, volcanoes, common sea percentile, shared sampled relief, temperature, retention/equilibrium, outlet erosion, connected ocean, effective moisture and sparse river selection. CurrentParent retains the historical code path; compare its physical signature to normal Prepare. No new Mode enum entries, no changes to legacy recipes.

Full G48 at 23042 cells: four calibration seeds (historical 20261013/14, 104729 fragmented and 987654321 ocean-rich trial), five models and two sea policies = 40 preparations plus one exact baseline check. Report emerged versus final land components, largest landmass, island sizes scaled from the G18 area proxies, ocean/coast and inland depression counts, relief climate indicators, lakes, river count and water balance. Cell counts and coast edge count are proxies, not exact surface areas or kilometres.

Begin navigation audit using actual current free directional rates relative to sea, hydraulic head quantiles, quoteable river counts, unfrozen ocean mouth contacts and flood through the same qualified river joins. Report physically ocean-connected reaches, not an economic profitability or ship-specific range claim; do not traverse lakes in this military graph. Negative sentinel -1 means no samples for a quantile. No resistance retune. Full slope-length, loaded work, continuous route costs and erosion calibration can follow after morphology selection.

Next: inspect full-resolution metrics and compare the promising models visually, then independent 16-seed holdout. Keep the current production generator and river rules untouched until review. No merge; CI pending.
