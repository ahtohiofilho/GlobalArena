# MILITARY-48 — Temporal remote supply attribution

Base #1484 at b84611fd8ca7e01a3761a848ca4bfe705ec0205b: four successful workflows.

Candidate opt-in retains the actual tactical position and domain on the existing temporal procurement slices. Local and remote portions at the same supply anchor no longer merge before access and last-leg attribution. Transit uses its departure state until completed arrival, then the new state; integer cumulative floors conserve the full unit basket. Fixed-domain itineraries retain distinct remote locations. The same opening BFS is grouped by owner, anchor and domain and evaluates only unique requested destinations; blockade, knowledge, port capital and diplomatic access remain frozen, not dynamically recomputed during movement.

Market demand and receipts still aggregate at the physical procurement node. Unreachable slices are excluded from the market and attributed as unmet integrity evidence even if another slice at that same node received goods. Only the admitted remote quantities feed the existing shared maritime freight and history. The digest binds the new position provenance. Legacy policies retain their prior semantics.

No movement-time blockade simulation, dynamic rebase, air freight rate, hard capacity or new market. A crossing that fails remains attributed to its departure, as in existing movement. Focused tests cover same-anchor split, embarkation, landing, conservation and replay. No local compile, full suite, benchmark or merge. Owner review remains required before closing military cycle.