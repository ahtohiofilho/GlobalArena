# LAB-09T — Functional Gate C evidence and next integration boundary (2026-12-11)

## Decision

Close the **natural-only, fixed-policy, consecutive laboratory economic loop** as functionally validated on the exact #1119 head 19f6f49c81ec2ad3e0ad0e5080607b33b0ba71ff. Do not interpret this as full Gate C production approval, a migration decision, or a merge authorization. LAB-00 explicitly requires a separate comparison of operational workload and a selective integration decision. No main or active production chain mutation.

## Actual integrated evidence

PR #1119, focused job 150323453804, 2026-12-11 21:39:14–21:40:34 UTC (80 s wall), exact head above. Selected one class, two tests passed, 11.3588 s xUnit total; extensive economic telemetry cases 0, expected 0. Other four checks green, with explicit Godot/depth/cross-platform hash skips for this narrow archive change. Previous #1117 corrected ec4663626508d619b1d8f27c3c211d093f256d07 and #1118 5a4e600e0a662c7119cbe5f364b97e2559689464 selected both integrated and canonical hash test classes, five green each; no claim of full suite or actual Godot player execution.

Observed G8/G48:
- LAB09J: physical tiles 23042, regions 642, alternative regional resolution 42, distinct bound identities.
- LAB09K: revision 0, one-founder fixture, alternative region count 42; roster remains explicit, not a gameplay population rule.
- LAB09L/N/M/O: two owners, three founders in exploration fixture, 13 known land and 11 known crossings; same physical position with different history gives different hash; known 7 -> 10; physical cross-region movement 2 steps; exploration archive 288 bytes, replay/resume equal.
- LAB09P: missing sparse flow edge 1 rate 500000; positive flow edge 3 rate 622714; two sellers, four known coast stops, zero authorized ports, replay equal.
- LAB09Q: two workers, production/sold 1250000 micro goods; idle sold zero.
- LAB09R: effort 3, travel 500000 micro-turns, production 625000 micro goods, full-turn production zero, replay equal.
- LAB09S-A/B: 625000 micro goods produced and sold, tampered money rejected; ordinal 1, exact cash, duplicate first-close state rejected.
- LAB09S-C/D: ordinal 3, cumulative cash exact, stale receipt rejected, replay equal; archive 584 bytes, resumed at turn 4, byte equality and tampering rejected.
- Separate detached LAB08Y: continuous remote 753351 -> coastal-stop remote 775349, stop cargo 775349, next remote 731687. LAB08Z ordinary short remote 466447, stop cargo zero. These validate local algorithm contracts, not actual funded port activation in the canonical session.

## Remaining blockers, ordered by dependency and ROI

1. Complete the physical turn boundary: carry unfinished crossing across turns, keep origin until physical arrival, account full presence and only residual productive effort, reveal on actual arrival. Existing categorical terrain/river effort remains discrete; no hidden continuous modifiers or new permanent speed defaults. Reuse native temporal and persistent travel contracts where compatible; no legacy topology assumptions or arbitrary crossing cost conversion. Explicitly resolve chronology for interleaved workers without global serializing their time; no use of another worker's future discoveries before they exist. Store authoritative pending journey facts in canonical hash and replay; prove continuation/reversal/blocked command and resume equivalence. Do not assume physical military/naval transport implementation is part of this terrestrial gate.
2. Connect actual preceding economic work and activated infrastructure to the existing aquatic admission/rights contracts (LAB08M–Q, 09F); current natural-only provider has zero capital, zero ports and no prior work, not production maritime behavior. Derive eligibility from verified temporal activity; do not invent work or make deserted coastal stop equivalent to a port. Maintain the approved one-crossing price and unchanged vessel capability for stationary coastal stop. Integrate physical construction funding, activation and toll provenance without a second ledger. Keep geography known to its owner; no free embarkation or transshipment.
3. Integrate existing occupation, terrain production, demand, automatic allocation, demographic and order systems against this boundary. Explicitly avoid fixing growth speed: operator intends much slower population growth; initial workforce and population policy must be configurable. Reuse existing rules, no balance redesign during cutover. Industrial and advanced military/AI remain outside the laboratory's current scope.
4. Profile representative actual SUEF turns, including advanced worker/commodity load and progressive unknown world; do not extrapolate small fixture runtime to gameplay. Original checkpoint baseline already recorded by LAB08A: executable 6981c08d5e69d07d5da3476fb6bd40f063e1dd4e, evidence ac5d09c32c66d77e2ffd84319e99f02097992689, median Release host 872.577 ms, peak working set 225394688 bytes, 15/15 Debug/Release hash parity. Do not rerun baseline without change. Gate B G48/G96 terrestrial measured screen already recorded; do not repeat unless relevant architecture changes. Profile close vs replay, route index/preparation, cash/audit, memory, known cells, sellers, demand, commodity volumes, routes and history, seed/hardware/config. Distinguish single-turn actual execution from repeated replay and full setup; use comparable workloads and report differences, not a fabricated speedup. The current session deliberately replays prefixes and repeats close evaluation; not a production performance claim. Profile before choosing caching/checkpoints and do not hide late-game workload.
5. Persist self-contained configuration and geography reference, version migration, atomic file writes and efficient verified checkpoints; integrate actual host/Godot interface and manual UX homologation. Current archive external policy/geography, replay all cycles, no authentication or crash-safe storage. Cross-platform and full regression required before production integration, explicitly scoped/authorized as per CI governance. No automatic merge or removal of legacy architecture.

## Immediate next implementation

LAB-10A proposed: narrow terrestrial incomplete-travel contract against canonical session, starting with one actual crossing whose duration exceeds one turn; no additional map generation if the current fixture suffices. Preserve existing whole-crossing behavior, exact time/cash/knowledge on arrival, ordinal and replay chain. A later increment may handle parallel chronology, but do not authorize cross-worker future knowledge until then. Inspect native pending-travel API before implementing. No new permanent game speed, world scale, resource price or population decision.

## CI scope

This handoff is Markdown only, records already executed tests, no executable or workflow changes. Focused, state-hash, Godot and depth PR path filters do not include docs/. No CI dispatch, repeated local test, or full-suite trailer. No new tests claimed. Next source change must assess direct contracts separately. Keep drafts stacked on experimental branch, no merge. 
