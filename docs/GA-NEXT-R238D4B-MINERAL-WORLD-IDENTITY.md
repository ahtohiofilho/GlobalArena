# R238D.4B — Mineral-aware fine-first identity

Baseline #811 d9e547e897a3206b0694cacbb1525fb0ba3d8757:
all 24 checks passed, including the repeated calibration and native R213.

Canonical mineral signature encoding v1 hashes the algorithm/projection
versions, scale constants, sample count, seed, mesh parameters, profiles,
all 119 foci (including shape seeds), ordered focus-to-tile contributions,
and per-tile geological and accessible aggregate area and grade, plus
surface kind. Marine and sea-ice deposits are included in geological
evidence even though terrestrial access is zero. Numeric fields use
fixed-width big-endian binary encoding and SHA-256. Cache this digest on
the immutable Worldgen-owned fine geography, not on mutable game state.

Fine-first identity format 2 (GAFINE02) combines the complete physical
format-1 digest with the mineral digest. Runtime binding format 1002
distinguishes it from physical-only format 1001. Existing Compute() and
its format-1 encoding remain unchanged; ComputeWithMinerals() explicitly
opts in for a fresh world. Both are recognized as fine-first bindings.
RequireExact now compares the complete identity record, including tile
count, fine parameters, legacy signature and version, against regeneration.
The existing admission gate still rejects live-world rebinding.

Tests: four signed worlds, independent regeneration, changed sea level
with identical geological foci/contributions but changed accessibility
and signature, forged metadata/version/digest rejection, and two real
economic closes and exact replay under both identity formats. The replay
gate rejects the other identity on an already bound state. Cross-platform
workflow compares the four triples of physical, mineral and combined
digests exactly. Results pending, not claimed green.

No default Godot startup switch, production mineral commodities, changed
resource coefficients, save/load migration, or UI activation. Existing
economic reference hashes must remain intact. The opt-in binding is a
foundation for the next activation step, not a claim of full persistence
or compatibility of every gameplay path. No merge.