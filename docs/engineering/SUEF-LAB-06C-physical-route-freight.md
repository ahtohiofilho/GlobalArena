# LAB-06C — Physical route freight and reference-capacity projection (2026-12-11)

Base #1062 / 2601a7730cce1c5194b1d3be9a39e0d51f3083eb. All three triggered workflows green (including Godot runtime smoke); focused job 149781907426: 111/111, 60.288s tests, approximately 138s total, 24 classes, zero extensive economic cases. Actual LAB06B activated AB=125, BC=50, pending AB=80 excluded, residual work=40, reference cost 1000000 -> 666666.

## Scope and authority

Existing PhysicalTransportInfrastructureRuntimeState owns committed transport stock; do NOT sum activated project money on top of that stock. LAB-06B subtotal is not another authoritative stock. Use existing EffectiveUnitFreightCost and EffectiveReferenceCargo (legacy R49) and existing detached universal finite capacity comparison. Do not select or replace a capacity law here; the authoritative FromWorld currently retains natural carrying-scale field for its fixed-unit compatibility path. The new diagnostic does not change it. Physical route cost is sum of per-traversal natural/capital-adjusted free freight; reference bottleneck is minimum reference scale, not actual throughput, congestion, a capacity ceiling, or a flow solver. Repeated crossings incur repeated cost but never a second stock. No maritime direct investment, tariffs or strategic label. Explicit economic coefficients in the test are vectors only; no calibrated physical seeder yet.

## Test

Reuse actual G48 crossing and existing activated project fixture. Build a standalone two-row natural transport inventory with explicit test costs/capacities/quotes, apply existing RecordMoneyInvestment using the activated subtotal as synthetic already-verified investment input once. No actual treasury/event execution or WorldState deployment. Observe natural, one upgraded edge and both upgraded edges. Check that improving a nonbottleneck lowers cost without improving route reference bottleneck; upgrading bottleneck increases both candidate capacities. Reverse and loop cost parity; missing/invalid inventory rejected, no detached stock mutation. World provenance remains caller responsibility, not established by matching topology IDs. Do not infer production calibration or integration.

## CI preflight

New isolated diagnostic types, existing LAB test class and docs only. No edits to canonical capital response, runtime inventory, economic solver, geometry, Godot or CI. No new world generation, no broad fallback authorization. Expect existing 24-class floor plus actual affected tests, no extensive economic cases. Existing workflows may still trigger by project path. Full integration/economic baseline required before production. No local compilation; draft, CI pending, no merge.
