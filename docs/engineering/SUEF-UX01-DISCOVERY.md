# UX-01 — Worldgen exit and map-first interaction discovery

## Accepted baseline (27 December 2026)
- #1906 logical combined economy: all five checks and 40 tests passed, with actual G96/G12 integrated industrial/energy scenario, four industrial families, three generating types, line, concrete coal extraction and fuel receipts, 13 turns and deterministic replay. Reference inputs are QA values; final balance, loaded performance and playable integration remain open.
- #1933: five checks green. Local profile E on 555555555 accepted by operator against the quality-limit criterion. Monitor distributions across future worlds rather than block the roadmap for isolated ordinary variations. Profile E is an approved inspection candidate, not silently a new universal startup or archive default.
- #1934: four green checks; strategic river overlay qualifies full and scoped data. No additional worldgen change requested. Local overlay legibility remains observable during normal play.
- #1935 exact head d5fc943309997e94b1189d85b13b23744d2da7a6: four green checks, including explicitly skipped expensive depth/state-hash executions. Actual focused strategic run 52152774507: one E world, kernel 72.857 s, full visible segments 653 then 55 at opposite camera, restored 653, player scope 4; accepted turn unchanged. From step group opening 18:31:50.699 to final dedicated witness 18:33:09.656, ~79 s versus ~637 s full scene step #1934 (about 87.6% less). Timing is approximate, excluding separate compilation/download/import and other workflows. Full and integrated scopes remain intact.

## Discovery: established constraints
Finish industry/energy logic and worldgen before broad UI/UX redesign, then unit identity and procedural infrastructure visuals, then integrated playable homologation. Do not reopen economy or worldgen for speculative refinements. Prioritize the map and direct contextual controls rather than the fixed right column as mandatory command path. Keep CPU/GPU budget low, preserve G96 physical authority, accepted-state publication, scope and fog, no military activation. Maintain existing explicit CI selection.

## Current code audit
- SuefLab.RecomposedCivilian.cs ComposeRecomposedShell builds a VBox HUD and an HBox map plus fixed 304 px command column. Worker dropdown, movement arming, commodity conversion, construction, funding and cancellation are tied to the column. A selected worker and actual known legal targets are already available through the session; there is no need for a second rule engine.
- HasRecomposedDraft, QueueRecomposedMove/Conversion/Construction, ClearRecomposedDraft and AdvanceRecomposed hold the existing draft/commit contract. Keep it intact while changing input affordances. One pending draft remains a current kernel/UI boundary; multi-order capability is a separate decision, not implied by the redesign.
- Existing energy dialog is opt-in; combined industrial operation is available in trusted kernel profile, not yet fully wired into the player client. Do not adopt QA extension coefficients as actual balance. Preserve explicit recipes and separate test/debug controls from player-facing controls.
- Strategic physical, presence, producing and accepted commerce themes already exist. The new rivers use the same physical/scoped projection; retain map semantics. No persistent fixed column is required for theme access.

## Initial reference research (documented mechanics, not visual benchmarking)
- Age of Empires IV: official hotkey documentation, selection, direct map movement, cancel and control groups. Pattern: choose actor, then target; shortcuts accelerate rather than require panel navigation. https://news.xbox.com/en-us/2021/10/22/age-of-empires-iv-hotkeys-revealed/
- Victoria 3: developer diary 74, contextual economic data and construction/map panel navigation; useful for progressively disclosed economic detail without making all reports permanent. https://www.paradoxinteractive.com/games/victoria-3/news/dev-diary-74-ux-improvements
- Against the Storm: official wiki building context and toggled overlays. Pattern: reveal only the resources or operational signals relevant to the current task. https://wiki.hoodedhorse.com/Against_the_Storm/Buildings and https://wiki.hoodedhorse.com/Against_the_Storm/List_of_Keybindings
- Factorio: documented quickbar shortcuts and contextual pipette tool. Pattern: repeat common actions cheaply, without duplicating inventory or underlying authority. https://wiki.factorio.com/Controls and https://wiki.factorio.com/Quickbar

These are initial interaction references, not a claim of comparative usability measurements, screenshot analysis, or a completed cross-genre benchmark. Broader visual and interaction references, including non-strategy interfaces, are still useful. Do not clone art or layout.

## Proposed sequence, subject to joint design review
1. Benchmark representative tasks (select worker, known adjacent move, change production, fund construction, inspect province, electrical/industrial actions and commit/cancel). Count deliberate inputs, modal interruptions, map occupancy and contextual feedback. Identify which information is global, selected-entity, target-dependent or report-only.
2. Establish map-first interaction prototype with direct right-click valid destination; preserve draft confirmation and cancel. No required arm button or permanent column for routine moves. Context actions for choices requiring additional inputs, not automatic funding. Distinguish proposed from accepted state. Existing move hotkey can remain during migration.
3. Compare compact HUD and optional contextual inspector arrangements; choose layout after visual review, not by assuming a particular fixed panel or radial menu.
4. Connect industrial/energy presentation through existing scoped readers and order adapters; resolve provisional policy values separately from layout.
5. Unit/asset visual identity and cheap procedural infrastructure against final relief, then integrated playable visual and economic acceptance; performance/balance monitoring across actual games.

No game source or executable CI changed in this discovery increment. Documentation-only handoff, no expensive scene test is necessary. No merge, no final UI layout selected.
