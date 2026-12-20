# MILITARY-POSITION-CLOCK-01 — Qualified positions on the existing temporal scheduler

Base #1580 exact head 87012801e16fcec9c3f01fe90d164a3429299a3f: four CI gates green, 35/35 focused. Three expensive wrappers explicitly skipped.

Generalize the existing single priority-queue scheduler to qualified tile/river positions. Existing accepted tile orders and carry records map into the same scheduler and back into their unchanged publication contracts. The scheduler keeps the origin occupied until actual arrival, uses the shared simultaneous occupancy resolver, updates only its detached position projection, and respects the existing coastal arrival domain transition. No fabricated bank tile, parallel clock, new capacity or travel coefficient.

Under explicit nautical carry admission, a river-to-river or river-to-sea leg (and its reverse) may exceed a whole turn. Retain the original target and duration, subtract only elapsed time, and require the frozen remainder when resuming. Admission may cancel a continuation; reverse hostile contact cancels both flights without premature arrival. Arrival evidence contains qualified origin/target, tick and duration. The scheduler does not authorize geography, supply, combat or transfer; those remain caller responsibilities. No new runtime state or persistent command schema, no riverbank boarding and no actual player river orders.

Tests drive the existing #1577 native directional quotes on seeds 20261013 and 20261014 through the shared scheduler until exact completion, using detached naval metadata. Previous measured loaded durations were 2,808,980 and 3,383,265 microturns. Mixed river/land arrivals, simultaneous vacancy, permutation invariance, hostile interruption and frozen carry validation complement the existing authoritative native movement tests. No claim of accepted river movement or logistics history yet.

Next: migrate the authoritative position and carry consumers (including state/hash/archive, supply, combat/detection and cartography) before opening river orders. Settle cargo on verified completed half-reaches, then integrate riverbank access. Visual refinements remain deferred. CI pending; no merge.
