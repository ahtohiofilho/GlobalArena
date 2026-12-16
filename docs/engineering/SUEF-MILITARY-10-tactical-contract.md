# MILITARY-10 — Universal tactical contract

Base #1446: four successful workflow runs. User approved the lean military proposal.

## Architectural decision
One physical tactical tile graph, with four unit domains (land, surface naval, air, submarine) and three derived logical occupancy bands (surface, air, submerged). No replicated graphs or separate world maps. Terrain and traversal are domain-specific; only actual active land presence can control land. A directional target-domain mask expresses cross-domain compatibility, not detection, legal attacks or retaliation. Land and surface naval share a logical band, not necessarily a legal terrain or a final slot capacity. Transported land units must not control land while embarked; effective domain/embarkation state remains a future transition rule.

Four immutable type attributes: attack, protection, range, mobility. Runtime integrity remains the existing single dynamic operational state. Integer reference units are provisional; no balance values or map-distance conversion are set. The existing economic basket, acquisition, industry, diplomacy, degradation, territory projection and replay remain authoritative.

## Implementation sequence
1. Pure validated domain/profile contract and tests (this PR).
2. Integrate explicit profiles into the trusted catalogue and version identity/replay; no inference of air or submarine status from industrial family. Keep previous configurations compatible.
3. Replace exclusive opening occupancy with bounded deterministic per-band occupancy; experiment with three land units per tile, not a final balance rule. Update purchase, movement, and control together to preserve invariants and avoid hostile land co-occupancy at close.
4. Resolve simultaneous orders using bounded discrete phases and common opening snapshots; extend movement/engagement to collisions, swaps and multiple participants. Use directional target compatibility, range and terrain; aggregate damage before application. No processing-order advantage. No continuous simulation.
5. Integrate terrain, logistics and infrastructure with differentiated attack/protection/range/mobility; validate ancient as well as later-era interactions before catalogue balancing.
6. Abstract transport by default, temporary maritime embarkation, domain-specific traversal and detection; specialized capabilities only when meaningful (including possible electronic warfare). UI and cheap hierarchical AI after native invariants are verified.

## Non-goals and limits
This increment is a pure contract, not yet connected to the active catalogue, runtime, occupancy or combat. No gameplay changes, new archive version, independent state ledger, final damage formula, new military catalogue, supply points, moral/fatigue system, or actual air/submarine movement. Legacy one-unit-per-tile and stationary adjacent combat are retained until their replacements are verified together. No automatic economic restrictions from military occupation. No merge.

## CI
Focused new profile tests and existing military policy/control/native regressions; state hashes verify unchanged legacy state. Godot and depth diagnostic skipped; no full suite.
