# AGRICULTURE-WATER-01 — Shared environmental water availability

Base #1883 4f59fd3fff3fa47ca59ea063795ff7745df2bd6a: five green checks, 70/70 tests. #1884 crop-driven recoloring superseded (wrong direction of causality). The owner explicitly requires natural climate and vegetation to precede agriculture: the six crop curves express differential suitability, not absolute immunity to water scarcity.

## Law

Use already approved historical moisture productivity curve on its dry limb as common water availability W(m)=MoistureYield(min(m,650000)). Wet limb not applied again: excess-water specialization already belongs to each crop. Reuse historical 5% residual at zero normalized moisture index, not literal waterless agriculture. No new tuned coefficients. Actual natural output = previous natural quote (unchanged six crop responses, snow, cultivable area) × W, fixed-point floor at the final multiplication. The common factor cannot alter exact crop ordering except integer ties, and does not change any quote above 65% moisture. A desert under current environmental moisture classification cannot exceed 40% of the configured natural crop reference. This follows from the shared climate, not from a visual band dependency. No presentation code, vegetation, terrain classification, world generation, founder score, trade parameters, crop reference or subsistence thresholds changed.

Apply on authoritative recomposed geometric production path, including retained lake/coast area and detached candidate projections of it; leave historical native and older audit paths intact to preserve their contracts. Do not claim that the old native military shell has been migrated. Earlier experimental recomposed archives may require their original branch, because regeneration uses the new production law.

## Verification

Synthetic exact dry sorghum and zero-index witness, monotonic bounded common factor, wet-side identity, all six natural quotes for every terrestrial tile on the same G96 GeologicalHistory seed 104729, old/new per-band statistics, former founder tile 18465 predicted 1458937 -> 519542, no desert founders under unchanged minimum, exact joint founder-score oracle and 24 actual founder scene. Native compatibility, terrain, scoped player, replay/economic integration regressions. Compare economic effects before declaring balance homologated: reducing dry productivity can affect growth and market surplus. CI and local inspection pending. No merge.
