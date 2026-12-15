# REC-PE6C2 — investments and commitments in the turn flow

Integrate the existing provincial expansion investment and continuation seams into the host-facing single-close turn entry.

Explicit native orders still have first priority and carry any accepted expansion commitment forward to the resulting opening. Manual mode performs an ordinary native close without hidden construction scheduling. In enabled modes, an accepted funded commitment is resumed before any new discovery; a deferred commitment consumes the turn only through an ordinary native close so travel and the rest of the economy still advance. A completed commitment is cleared and does not block a fresh expansion review in that same turn.

New expansion first performs the existing bounded provincial ranking without closing the turn. Bare mode sends the actual preferred candidate through the native screened gate. With-investments mode may consume an explicit investment plan only when its candidate is exactly that preferred candidate and the existing provincial/owner investment policy authorizes it. The existing five-way native comparison remains authoritative. Funded logistics/productive/combined winners return a retained commitment for subsequent turns; stay/bare winners do not. Missing or nonmatching investment plans fall back to the existing bare path. Budget-limited investment review closes as stay rather than causing a second evaluation or a second close.

No new treasury, price law, transport law, funding-size discovery, persistent setting or civilization-wide expansion rule is introduced. Provincial economic expansion remains distinct from strategic civilization expansion.

CI plan: run GlobalArena.Tests.SuefProvincialEconomicExpansionTests and GlobalArena.Tests.SuefMatchedColonizationTests. Skip Godot, depth and cross-platform state-hash execution because their contracts are unchanged. No merge.
