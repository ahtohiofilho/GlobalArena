# PROVINCE-ECON-07B5 — Local access costs

## Baseline
PR #1947 at 6f32f017dc6506dcc523ec198ead239b25fbd79a: four successful workflows and eleven focused tests. Actual G48/G12 witness for previous consumption: prior 1, next 2, five historical domains, 32 local searches, gross reconciled, pre-settlement and unchanged state. Godot, depth and cross-platform state hash execution intentionally skipped. Keep the functional checkpoint and original engine untouched.

## Economic access inside a province
The anchor is an abstraction, not a free teleportation point. For each commodity and owner-admitted local domain, preserve sparse production and demand quantities grouped by actual site only inside the physical module. Reuse the two directed shortest path trees already computed for corridors, and derive separately:
- source-to-anchor physical cost and seller tariff, weighted by gross production at each site;
- anchor-to-sink physical cost and tariff, weighted by gross demand at each site.

Retain exact integer numerators and denominators rather than rounding. Divide by the corresponding positive gross quantity to obtain the indicative rate per whole cargo in the existing half-money-micro convention. A commodity's constant cargo conversion cancels within its own weighted mean; money settlement still requires actual cargo and actual accepted quantities. Zero production or demand yields zero numerator with no defined mean. Never sum heterogeneous goods into a single physical rate. Export only domain/commodity and quantities/rates, no physical site or route. Existing corridor quote contains the anchor-to-anchor legs; do not add these again as internal access.

Active domains without border contacts now receive an internal anchor as well; use the historical consumption policy and current reference demand fallback, initially the lowest real economic site if no positive demand. Empty isolated domains receive no anchor. An isolated active domain acquires no fabricated external route. Transit domains retain their border anchor. Two searches per active or border-connected domain; no per-producer/consumer pair search. Use existing routes and positive directed cost assumptions. No persistent cache.

## Validation
Twelve focused tests expected (eleven previous plus a synthetic directional weighted-cost witness, per-item aggregation including maintenance and isolated activity). Actual G48/G12 opening checks quantity reconciliation, nonnegative cost signals and search bound; following opening retains prior consumption selection. Native engine, canonical state, prices and UI untouched. No local compilation or new benchmark measured.

## Limits and next gate
Averages use gross quantities, not actual settled allocations. They are signals for a future market, not certified marginal prices, realized freight or payable toll receipts. Do not impose physical passage through the anchor for every local sale: that would charge artificial detours, especially for production and consumption on the same tile. Nor may every seller use an owner's foreign demand access rate without checking their own rights. Actual local allocation and shared-resource load accounting still require a feasible witness; aggregate source/sink weights must not be used as final receipts. Evaluate local same-domain settlement and transit alternatives, then aquatic/mixed connections. Do not add a global per-tile solver to the experimental engine. No runtime activation, merge, or claimed speedup.
