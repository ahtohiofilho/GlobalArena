# MILITARY-POSITION-01 — One occupancy resolver for cells and river reaches

Base #1579 exact head 93c76225d6ed0e18e523d22525e46d8d774613f6: all four CI gates green, 51/51 focused and actual Godot visual smoke. User approved the agricultural appearance. Defer additional altitude/color, environmental decoration and further relief/productivity refinement until the game is more mature; keep volcanic inspection as a deferred visual diagnostic. Resume the nautical roadmap from #1577.

## Implemented

A qualified occupancy position is either a fine tile or a longitudinal river edge; both carry their fine topology identity. Sea positions reuse the same tile occupancy key (existing domain bands remain separate); river positions reuse the existing tagged aquatic identity and never alias a bank tile, even at equal ordinals. This is a transient movement projection, not a second persistent unit state.

The existing simultaneous resolver now routes actual tile movement intents through the position-based core. Its cancellation queue, same-owner capacity, reverse conflicts and contact evidence operate on qualified positions, with no separate naval occupancy algorithm or new limits. The resolver does not infer adjacency, passage rights, combat permission, bank access, or travel time; those remain independently verified by callers. The existing sea/land/air/submerged policy and command/replay schema remain unchanged. Value-type projections avoid per-row heap records.

Detached tests exercise river slots independently of bank occupancy, foreign-resolution rejection, hostile convergence and reverse moves, deterministic order permutations, friendly swaps, existing capacity law, and a mixed river/sea swap. Existing native movement, combat, coastal cargo and canonical river tests protect the live path. No geographical admission is implied by synthetic test IDs.

## Next integration boundary

Extend the shared temporal scheduler and pending journey to the same qualified positions, then migrate authoritative position persistence and all affected consumers (supply, detection, combat, map, replay) before enabling actual river travel. Reuse #1577's direction-specific nautical clock and publish shared half-reach cargo only for completed verified movement. River-bank transfer and launch admission follow the existing port/capital semantics; no new military attributes. Do not represent a river unit as a fake bank tile or expose an unsupported movement command. No actual river orders or persistent river positions are enabled in this increment.

CI pending on this exact head. No merge.
