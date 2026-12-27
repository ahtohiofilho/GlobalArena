# PROVINCE-ECON-07B6 — Ground transit without compulsory anchor visits

## Baseline
PR #1948 at c359e15cfdefe91273699bd2f3c143972b404f5d: four successful workflows, twelve focused tests. Actual G48/G12 opening: 140 access rows, two active isolated domains, 36 local searches, conserved quantities. Godot, depth and cross-platform hash execution skipped by scope. Original native engine and functional checkpoint remain untouched.

## Rationale
The operator permits changing provincial borders if necessary to avoid artificial routes. Keep the existing partition for this increment: a redundant detour to an economic anchor is a graph representation problem, not evidence that the geographical border is wrong. Before modifying borders, measure remaining detours in loaded scenarios against the physical reference. If material, consider selected interface shortcuts and/or revised partition; neither is implemented here.

## Segmented corridor contract
Each existing directional corridor has three actual physical legs: departure anchor to selected border, crossing, and arrival border to destination anchor. Retain the old quote as a control. For transit through an intermediate domain, concatenate its incoming arrival leg and outgoing departure leg and erase closed walks (repeated vertices), preserving real directed edges and endpoints. No new route search. Same ingress/egress tile yields a zero-cost empty local leg. The middle economic anchor is no longer mandatory where this operation removes its visit.

Expose only opaque corridor keys and nonnegative segment/transition rates, separate physical and tariff components and nullable minimum reference cargo (null for empty leg). The reference is not a hard cap. A future global router can use incoming-corridor state with positive crossing costs, not negative rebates on whole corridors. Private journey witness reconstructs first departure, each crossing, each middle transit, and final arrival; recompute rates and aggregate actual edge loads from the reconstructed path. Removed edges contribute neither freight nor load. Retain legacy single-corridor load audit for comparison.

No extra local route searches: two trees per active or border-connected domain as before. This adds enumeration of selected incoming/outgoing corridor pairs and linear loop erasure over their local witnesses; work and storage are not free. No all-worker pair search. The number of transitions depends on local coarse degree, not directly on the number of workers.

## Qualification and limitations
Thirteen focused tests expected. New synthetic case: avoid an off-route consumption anchor, preserve direction-specific freight/tariff, remove shared redundant load, permit zero-length local transit at one portal, reject disconnected routes and immediate return to same domain. Actual G48/G12 preparation validates segmented quote reconciliation, single and two-corridor journeys, non-increased costs and loads. No local execution or performance benchmark.

Loop erasure is a deliberately cheap first approximation, not exact portal-to-portal shortest paths; it cannot discover disjoint shortcuts or alternative border crossings. Immediate reversal to the same domain is excluded in this prototype, which may omit useful leave/re-enter paths through different borders. Multi-hop routes can still contain global loops; future router must address those. No changes to province boundaries, anchor selection, active market or saved game. Aquatic interfaces, actual internal settlement and global market solver remain pending. No merge.
