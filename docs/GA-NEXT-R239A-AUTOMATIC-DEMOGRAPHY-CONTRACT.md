# R239A — Automatic demographic growth / migration contract

## Baseline
PR #853, exact HEAD d324fb8fc4b73cc6639a77c2533b3a48297d895b, 2/2 CI workflows successful and user-confirmed manual acceptance of H.2B. R238H.1: PR #852, 17/17 CI and 7/7 manual acceptance (including actual residual construction production). Keep stacked branches unmerged until explicitly integrated.

## Product decisions
- Start with one worker per civilization, zero cash.
- Replace purchase as the intended production demographic policy with at most one automatic birth per civilization per turn, conditional on positive eligible weight. No purchase price, cash debit, player purchase action or AI purchase decision in the new profile. Test the one-per-turn cadence first; one per two turns is a calibration fallback, not enabled by default.
- Preserve individual waiting-time selection as the working design from previous approved discussions: weight = turns without generating a child, no +1; newborn and chosen parent reset to zero. If all eligible weights for an owner are zero, that owner has no birth in that close. No equal-weight bootstrap or +1 before drawing. After each close, existing non-selected workers increment their waiting counters even if no birth occurs; selected parents and newborns have zero weight. No deferred birth credits (implementation convention for the one-birth cap). Assuming continuous land eligibility, opening populations at turns 1–5 are 1, 1, 2, 2, 3, then increase by one per turn.
- Births occur after economic settlement, newborns participate starting with the next opening; preserve stable natal provenance. No newborn can generate another birth during its own birth turn. Choose physical natal locations from validated temporal presence on habitable land. Exact handling of a civilization with no eligible land presence (including future all-naval states) is an open edge case; do not silently generate a worker at sea or claim exact cadence under an undefined eligibility case.
- Preserve old purchased and free-growth QA scenarios as historical fixtures; do not silently reinterpret their journal events or their canonical hashes.

## Source audit
- FoundationPersistentDemographicClose already records and replays free births after settlement; rejects a simultaneously initialized PurchasedDemography ledger.
- FoundationPhysicalPresenceDemographicProjector.PlanIndividualBirths already supports one birth per owner, but adds 1 to waiting weights and samples physical presence. Its historical callers must remain unchanged until a distinct, explicit policy is introduced.
- FoundationPurchasedBirthLottery uses zero-based positive waiting weights and rejects zero-total eligible draws; it does not itself create workers or debit cash.
- GaExplicitEconomicQaConfiguration currently gates mineralMarket, maturingEconomy and primitiveDemand on purchased; singleton non-purchase startup is currently coupled to boundedTrade and legacy growth.
- FoundationTacticalHumanAiTurnHost.InstalledInventoryDemandEnabled currently requires PurchasedDemography.IsInitialized; GetHumanProjectedCalendar and FoundationTemporalCollectiveTurnPhase.PreviewOwnCalendar also depend on the purchase profile (the latter rejects _growth).
- Existing purchased smoke, civilization UI and autonomous AI paths must be audited before activating free-growth balanced profile.

## Implementation gates
1. R239A: this migration contract and audited dependency inventory; baseline unchanged.
2. R239B: decouple balanced singleton economic capability from purchase ledger without changing historical profiles. Verify 20 independent commodity markets, evolving installed demand, marginal allocation, own-only current-turn forecast and replay.
3. R239C: implement and certify explicit free-birth policy (including zero-total skip, eligibility, counters, journal replay, no treasury impact) and integrate post-close.
4. R239D: activate opt-in balanced free-growth native preview; remove purchase actions from this profile; adapt AI; assert opening populations 1/1/2/2/3/4... for continuously eligible civilizations, including independent zero-weight skips, zero commands required; compare actual 30/100-turn trajectory, including trade and investments. Keep historical CI green. No change to balance parameters without separate evidence and approval.
5. Manual homologation, then structural UI/data display upgrade, then major hydrology cycle beneath economy and above geology/climate.

No code, balance parameter, save schema or launch profile changes in this documentation gate. No local compilation or merge. The user explicitly rejected an all-zero bootstrap: no birth when all weights are zero. Proposed implementation ordering and unresolved physical eligibility remain explicit design details.
