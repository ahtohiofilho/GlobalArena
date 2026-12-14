# REC-TPA — Shared territorial production and productive capital capacity

Approved conceptual direction, 2026-12-14. Expansion is an emergent economic choice, never a population quota, minimum/maximum threshold, territory bonus or required outcome of a diagnostic. Human strategic expansion remains player-directed; local economic automation and AI strategic expansion are distinct. Preserve local market freight advantages and capital accumulation. Do not use total monetary wealth as a measure of occupation of space.

## First exact candidate law (not runtime policy)

For geographically conditioned technical reference output G, primitive efficiency s, surviving commissioned productive capital I, positive monetary reference K, aggregate actual productive labor using the asset L (worker-turns), shared territorial pressure P (weighted worker-turns), territorial reference C and target exposure e:

    P = sum(weight_a * effort_a)
    q = floor(G * sqrt((s^2 + I/(K * max(1,L))) * C/(C + e * max(0,P-1))))

All weights and exposures explicit in [0,1]; C >= 1 worker-turn. The first equivalent worker has no territorial discount; the reference is not a hard ceiling. Fractional work contributes fractionally, no per-worker truncation of weighted effort. Zero exposure removes the territorial effect; zero weight removes contribution to this pressure pool. Only labor actually using a productive asset dilutes its capital; workers in unrelated activities do not dilute that asset. Clamp L at one equivalent worker to avoid granting an artificial productivity multiplier when the first worker is only part-time. The clamp and square-root territorial response are initial implementation choices, not calibrated parameters. One final integer square-root floor. G excludes primitive efficiency, duration and H, which must not be applied twice. With L<=1 and P<=1 the existing capital law is exactly recovered. No change to freight response, maintenance, depreciation, nutrition, prices, demography or legacy code paths.

For homogeneous labor and positive geographic potential, the continuous aggregate production grows with diminishing increments under the proposed law for fixed stock and reference; discrete rounding can affect individual marginal increments. Test representative domains and exact floor, not a claim that all mixed-activity aggregate value must increase. Shared pressure can reduce another activity's output; unlike quantities must not be added as economic value. Capital per worker restores the same capital multiplier under proportional investment, but does not erase territorial pressure. Distinguish physical competition from existing market-price and maintenance feedback. No artificial positive production floor.

## Integration gates

A: standalone exact law and focused contracts only. No caller and no default gameplay coefficient.
B: explicit resource/asset exposure mapping and aggregation from actual productive calendar slices, not closing headcount or invested money. Agriculture shares capital across crops; stone, mineral deposits and forest must be keyed correctly. One shared territorial pool initially can be a simplification; no universal penalty on all activities. Assess whether contribution and exposure weights should differ; calibrate and verify geography/resolution normalization (tile area and natural potential). No coefficients approved here. Nonproductive construction, travel, idle time do not count as productive effort; future physical footprint constraints require separate design. Preserve existing exact legacy recipes and deterministic arithmetic.
C: opt-in native production integration, with pre-close allocation using consistent forecast effort and accounting for changes to all affected outputs, then actual calendar-derived loads for settlement. Prevent order-dependent allocation artifacts and double-counting H or capital. Explicit policy/recipe and replay compatibility.
D: update nutrition allocation, population, local opportunity/investment and expansion estimators to use same law, including stay and incumbent opportunity costs; disable unsupported comparisons rather than mixing economic regimes.
E: coupled calibration and performance/knowledge-safe admission, then local autonomous management and separate strategic AI. No target profitable expansion, no forced demographics or hard cap. Validate meaningful marginal choices, real cash and costs, stability, multiple seeds, and concentration as legitimate outcome.

This branch is based on the last green #1284, independently of the repair of #1285. Integrate after both branches are validated. Two focused test classes. No merge.
