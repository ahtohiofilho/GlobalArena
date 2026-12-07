# R246D1 — primitive river corridor diagnostic

Parent: R246C11 interactive logistics QA (#991). Operator observation: at turn 81, a
regional trade corridor appears to avoid a navigable river despite zero logistics
investment. The actual opening quotes, endpoints and audited witness have not
been captured. Do not infer the cause from the screenshot.

## Gate

This first increment is test-only. Signed seed 20261012, G(3), actual primitive
R246C11 freight references and nonlinear autonomy, no capital. Select a real
connected river-only walk between distinct bank tiles with a ground fallback,
independently of price. Compare the exact unrestricted route with the exact
route excluding river navigation. Keep transverse resistance in both arms.
The fixed river walk is feasible, not necessarily the globally cheapest river
walk. No forced market allocations.

Print free-flow access and longitudinal components, then five exogenous cargo
levels, 0–2 whole cargo units, imposed on that same fixed walk. For each level
evaluate one next-turn congestion update from zero prior surcharge, smoothing
denominator 4. Separate bank-only and river-half-only charges and verify their
additive recombination. The comparison uses the same fully unconsolidated
ground condition (25% independent addition) in all loaded arms, including
the zero-cargo control; the first base row excludes consolidation as well.
The alternative route has no imposed prior cargo of its own. This is not
an equilibrium, replay of the operator's turn 81, or predicted market flow.

All route quotes are half-money-micro per whole cargo; cargo and capacity are
cargo-micro. Preserve exact quote ordering and unchanged state hash.
Report actual river capacity range, best route and no-river route; no assertion
that a river must win. Selection uses a small fixture to avoid expanding
the existing CI workload materially.

## Decision gate

If the zero-history river walk is already expensive, inspect topology, access
cost and natural travel costs before congestion calibration. If the penalty
emerges with imposed load, quantify the reference capacity and longitudinal
sensitivity before trying a separate capacity sweep. Do not change the exponent,
sensitivity, consolidation, autonomy, construction or operating profiles in
this PR. The exact interactive scenario remains open; obtain its audited
origin/destination, opening loads/quotes and actual route witness before
claiming root cause or changing production defaults.
