# R241J — Asymmetric strategic calibration

## Certified base
PR #905, HEAD b4ac5a75: 28/28 workflows successful; R241I dedicated run 47257421625, 180 closes, deterministic replay. Both-autonomous policy accepted 65 move, 22 road and 19 productive funding orders. Strong-origin final food fell in all three freight profiles, while superior-destination profiles showed mixed cumulative effects. Cash alone is not wealth; food is not the entire economy.

## Experiment
Retain the six R241I profiles, seed, opening hash, signed geography, one worker per civilization, automatic births with inherited H, 15 turns, existing automatic allocation and policy. Add origin-autonomous/foreign-hold and origin-hold/foreign-autonomous. Re-run both original controls in the dedicated workflow: 24 arms, 360 closes, 720 owner closes and 14,400 owner-commodity observations. Roles are the canonical sorted owner IDs, not a change to world generation. Hold participants have no strategic edits or funding and remain on their origin. Retain all R241I kernel invariants and independent replay/quantum/nutrition checks.

Observe actual funding, movement, production time, per-owner settlement credits/income, activated and pending funded project capital, completed project count, cumulative recorded project work, output, receipt, imports, exports and gross revenue by all 20 commodities. Capital is recorded funded project capital, not a mark-to-market wealth measure. Compare each owner against its own matched hold/hold baseline. No required economic winner. Unilateral arms must exercise at least one strategic action across the matrix.

## Limits
Fixed seed, selected geographies, finite 15-turn horizon and unrestricted geography remain QA choices. Recorded project work is not necessarily identical to worker-time; candidate-level rejected opportunity scoring is not instrumented here. This identifies unilateral outcomes conditional on the counterpart holding; it does not isolate each action type or establish optimal strategy. No runtime, prices, freight coefficients, fertility or AI policy changes. Industrial/energy R2 remains deferred in #906. No local compilation or merge; CI pending.
