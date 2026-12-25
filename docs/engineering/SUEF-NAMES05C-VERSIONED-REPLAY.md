# NAMES-05C — Versioned civilian replay naming commitment

Base #1871 / d08515cc83cacd93b787d6181c0abbe35b7b8639: four workflows successful; focused 30/30 (51823978005), actual Godot naming smoke (51823978011). Actual exact G12 two-turn replay reconstructed seven provincial names and matching learned knowledge. Depth/state-hash intentionally skipped.

## Archive compatibility

Exact civilian command archives now write wire version 2. Keep the existing magic, physical topology, genesis hash and accepted command/closing-hash records. Add eight uint32 naming versions after the genesis hash: commitment schema, personal catalogue, personal grammar, personal assignment, toponym catalogue, province assignment, first-presence policy and learned-name policy. Add a 32-byte SHA-256 commitment at the end. Fixed overhead 64 bytes per archive, not per turn.

The commitment has a distinct domain and explicitly ordered fields, including accepted world hash and bound seed, surviving workers' stable identities, inherited linguistic origins, matrices, grammatical forms and actual generated names, complete permanent province name assignment and first naming owners, plus each historical observer's ordered learned province IDs. Recompute from trusted accepted replay, not from an imported presentation snapshot. No additional canonical economic hash sections or changes to names, identity rules, visibility or gameplay. Not a signature/authentication mechanism.

V2 fails closed for unknown naming versions or mismatching reconstructed names/knowledge. Future changes require a version increment and historical implementation or explicit migration; no claim of automatic restoration under arbitrary future catalogues. V1 remains readable with existing economic replay checks and current naming rules, with no retroactive display-name guarantee; writing any accepted restored publication emits V2. These are exact civilian replay archives requiring trusted prepared genesis and rules, not standalone save games or mixed military/civilian archives.

The commitment is computed on archive write/read, not every turn. It uses temporary serialization proportional to the naming state; not benchmarked. Only final naming state is committed, not per-turn display snapshots. Current twenty matrices and existing linguistic inventories remain unchanged.

## Validation

Extend real G48/G12 calibrated exact replay fixture: verify final digest equality and byte-for-byte V2 rewrite, reject all eight independent version mismatches, corrupted digest, truncated and trailing archive data. Reconstruct former V1 wire layout from identical verified command/hash records, read and upgrade it to byte-identical V2, and verify deterministic continuation after restore. Existing exact civilian, learned knowledge, personal names, province assignment, funded growth and owner-scoped presentation regressions requested. No local C# compile/test. New head awaits focused CI; Godot/depth/state-hash explicitly skipped because archive format only, no canonical or graphical behavior change. No merge.

Next gate: integrated naming homologation and explicit residual limits (military-only presence/commander presentation and combined capture/birth lifecycle where supported). No new linguistic matrices or expansion of gameplay scope.
