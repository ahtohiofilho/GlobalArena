# GA-Next R238C.1 — Forestry climate response

Baseline: #802 82da14b; conditional on outstanding climate CI repairs.
User approved correcting climate-independent wood. Preserve stone, minerals,
geological land, maritime ice, altitude fields and logistics.

Wood potential = base output × unfrozen fraction × moisture factor, with
fixed-point arithmetic and truncation. The unfrozen fraction is shared with
agriculture and rendered snow. The moisture factor is zero at/below 100000,
linear until 750000, and one thereafter. These normalized-index thresholds
are candidate calibration, not an approved forest biome distribution.
No stock, depletion, replanting, new biome or separate absolute-altitude
penalty. Temperature already includes altitude cooling; agriculture already
includes local slope. Future movement/infrastructure grade costs are out of scope.

Signed production policy supplies the same wood potential to actual output,
automatic opening-output ranking, manual eligibility, AI adjacent and productive
opportunity ranking, and terrain widget. Generic forestry with a configured
signed agricultural policy also uses the same factor. Legacy paths without
that policy remain unchanged. Tests cover boundary and mixed inputs, overflow,
actual canonical worlds and native terrain readout.

R238C baseline CI revealed an obsolete fixed-point rejection expectation
in R22811ACompareDistributionContractsAfterTravel manual-fixed-point, and
a persistent UI regression run failure. Do not waive or silently replace
historical hash fixtures. Investigate and validate climate-dependent economic
regression and replay before treating the new chain as an accepted baseline.
No merge or production launch approval.
