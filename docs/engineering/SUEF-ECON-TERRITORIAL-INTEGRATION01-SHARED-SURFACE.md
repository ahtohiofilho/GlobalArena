# ECON-TERRITORIAL-INTEGRATION-01 — Shared surface hypothesis

## Motivation and scope

Operator manual G96/G12 seed 920218352: agricultural concentration, distant wood production, negative cash despite strong nutrition for most workers and reduced nutrition for wood worker. This is a useful stress observation, not proof of the cause; actual receipts, logistics and maintenance remain to be reconciled. The operator approved multiple activities per tile, map representation of dominant activity plus secondary icons, and a universal physical competition model with capital and labor; no manually assigned parcels, new administrative subsidies or pair-specific penalties.

Audit: the active FoundationTileProductivityLaw uses G, productive time N and surviving normalized capital K, with H separately in work W. SuefTileProductivityProjection currently rejects mixed commodities; worker admission, specialization and calendar enforce this. The older FoundationTerritorialProductionLoads/Response has weighted productive time pressure but no permanent physical capital footprint and is mutually exclusive with the active tile projector. Do not multiply both existing responses. Capital title is already typed by node/activity/mineral; it is not a land area. Crop alternatives share agricultural capital. Do not split identical asset uses to obtain a second technical response.

## Candidate, not a calibrated physical law

A positive measured usable surface A is shared by exclusive, physically measured installed footprints F_i and incremental operating claims O_i (area required outside the already counted fixed footprint). Both use the same physical area unit. O_i is a future projection of actual work and technology; not a conversion from currency, not a default hectares per worker. An idle installed footprint still occupies area. If sum F_i > A, the opening is inconsistent; reject the detached input, do not redistribute or silently clip installed structures. No such rejection is introduced into gameplay here.

R = A - sum F_i. When sum O_i <= R, each incremental claim fits; otherwise allocate the remainder proportionally to the area claims. Actual occupied area B_i = F_i + R O_i / max(R,sum O_i), with zero additional allocation when R=0. U = A - sum B_i >= 0 is unused area. The surface available to i is B_i + U = A - sum_{j != i} B_j. U is potential slack, not a second allocation. Only actual B_i plus U conserves area. No priority by commodity or order; all simultaneous claims follow the same rule. The proportional rule is a candidate to test, not a conclusion about actual parcel boundaries.

t_i = (B_i + U)/A. Generalize ONLY the crowding term of the existing response:

P_i^2 = G_i^2 * 2 N_i (1+K_i) / (1+K_i+(N_i/t_i)^2).

Effective production uses the same prior-nutrition work W as the old law; no second application of H. If t_i=1, return the current exact law. If t_i=0, surface-dependent production is zero. No effort gives zero production. Increased external footprint cannot raise a group's output at fixed inputs; capital can improve technical response without automatically increasing land footprint. Treat proportional allocation and replacement of the crowding term as explicit modelling decisions, not empirical calibration. Same-area-unit invariance and arbitrary-precision rational roots are tested. There is no new land price, economic penalty, welfare transfer or budget restriction.

## Missing physical inputs and next gate

Worldgen exposes usable areas, but installed monetary tiers are not physical footprints. Need audit of existing surface categories, installed technology/asset physical extent, incremental operating requirements and overlap semantics before assigning coefficients. Distinguish surface use from underground deposits or other compatible resource pools; this candidate is only one mutually competing surface pool. Do not infer that a miner and a farm share 100% of their geographic resource base. Preserve physical infrastructure and work time, avoid pressure twice and prevent artificial benefit from splitting the same activity/asset. Do not create subtiles or a new administrative authority.

Next: compare real geographic area and capital/labor semantics, define admissible footprint projection, test concentration versus dispersion with matched economic receipts and longer horizon. Keep financial solvency as a separate structural issue: need, affordable demand, delivered goods and settled debits must reconcile. No actual market, state, calendar, gameplay, worldgen or UI change in this increment. No legacy hash changes expected; CI focused on new and prior pure math contracts only.
