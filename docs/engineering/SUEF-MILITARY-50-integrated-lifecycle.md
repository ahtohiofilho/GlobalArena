# MILITARY-50 — Integrated military economic lifecycle gate

Base #1486 at 7cef833176ef182317aac3ff1d7a88c8b021ded4: all four workflows successful (focused CI and state hash; Godot/depth skipped by plan).

Extend the existing native integrated conquest scenario, not the gameplay architecture. The unified scenario uses the renewable shared military industrial throughput policy with sufficient commissioned opening stock for its existing formations. After combat, territorial transfer, restored logistics and withdrawal, exercise the captured factory through the actual turn path:

- Reject excess throughput and former-owner production atomically.
- Produce two units under the new owner without reconstruction or a capital grant.
- Compare factory capital after production against the identical quiet turn; only normal maintenance loss is allowed.
- Reconcile exact acquisition debits and unchanged infrastructure investment history.
- Verify next-turn basket timing, renewed production capacity and archive replay.

Existing cross-domain integration covers temporal naval supply, maritime freight/history and blockade. Existing native combat integration covers territorial title, power, roads, productive capital, industrial capital and worker transfer. Focused integration checks and state hash only. No new gameplay law or balance changes; the 8-micro factory is a test fixture, not a game parameter. No local compile, full suite, performance benchmark, UI validation or merge.

Owner review required after green CI before military cycle closure. Backlog: direct production inputs or multi-turn builds (if gameplay requires), air freight rate, dynamic blockades, player-facing production and tactical UI, AI and balance. Avoid further architecture growth without demonstrated gameplay need.