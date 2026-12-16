# MILITARY-16 — Terrain protection and ground infrastructure

Base #1452: all four workflows successful at 15415d3939e99b415a584afd9ac37a7389897917.

## Native contract
Optional explicit environment policy, requiring the simultaneous ground combat/range pipeline. No fifth unit attribute. The configured terrain table multiplies the defender's existing Protection by a factor between 1 and 2, default 1 for an unlisted terrain. The existing saturating Attack/(Attack+Protection) exchange function then uses effective protection. The tile is the actual combat position, not the administrative province. No bonus for merely owning a productive facility; no new fortification category or automatic economic conversion.

Natural movement already uses the physical crossing's terrain/river effort. For verified known ground crossings, commissioned surviving capital owned by the moving civilization reduces duration continuously up to the configured cap (at most 50%). Reduction in micro units = floor(max reduction * min(surviving stock, reference) / reference). Duration = ceil(natural effort * (1,000,000 - reduction) / mobility). Opening stock alone applies; construction in the current cycle grants no premature benefit; zero surviving stock restores natural duration. No river bank/port bonus or grant of enemy/third-party road access. No alteration to the civilian transport policy, economy, or one-crossing-per-cycle constraint. Demand uses the actual accepted duration.

Terrain coefficient table and road parameters are immutable and included in the optional policy identity. Prior policy bytes and command layouts remain unchanged when absent. Existing world binding, opening capital, verified moves and unit positions supply replay inputs. No additional ledger.

## Verification
Focused tests cover bounded cover, unchanged baseline, differentiated damage, deterministic rounding, zero/partial/full/saturated road capital, and policy identity. Native fixture enables the policy, checks bound terrain in expected combat, exercises an owned road crossing on a private replay branch, checks conservation of the unit demand, and reads the reduced surviving road capital after hostile infrastructure damage. Existing military replay and legacy native regressions retained.

## Decisions and limits
Provisional coefficient envelope, linear road response and own-road access only. No default gameplay terrain table yet: native fixture uses an explicit illustrative coefficient for its actual terrain; final calibration belongs to catalogue/balance. No line-of-sight obstruction, terrain-specific unit attributes, fortification bonus, post-victory advance, additional military domains or UI. Focused CI and cross-platform hashes, no full suite, local compile or merge.
