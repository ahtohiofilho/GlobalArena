# REC-PE6C5E — Operational multi-civilization expansion validation

Baseline PR #1389, all workflows passed. Exercise the real player/AI controller with two distinct civilizations, each retaining two residents at its own generated founder market. No fabricated treasury, route or economic outcome. Four accepted turns rotate one bounded provincial slot across both owners; compare exact native no-order hash and every treasury, explicit AI deferral, owner isolation and review budgets. A deliberately high test-only margin isolates rotation from movement selection.

Roundtrip both native economic replay and v3 player continuation, verify next-owner rotation and exact hash parity. Return to zero margin and compare the selected owner's collective result with a single direct native review, including owner/province admission for any submitted movement. At least one actual multi-owner market screen must run; the test does not require profitable expansion or an international shipment on this particular seed.

No production logic, canonical schema, default game recipe, policy or spending rule changes. The existing single funded commitment, stationary travel gate and lack of a proven profitable funded selector fixture remain explicit limits. CI: provincial expansion and multi-owner sequential market. Godot/depth/statehash skip gates.
