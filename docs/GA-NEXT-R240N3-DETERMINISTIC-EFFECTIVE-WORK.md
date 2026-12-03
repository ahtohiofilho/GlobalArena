# R240N.3 — Deterministic nutrition and effective work preparation

Base #877 a93084b: 2/2 workflows green; both native R240N.2 jobs reproduced exact full-food accounting, including zero cash result for both singleton openings. That boundary is an unresolved economic design choice, not a defect of H.

## Exact arithmetic contract candidate

Retain the approved root response and continuous dietary diversity from R240N.1. Use explicit conversions n_j in micro-S per whole commodity, food receipts q_j in micro-goods, and reference worker-time t in micro-turns. Let z_j=q_j*n_j and T=sum(z_j). For T>0:

- f=T/(1,000,000*t)
- delta=6/5*(T^2-sum(z_j^2))/T^2
- beta=b/c, with b>=0 and c>0 explicit
- Q=[5*c*T^2+6*b*(T^2-sum(z_j^2))]/[5*c*T*1,000,000*t]
- H_micro=floor(1,000,000*sqrt(Q))

Keep Q as a reduced exact rational and use the existing deterministic BigInteger integer-square-root implementation. There is only one quantization of H; no numerical gameplay ceiling or repeated intermediate rounding. A positive value smaller than one micro-efficiency rounds to zero; quantify this numeric boundary before authority. Zero food yields exactly zero H, distinct from missing evidence. No minimum efficiency, rescue, bootstrap or newborn policy is decided here.

For a productive interval of duration t_work in micro-turns, effective work numerator = t_work*H_micro. Keep the numerator in a common micro-turn x micro-efficiency domain and aggregate before converting units. Splitting a productive interval cannot change its total effective work numerator. The physical time budget, presence, demand, travel and population are not scaled. Work from a known nutrition reading at close N is eligible only for N+1; same-cycle and stale readings are rejected. The helper validates ordinal adjacency, not an authoritative worker-ID journal or persistent state.

## Validation and scope

Add 10 parameterized/fact test cases covering no food, trace intake, near-reference, reference, 30x, unequal conversions, mixed diet, exact root floor, large inputs, invalid evidence, interval conservation and prior-close eligibility. Native observer compares every existing R240N.1 worker reading to the integer result within one micro-efficiency (plus floating-point diagnostic tolerance) and projects a hypothetical full-turn effort from close N into N+1. Existing equal conversion 1 S/whole food and beta=11/25 remain experimental. Both native candidate runs must emit 58 distinct owner/close observations each. No claim that actual productive slices were scaled or next-turn output changed.

## Remaining activation gates

1. Specify and validate a per-worker persistent H ledger with explicit source-cycle identity, genesis/newborn treatment, death/removal and replay/hash/save behavior. Distinguish no prior record from genuine zero intake. Investigate zero-efficiency recovery with no artificial floor by default.
2. Select S conversions and beta through explicit calibration, not by equating S to market basket demand. Decide which work activities receive H, including construction, and where it enters economic AI marginal decisions. Integrate once; do not multiply geography/capital or physical time twice.
3. Validate closed-loop nutrition and effective production over actual trajectories with shortage, recovery, diversification and capital, including isolated one-worker openings.
4. Resolve reference-maintenance surplus versus full-consumption financial settlement and avoid duplicating nutritional/material penalties. Do not silently reinterpret the treasury or approve R240D.4/R240E.

No new coefficients adopted as defaults; no authoritative state, cash, production or degradation changes; no new market solve, local compilation or merge. CI pending.
