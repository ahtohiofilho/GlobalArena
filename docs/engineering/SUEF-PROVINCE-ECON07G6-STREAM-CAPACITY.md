# PROVINCE-ECON-07G6 — Stream exact destination capacities

## Verified G5 baseline
PR #1980 at ff4ac85d30a1d814d70d573440f970b97816e19b: 4/4 workflows, 20/20 focused tests, 12/12 state hashes per OS. Godot and depth execution intentionally skipped. Both hybrid and site-refined retained 15/15 full closes at original freight, with identical hybrid gross receipts and regional receipt counts to G4. Paired material projection on historical detached land-only fixture:

| Workers | Independent us | Shared us | Independent allocated bytes | Shared allocated bytes |
|---:|---:|---:|---:|---:|
|100|18310|3797|4771824|2456480|
|300|28605|10480|14422608|7407600|
|600|105054|53702|28837056|14792984|
|1000|179851|88928|48211216|24608064|

At 1000 workers exact shared projection cuts isolated measured median time 50.6% and allocations 49.0%. Hybrid full-turn median allocation 771250960 vs G4 794880984 bytes (difference 23630024). Whole-turn median time was 3.013 s vs G4 1.495 s in different CI runs; paired projection and allocation evidence support the change, not a whole-turn speedup claim. The G5 focused run included the separate matched G96 benchmark; possible resource contention is not measured causality. No new price, loss, nutrition or electricity rule.

## Candidate
The provincial market's bounded path previously constructed a dictionary of safe destination capacity for every admitted source/pool pair before clearing, then retrieved those same capacities during lot allocation and locking. Keep the exact native capacity formula. Compute each cap only as its source is processed (with separate evaluation for eligible reservation witnesses), carry the original cap in the temporary eligible buyer row, and use that cap when locking the shared destination price. Keep the eager all-pairs dictionary only as an explicit diagnostic reference, never the default. Preserve quote validation, canonical sorting, historical reservation control, zero-cost feasibility guard, residual capacity arithmetic, tax, cargo quantum, marginal allocator and final price. No pruning of destinations, no changed admission or route search, no market preference. Memory improvement is bounded by removal of the pair table; the remaining quote matrix and buyer allocation work still exist.

## Qualification
32 deterministic randomized fixtures across all four clearing modes (unbounded, bounded open, historical local reservation, zero-cost guard), varied tax including 100%, cargo quanta, wide BigInteger rates and shuffled input. Compare every supply balance, final pool price and receipt to eager reference. Independent commercial DTO stress: 1000 producers, 20 owners, 100000 admitted quotes, actual same-site zero-cost witness, heterogeneous positive rates, full sale; three paired warmed samples alternating order, exact row equivalence, allocation and time measurements. This synthetic market isolates capacity processing, not full G96 timing. Rerun actual original-rate three-arm coupled G96 ladder, existing local economy, clearing, mixed water and publication regression suites. Retain all strict gates. No timing threshold, no local run claimed. CI pending. No live activation or merge.
