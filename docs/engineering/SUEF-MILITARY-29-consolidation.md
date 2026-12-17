# MILITARY-29 — Consolidation before military AI

Base #1465 (MILITARY-28) homologated at 4fb7649c8a1f6dde83437bd4179bbf9f101d42f5, all four workflows successful.

## Project-owner review

Do not build military AI around provisional laws. Consolidate movement, combat and conquest first; reuse the native economy. Preserve four tactical attributes and one physical topology, with separate logical occupancy bands. Command from strategic view may span provinces but resolution remains tactical.

Approved direction:
- Conquest transfers workers and surviving fixed capital to the conqueror, without artificial assimilation, loyalty or efficiency penalty. Normal economic access, labor and maintenance determine performance. Preserve existing integrity and historical geography knowledge; no automatic treasury transfer. Preferred publication boundary is accepted close, economic effects from next opening. Persistent territorial control does not require a permanent garrison. Hostile conquest, not permitted neutral passage, transfers ownership. For worker-controlled assets use the controlling workers' civilization; otherwise last valid terrestrial conqueror. Exact crossing ownership where endpoints differ, worker transit/work commitments and accounting migration require explicit invariants.
- Land military demand follows physical presence over time, as workers do. Naval/air demand remains anchored to bases. Replace provisional percentage-distance delivery losses with native economic/logistics behavior; do not introduce a parallel market. Exact remote delivery/autonomy and blockade integration remain open. Existing supply policy is retained for now, not a final law.
- Continuous industrial capital should determine production capacity or duration rather than a binary minimum threshold; attributes are type/technology-based, not scaled by factory size. Exact capacity law and era gating remain open.
- Multi-crossing military movement must use the existing fractional calendar principles. Unequal crossing durations and residual presence must conserve the turn and demand. Compare synchronized discrete subturns and event-time resolution before committing the combat scheduler. All domains remain on the same physical map. No second strategic air graph.
- Avoid arbitrary numeric stack caps. Permit meaningful per-unit targeting and tactical orders; automate damage calculation, not the player's tactical decision. Resolve concentration, hostile convergence, retaliation and contact timing together; do not remove current safety constraints until replacement is validated.
- Mandatory owner review gate at end of military cycle, before advancing to a different roadmap front.

## First implemented change

The experimental military candidate now opts into continuous terrestrial travel duration, using the existing surviving own crossing capital. For natural crossing effort E, mobility M, surviving capital C and reference R, duration in normalized turns is E/M * R/(R+C), rounded up to the existing micro-turn tick. R is a provisional scale parameter, not a saturation cap; at C=R time is halved and higher capital keeps providing diminishing improvements. Zero capital preserves natural duration. Historical capped policies remain reconstructible and are not changed by this opt-in. No new attributes, commands or physical graph.

Tests verify the uncapped response, monotonicity, diminishing increments, integer boundaries, policy identity and existing candidate startup/replay. This formula is a provisional continuous time law consistent with the requested direction, not a claim that it duplicates the economic freight cost equation. No change yet to route scheduler, naval/air supply, conquest, production, stack rules or combat selection. No local compilation, full suite or merge.

## Sequence

1. Continuous travel response (this increment).
2. Shared temporal itinerary and conserved demand attribution; assess synchronized resolution and interaction timing, then integrate movement/combat.
3. Persistent hostile conquest and worker/asset transfer at accepted close, preserving economic reconciliation; decide boundary crossings and in-flight work.
4. Native economy supply and continuous industrial capacity.
5. Integrated scenarios and operational review, followed by military AI and interface on stabilized rules.
