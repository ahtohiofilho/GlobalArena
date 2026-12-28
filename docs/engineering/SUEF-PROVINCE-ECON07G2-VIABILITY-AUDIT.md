# PROVINCE-ECON-07G2 — Original-rate viability diagnosis

## Verified G1 baseline
PR #1976 at 2e44282ee3e5e1f30345efdf7f07424e604e8be0: 4/4 workflows, 19/19 focused tests, 12/12 canonical hash tests on each OS; Godot and depth execution intentionally skipped. The scale diagnostic itself passed, but only 3 of 7 attempted coupled closes qualified. At 20 workers the three turn times were 491.146, 221.121 and 81.329 ms; the third turn operated 15 generators, delivered 1,500,000 microenergy and had no lines. Preparation was 50.157 s (separate from turn). CI contention and first-use costs affect readings.

| Workers | First turn attempt ms | Blocked supply groups | Unsold microgoods | Status |
|---:|---:|---:|---:|---|
|20|491.146|0|0|qualified|
|100|41.274|3|2062306|blocked|
|300|138.288|36|51845258|blocked|
|600|293.426|66|199470344|blocked|
|1000|346.315|118|513625015|blocked|

Blocked durations end at market clearing, before endpoint settlement, consumption, history or publication. At 1000 workers, calendar 143.690 ms, logistics opening 48.305 ms, mixed preparation 81.382 ms, market 5.457 ms, empty-generation electrical phase 1.923 ms. Do not interpret as full-turn performance. Earlier E1–E8 used divided freight rates; no inference of equivalent viability under original freight is warranted.

## Matched diagnosis
Before optimizing processing or changing market structure, establish the native fine reference on the same actual frozen genesis calendar and rights for each blocked scale. Preserve original rates, commodity mass, taxes, demand, grid projection, and gateway budget. Recreate the current provincial candidate and require an actual unsold group. Run the native exact market only as a detached control, reconcile its accounting and total production. Report separately if the native self-demand prerequisite fails. No control result enters the provincial state.

For each blocked source group compare quote coverage, native same-tile sales, representative cost versus native actual cost, available standalone capacity versus final shared-price locks, and zero-cost quote availability. As a separate counterfactual, keep native actual sale quantities and physical costs but compute the common provincial price implied by those quantities; report negative native sales at that hypothetical pooled price. This isolates price aggregation from route estimate inflation; it is not a candidate feasible allocation. Independent residual bounds are not a proof of simultaneous feasibility. Report commodity and population totals. No changed economics, forced local sales, discounted freight, invented routes, or fallback. Test preserves the strict published-close gate and the actual coupled scale ladder.

## Next decision
Use measured evidence to choose a general physical-side DTO refinement (e.g. preserving zero-distance opportunities or splitting heterogeneous access/price pools), only if justified. Do not assume the previous zero-cost lock correction suffices when whole source pools have positive representative rates. Do not optimize the electrical network further based on a blocked, mostly unpowered benchmark. Full-scale coupled performance remains unqualified. CI pending; no merge or live activation.
