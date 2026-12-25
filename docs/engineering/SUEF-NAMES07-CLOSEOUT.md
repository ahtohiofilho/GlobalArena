# NAMES-07 — Naming cycle closeout

25 December 2026. Functional acceptance baseline: #1876 / 0125bd2c9818fb019fdde66088b832b81c4dde4c. All four workflow conclusions successful. Focused CI 51831768608: 29/29. Godot actual graphical CI 51831768553: both G48/G12 and G96/G12 passed. Depth 51831768622 and state hash 51831768550 intentionally skipped in this final fixture/preview increment; prior canonical hash regressions passed at #1869 and #1875. This closeout records the verified scope without changing executable code, catalogue or default world recipe.

## Consolidated decisions

- Exactly twenty canonical linguistic matrices: English, Chinese, Spanish, German, Arabic, Japanese, Russian, Malay-Indonesian, Portuguese, French, Turkish, Italian, Korean, Dutch, Polish, Thai, Persian, Vietnamese, Punjabi, Bengali. No expansion now, as requested. No official national, religious or cultural categories, traits or bonuses; more than one civilization can share a matrix.
- Personal catalogue: 3042 lexical entries, editorial traditional references, compact language-specific forms. Stable worker identities determine given and family names, with independently sampled grammatical form. Homonyms permitted. Founders derive their matrix from the original civilization; acquired descendants inherit their actual selected parent's immutable linguistic origin, including after conquest and subsequent generations. Current political owner and acquisition accounting remain distinct. No automatic assimilation or required literal surname inheritance.
- Commanders: narrative names use the same language system, stable military identity and owner, separate seed domain. No conscription, worker conversion, rank, skills or character attributes. No foreign commander strings exposed by the native player projection. No military-unit ownership transfer mechanic currently.
- Province names: G12 fixed partition, 1442 regions. Catalogue v9 has 50300 combinations, 50293 distinct strings under canonical comparison; 2800 English, 2500 each other matrix. Language-appropriate joins and agreement, semantic freedom, no geographical weighting. Unique planet-wide, deterministic sampling over available forms, no unbounded collision search. Names persist after abandonment, conquest and elimination of their naming civilization.
- Only first effective civilian presence assigns a name. Founder placement and completed civilian arrival count; mere exploration, unfinished crossing, military arrival or conquest alone do not. Chronological arrivals take precedence; simultaneous first arrivals use lowest stable worker ID (provisional deterministic convention). Existing names never change. This is not a territorial title rule.
- Player views expose own personal names, known province names on disclosed tiles, and own commander names without explicit culture labels. Learned-name memory preserves previous observations without revealing names assigned remotely on old terrain knowledge. Memory observed at genesis and accepted close, not a full subturn visibility journal.
- Existing game decision heuristics, planning and evaluation mechanisms are reusable tools for a future jointly designed AI, not the definitive AI itself. Preserve those mechanisms; no AI work added to this cycle.

## Verified acceptance evidence

| Gate | Evidence |
|---|---|
| Full linguistic inventories | #1838 personal 20/20 and #1866 provincial 20/20; final catalogue C# tests 64/64 at #1866 |
| Allocation / permanence | #1867 71/71, synthetic full G12 unique allocation, #1868 88/88 accepted civilian presence |
| Actual capture plus paid growth | final focused log GA_NATIVE_CAPTURE_LINEAGE births=12 inherited=6 paid=true replay=true |
| Civilian first presence | final focused log GA_CIVILIAN_NAMING_PRIORITY military_arrival=true unnamed=true civilian_arrival=true named=true replay=true |
| Native provincial history | GA_NATIVE_CIVILIAN_NAMES founders=7 final=8 replay=true |
| Learned memory and exact civilian archive | GA_SUEF_LEARNED_NAMES_REPLAY turns=2 names=7 matched=true; GA_SUEF_NAMING_REPLAY_V2 bytes=252 overhead=64 versions=true digest=true legacy_upgrade=true continuation=true |
| Native archive | GA_NATIVE_NAMING_REPLAY bytes=1110 overhead=68 versions=true digest=true legacy_upgrade=true |
| Native commander graphical readout | actual #1873 graphical acceptance, repeated #1875 native smoke |
| Production-resolution civilian preview | GA_SUEF_NAMING_G96_PASS physical=96 regional=12 worker=true province=true modes=true unchanged=true |

The final focused suite is targeted regression, not a cumulative whole-repository test count. The military-only boundary fixture uses one owner, cheap test-only industrial setup and accelerated civilian movement to isolate arrival causality; the earlier actual two-owner capture/birth scenario independently verifies inherited origin. Final graphical run seed 104729, CurrentParent, seven founders: G48 kernel 12993 ms / shell 143 ms; G96 kernel 52337 ms / shell 332 ms. G96 uses calibrated shoreline and conserved lakes. These are individual hosted CI observations with differing hydrological settings, not a controlled performance comparison or local PC benchmark.

## Residual limits carried forward without expanding scope

The naming cycle is functionally accepted within the tested native and recomposed paths. No claim of complete production readiness, manual visual/layout review, combined G96 military gameplay stress test or full standalone save migration. G96/G12 recomposed preview is explicitly opt-in (GA_SUEF_NAMING_G96=1); legacy startup defaults unchanged. Lexical entries/transliterations are editorial, not certified native-speaker review or historical frequency statistics. Future catalogue changes require explicit compatibility adapters or preserved naming policy; replay commitments detect incompatibility rather than automatically reproduce arbitrary changed versions. Exact civilian v2 adds 64 bytes and native v35 adds 68 bytes per file, no per-turn overhead; native final commitment covers active commanders, not archived names of each destroyed unit. Naming memory and archive processing costs are not separately benchmarked. No merge or automatic promotion of stacked draft PRs. No new task initiated for AI, cultures, military balance or other systems.

## Closeout

Close the NAMES implementation cycle at the validated #1876 functional baseline. This documentation-only checkpoint records acceptance and the above residual boundaries. Preserve all completed work. Subsequent roadmap selection remains a separate project decision; no unilateral scope expansion or global milestone/GPP recalculation.
