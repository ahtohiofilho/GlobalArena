# GA-Next R238A — Mineral geography foundation

Baseline: R237.2J.4B.2, PR #798, ee25ba8bdebe27a9b3f86e7a70dede9631c3d3d9 (CI 2/2); preserves all post-I UI work. Homologation cycle closed by user decision.
This increment adds an isolated, callable projection over existing fine-first geography.
It does not yet activate minerals in generated-world signatures, the market, worker orders or Godot.

## Contract

- Twelve stable mineral IDs; wood and stone remain separate basic land resources.
- Seed + mineral ID + canonical fine cell ID define deterministic centers and deposit growth.
- Center density per 10,000 land cells and radius in canonical graph hops are independent.
- Bounded breadth-first growth follows existing terrestrial adjacency; retention is deterministic
  for each deposit and cell, and overlapping deposits combine by maximum grade.
- Grades are fixed-point integers 0..1,000,000, zero meaning absent. Different minerals can coexist.
- No reserves, depletion, tectonics, hydrology, new topology or mandatory deposit on every continent.
- All water, including oil/gas offshore, is excluded in this first terrestrial increment.
- The caller supplies the world seed; future binding must validate seed and signed fine geography
  together and include the algorithm version and canonical mineral field in world identity.

## Candidate calibration V1

| Mineral | Centers/10k land | Max hops | Retention per thousand |
|---|---:|---:|---:|
| Gold | 8 | 1 | 400 |
| Silver | 14 | 1 | 700 |
| Copper | 22 | 2 | 750 |
| Tin | 12 | 1 | 650 |
| Iron | 50 | 3 | 850 |
| Coal | 18 | 4 | 850 |
| Petroleum/gas | 13 | 4 | 850 |
| Aluminum (bauxite) | 22 | 3 | 800 |
| Phosphate | 20 | 2 | 800 |
| Lithium | 11 | 1 | 650 |
| Nickel | 12 | 2 | 650 |
| Uranium | 5 | 1 | 600 |

These numerical parameters are implementation candidates, not an approved balance.
No guarantee of every mineral on very small maps. Calibration of production-scale seeds,
coverage, component sizes, coexistence, and scale sensitivity is required before activation.
Grade is a geographic potential, not a market quantity or extraction cost. Extraction
difficulty, commodity mapping, economic integration, fog-of-war, and overlays are subsequent
explicit steps. No automatic merge.
