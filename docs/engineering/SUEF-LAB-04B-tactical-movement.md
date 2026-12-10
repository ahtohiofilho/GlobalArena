# LAB-04B — Categorical tactical movement (2026-12-10)

Base #1054 / 81c9ebe26f344516202f730b21f0eb8c67ec8122: impact selector approved, job 149210064215, 110/110 tests, about 144 seconds, zero extensive economic cases. Previous #1053 actual G8/G48 scout witness (seed 20261013): lake 476, two-step detour, regions 1 to 3 in two physical steps, 13 explored tiles. No production activation.

## Provisional tactical contract

Keep the existing physical tile identities, persistent exploration, one-ring reveal and sixteen discrete terrain categories. All terrestrial categories remain walkable in this experiment. Open and frozen water remain blocked for this land scout. Do not add hidden continuous elevation, slope, temperature, relief or river-width modifiers. Use a small ordinal effort table solely for tactical review:

- 1: arid/grassland plains.
- 2: forest/frozen plains, arid/grassland hills, arid/vegetated highlands.
- 3: forest/frozen hills, frozen highland, wetland.
- 4: rocky/frozen mountains.

A terrestrial transition costs the maximum of the two categorical tile efforts; a materialized river on their shared physical edge adds exactly one unit. Symmetric both directions. This maximum convention and the table are provisional design choices, not calibrated turn duration, freight prices or combat modifiers. Raw discharge participates only in generation-time binary river classification using the existing LAB-03I residual mask and normalized 4M G48 reference; no final cutoff selected. Shore and submerged edges are not rivers. No bridge, ford, naval movement, ice crossing or infrastructure semantics introduced.

Discover an edge only when both banks and all endpoint incident tiles are known, matching the previous fog predicate. Do not classify an unknown edge as ordinary. Plan deterministic minimum-effort routes (Dijkstra with cost/ID priority) using exactly the same categorical transition function as execution. Accumulate steps and effort separately; planning and invalid commands do not consume either. Regional boundaries and memberships never enter movement rules.

The diagnostic SVG uses the same mask as the scout, rejects a mismatched cutoff, and removes raw flow metadata from revealed river lines while retaining categorical crossing markers. It is still a kernel review view, not a Godot player UI.

## Gate

Extend the existing G48 exploration fixture, avoiding a separate world-generation workload. Validate an actual materialized river crossing in both directions and a control with the same physical edge below the alternative cutoff. Check all 16 x 16 terrain pairs for both crossing categories; invalid categories, water, symmetry, finite effort and fixed river addition. Compare known-route total effort for each reachable known destination against an independent Bellman relaxation over the enumerated known physical edges; verify deterministic replay and no exploration mutation during planning. Preserve the lake detour and regional crossing tests and emit compressed actual SVG evidence. No local C# compilation or runtime verification; CI pending.

Do not change the new dependency-based CI, the hydrology generator, existing economic/production/military rules, Godot, persistence, or branch protection. No merge. Next Gate A still requires user-facing tactical experience review; do not claim visual/interactive homologation from unit tests. After satisfactory review, proceed to LAB-05 derived regional connections. Full regression before production activation; integrated economic baseline before LAB-08.
