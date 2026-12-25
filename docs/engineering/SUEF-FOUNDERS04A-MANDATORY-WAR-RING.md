# FOUNDERS-04A — Mandatory founding war ring

Base #1822 / 9a8a214edd0f7e70a32eb139891c0c1f6e1db67b: four green workflows (three explicit skips), 15/15 focused tests, 336 ring diagnostics. Geodesic ordering was selected provisionally: average enemy rank for 7/24/48/96 founders = 2.031/2.470/2.681/2.774 versus 2.019/2.488/2.730/2.819 for tile hops. Mean worst edge at 96 = 44.621 degrees versus 46.535 for hops and 169.986 without spatial ordering. These are geometric opening metrics, not military travel-time guarantees.

## Contract

Use the existing BaselineDiplomacyRuntimeState, not a parallel military diplomacy ledger. An explicitly enabled ring stores the circular sequence of civilization IDs, canonicalized for rotation and reversal. Its consecutive unordered pairs (including wraparound) are ordinary Enemy relations marked mandatory; every other pair starts implicit Neutral. One founder has no enemy, two have one distinct bilateral enemy, three or more have two neighbors. WithRelation rejects Neutral or Ally for mandatory pairs; voluntary relations remain free at the baseline-state boundary. Replacing the ring through ordinary world diplomacy or military declaration is prohibited. WorldState validates complete founding-roster incidence. No color, language, territorial expansion or mutable location affects the order.

The recomposed opening path can opt in to the ring explicitly using actual distinct founder tiles and geodesic distances (millidegrees, existing quadratic insertion and bounded 2-opt). Existing opening callers retain old neutral behavior. Genesis and exploration fork preserve the ring. The native genesis constructor accepts the same explicitly supplied diplomacy, but normal native recipes do not enable it. Recomposed military gameplay remains outside its currently admitted civilian runtime.

Hash format 79 wraps the previously selected wire format rather than changing the legacy section-selection rules; includes ordered ring IDs and preserves previous hashes for every non-ring world. It is a state commitment, not a save/replay format migration. No recipe is activated or changed.

## Scope limits

This gate covers initial mandatory relations and their lock only. FOUNDERS-04B defines explicit trusted elimination, including historical roster/financial identity retention, survivor order and automatic successor enemies. FOUNDERS-04C covers production opening choice, replay/save admission, actual war/conquest event integration, UI and cross-platform integration as applicable. There is no automatic elimination and no production profile activated in this PR. The active recomposed runtime has not yet admitted independent military units or conquest; this is not a claim of playable mandatory war.

Tests cover 1/2/3/7 member edge counts, symmetry, mutation lock, voluntary relations, canonical rotation/reversal, invalid rings, roster replacement guards, canonical hash differences and real weighted recomposed founding/fork. Existing baseline diplomacy, hash and native combat tests selected to guard regressions. No merge. CI pending.
