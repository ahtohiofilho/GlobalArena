# MILITARY-12 — Bounded ground formations

Base #1448: all four workflows successful at e56895eed7279be20da253373a9ef464514854f2.

## Native behavior

An explicit tactical catalogue may opt into ground capacity of two or three units per physical tile; default remains one, including all legacy configurations. Three is the provisional experimental upper bound, not a final gameplay balance. Native acquisition and relocation use the same runtime slot check. Only active units consume slots. Multiple ground units must belong to the same civilization; mixed-owner military presence (even allies) is deliberately deferred pending a control/cooperation rule. Non-ground deployment remains outside this increment.

Arrival reservations are checked against all active post-purchase opening occupants plus all requested incoming units. Departures do not release opening slots within this cycle. This preserves the conservative existing movement semantics and avoids making admissibility depend on execution order. A batch exceeding capacity is rejected atomically rather than choosing a winner. Multiple compatible arrivals at one tile are now admitted. The next simultaneous movement increment must replace conservative reservations with deterministic conflict resolution, including swaps and opposing arrivals.

Territorial control projects one row per occupied physical tile, with sorted active garrison identities; the lowest active identity remains the existing representative field. Loss of one member does not remove control while another remains. No new territorial ledger, province ownership or economic restrictions. Maintenance demand is still attributed independently by unit and time-weighted physical tile. Capacity is included in the existing policy digest only when expanded; legacy identity bytes, command encoding and state hash formats remain unchanged. The runtime state validator enforces the provisional absolute ceiling and the configured policy checks the actual opening occupancy.

## Validation

Pure catalogue and slot tests cover capacity identity, default compatibility, inactive units, saturation, mixed owners/families, stable garrison order and continued control. Native two-owner scenario branches from acquired state, purchases two additional same-owner units, rejects a fourth, moves two into one adjacent tile, joins the remaining member, verifies individual demand conservation and fiscal identity, rejects replay under a different capacity and checks deterministic replay continuation. Existing hostility, territorial occupation and legacy one-slot native scenarios remain.

## Limits

Only the ground portion of the surface band is enabled. Aerial and submerged co-location require their own domain-aware deployment and traversal, without another world graph. Simultaneous hostile encounters, mixed allies, multi-hop, differentiated combat, final slot balance and UI remain out of scope. No full suite, local compilation or merge. Focused tests and cross-platform state hashes only.
