# WORLDGEN-CALIBRATION-01 — Physical land-height calibration

Base #1548: four green workflow wrappers, actual focused CI 16 passed (32 G48 preparations; optional Godot/depth/hash skipped). Calibration panel statistics below are based on logged data, not visual judgments.

| Metric | 13C | V3 |
|---|---:|---:|
| Mean mountain-category share of land (equal weight per seed) | 19.57% | 21.31% |
| Minimum / maximum seed share | 0.89% / 40.70% | 2.20% / 40.93% |
| Maximum seed peak above sea (raw) | 3395374 | 3464711 |
| Maximum sampled land crossing variation (raw) | 767917 | 1010771 |
| River count range | 324–1655 | 306–1564 |

V3 increased mountain-category count on all 16 sampled planets. Pooled mountain counts divided by pooled land tile counts in signed latitude bands (south to north): 27.32%, 23.02%, 21.77%, 21.13%, 18.99%, 16.30%; 13C 25.80%, 21.28%, 19.96%, 19.40%, 17.16%, 14.73%. A southern excess is present in this convenience panel but predates volcanism; the seed sample cannot establish a systematic latitude bug. Frozen land mountain share 28.76%, nonfrozen 19.15% (V3). The most mountainous seed by category is 4294967291; least is 123456789. 104729 and 20261013 remain familiar witnesses. No new macro shape, polar redistribution, mountain quota or river cut change.

## Candidate

User approved treating visual experiments as physical calibration rather than postprocessing. The existing 1.8x presentation is used as a matched candidate, not as an already approved balance value. Explicit mode DenseMicroReliefCalibrated starts from V3, computes the composed sea datum once and applies 9/5 scaling to positive sea-relative heights only, with integer nearest rounding. Keep the sea datum, original submerged samples, continental emergence, volcanic foci and raw geothermal map. All centers, corners and boundary samples use the same transformed sampler before thermal composition, terrain, runoff and retention. This preserves positive-height visual geometry of the prior 1.8x display up to raw rounding, **not** the previous climate, retained water levels, textures or actual cost. The existing thermal response is deliberately unchanged; its cooling and the resulting snow/runoff may be a reason to select a smaller factor. No automatic coefficient compensation. Existing domain checks remain; selected extreme and low-relief seeds exercise native startup and one turn. Actual longer-term balance is not yet validated.

The calibrated flag is bound in the physical signature and passed in the disclosed map. Renderer fixes amplitude at 1.0x in this mode, H cannot add a second height multiplier. Older comparison modes keep their prior presentation controls and identity streams. Existing natural energy hydro head for this new mode reads actual shared vertex heights, not averaged neighboring centers; legacy path unchanged. No new save recipe, no default migration. No independent logical planet.

Tests compare the prior V3 field, exact center/vertex/three crossing samples, coastline, volcanic identity, climate response, conservation, river mask, map raw heights, natural logistics stock/ground cost, construction, physical military effort/cover, hydro head and native first turn for four deliberately chosen witnesses. Existing continuous-preview and volcanic regressions plus existing Godot smoke. Godot smoke exercises existing scene rather than the new full G48 mode; local A/B still needed. Timing and broader gameplay are not established. Holdout panel remains reserved for subsequent independent validation of the chosen calibration. No merge.

Next: review CI climate, river and cost diagnostics before accepting scale. If this calibration does not preserve acceptable gameplay, use a smaller common kernel scale rather than visual-only compensation. Then independent holdout, bounded UX tweaks only where clearly beneficial, WORLDGEN-13D, integrated review and LOGISTICS-PHYSICAL-01.
