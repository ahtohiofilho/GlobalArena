# PROVINCE-ECON-07E2 — Rejected-supply viability audit

## Baseline
PR #1958 at aa96beb79a5a41b15edd6a17361c6d1b1e8b4a58: four successful workflows, one focused benchmark passed. The benchmark intentionally allows blocked provincial financial closes as reported evidence, not accepted settlement. In matched cold, ground-only G96/G12, seed 104729, twenty civilizations, diagnostic freight divisor 10:

| Workers | Fine ms | Provincial ms | Unsold micro-goods | Total micro-goods |
|---:|---:|---:|---:|---:|
| 100 | 30.160 | 43.094 | 0 | 113007629 |
| 300 | 194.047 | 74.394 | 49301565 | 305591384 |
| 600 | 298.284 | 76.102 | 227061743 | 593994948 |
| 1000 | 755.438 | 104.437 | 528925862 | 974055699 |

All fine supply sold. Provincial zero negative returns does not validate the blocked groups. At 1000, 223 source groups, 1440 pools, 304 local and 70 coarse searches versus 1000 native searches, but only 45.7% sold. Do not call the timings a successful-cycle speedup.

## Code audit: an important additional discrepancy
The active native exact SUEF path calls the market with useBoundedSafeRoutes:true (FoundationRiverShadowMarket.cs). It applies SafeDestinationCapacity, subtracts prior deliveries and outstanding local supply, and locks the cap for each accepted route. In contrast, SuefProvinceMarketClearing applies the worst-case **entire planet's supply of that commodity** at each candidate destination. That screen is sufficient for safety, but not necessary. Its comment that this matches the native behavior is misleading for the current exact path. Local self-delivery is also physically zero-cost in the fine model, whereas a provincial representative quote may add both collection and distribution costs even for intra-domain commerce.

## Diagnostic implementation
Expose compiled quotes to an optional synchronous diagnostic observer, not to fine routing or a new market solver. For every unsold source group, independently derive the native safe destination capacity at the original quote cost. Evaluate residual capacity after actual baseline provincial deliveries. Compare a second hypothetical rate in the same seller's same connected local domain: accumulate proportional source and sink loads on already retained directional local trees using exact rational weights (common denominator supply times demand), cancel opposite flows on the same ground edge, price remaining directed load at frozen rates and round each component up. This does not make internal transport free and does not compute shortest paths per producer or consumer. It is a proportional full-group counterfactual, not necessarily the charge of the actual integer receipt attribution.

Classify each blocked group into no quote, global screen relieved by local cancellation, sufficient isolated residual capacity at original rates, sufficient isolated residual capacity with local cancellation, or remaining shortfall. Report original and adjusted capacities, native same-tile goods, missing coarse quotes for actual native sales, and native goods whose matched coarse group/pool quote is more expensive than the quantity-weighted exact native route. Reconcile all blocked quantities. Native reference sales are used only for offline diagnosis and never to generate a provincial quote or allocation.

The capacity sums are *independent per blocked group* with baseline deliveries frozen. They omit competing blocked groups and future reserved local quantities; they are not a simultaneously feasible rescue plan. A recovered global bound or isolated capacity is not a commercial close. No correction to clearing, allocation, quote policy, borders or runtime is made in this increment.

## Verification and next gate
Repeat the same four-population matched benchmark, with diagnosis outside timed samples; controlled local cancellation fixture checks original physical/tariff rates 6/3 and rounded netted rates 2/2 with nonzero actual movement. Check deterministic original plan and conservation as before. Focused benchmark, market clearing and local economy suites. No local compilation or measured new diagnostic result before CI. Next choose the least expensive bounded-capacity/reserved-local solution informed by the measured categories; preserve full sale, exact cargo, nonnegative reconstructed returns and existing seller knowledge rights. Do not use a zero-cost blanket exemption or fall back to a fine global search to conceal a failed provincial close. Keep checkpoint intact; no merge.
