# MILITARY-11 — Tactical catalogue integration

Base #1447: four successful workflows at b7e0460ab15fe7064226e77d1c3f5294d9ab151e.

## Contract and behavior
- An explicit tactical profile belongs to the immutable unit definition. A catalogue is either entirely legacy or entirely explicit; mixed definitions are rejected. Runtime units retain their existing type identity and integrity; profile lookup validates type and industrial family without creating another state ledger.
- In explicit mode the profile mobility supplies the ground crossing effort budget per cycle. The existing ground movement policy remains the enable gate; legacy catalogues retain their original common speed. Zero mobility and non-land movement fail closed. The numerical unit remains provisional and is not a final physical distance calibration.
- Existing stationary adjacent land engagement validates the directional target mask. Retaliation only occurs if the defender can engage the attacker. The existing exchange coefficient remains the damage law; positive attack and range are not yet quantitative damage/distance modifiers, and protection is not yet used by the exchange.
- Ground infrastructure attack requires ground-target eligibility in explicit mode. Current land-only acquisition admits explicit land profiles with an existing ground industrial family; other explicit profiles can be defined but cannot yet be deployed. This avoids silently placing naval, aerial or submarine units as ground units.
- No changes to historical legacy policy identity bytes, archive command layout, or world hash format. The explicit catalogue adds its own identity prefix and encodes all six profile fields in canonical type order; the existing archive policy digest rejects changed attributes. No automatic migration of an old archive into a different catalogue.
- The existing economic acquisition, maintenance, integrity and time-weighted demand mechanisms are unchanged except for the actual crossing duration when explicit mobility differs.

## Validation
Pure tests: complete catalogue, order-independent identity, changed attributes, legacy mode, movement gate, directional engagement and retaliation. Existing two-owner native test now uses explicit profiles, verifies mobility differs from legacy speed, retains infrastructure and territorial control coverage, and rejects replay with changed attack. Existing industrial native test remains a legacy regression.

## Scope limits
No new occupancy capacity, multihop, simultaneous movement, range routing, differentiated numerical damage, detection, naval/air deployment or UI. Next increment must update acquisition, movement and territorial control coherently before admitting multiple units per band. Three land units is an experimental capacity, not a canonical balance decision.

Focused CI and cross-platform state hash only. Godot/depth skipped; no full suite, local compilation or merge.
