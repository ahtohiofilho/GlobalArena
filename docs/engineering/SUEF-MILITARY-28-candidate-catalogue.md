# MILITARY-28 — Consolidated experimental military catalogue

Base #1464 (MILITARY-27) homologated at f266b76152916805b2df0bd3ec3e0229eebc25e0, all four workflows successful.

## Candidate roles

One shared catalogue with ten stable type IDs and four tactical attributes. Values are provisional laboratory references, not approved final balancing. Domain masks are directional capabilities, and detector roles are independent of attack.

| ID | Role | Industry | Attack | Protection | Range | Mobility |
|---|---|---|---:|---:|---:|---:|
| 1 | Infantry | Infantry | 10 | 10 | 1 | 5 |
| 2 | Mounted | Infantry | 12 | 8 | 1 | 10 |
| 3 | Artillery | HeavyLand | 24 | 8 | 2 | 5 |
| 4 | Mechanized | HeavyLand | 18 | 22 | 1 | 8 |
| 5 | AirDefense | HeavyLand | 20 | 12 | 1 | 5 |
| 6 | SurfaceWarship | Naval | 24 | 20 | 1 | 3 |
| 7 | Escort | Naval | 14 | 16 | 1 | 4 |
| 8 | Submarine | Naval | 22 | 12 | 1 | 3 |
| 9 | Fighter | Aeronautics | 20 | 14 | 1 | 8 |
| 10 | Reconnaissance | Aeronautics | 0 | 8 | 0 | 10 |

Early land roles are abstract rather than era-specific duplicated units. Artillery uses existing ground range; escort trades attack for anti-submarine/anti-air capability; reconnaissance is unarmed. Escort, submarine and reconnaissance detect submerged units. Existing temporary transport is not another catalogue type. No electronic warfare attribute, new commodity, population conversion, bonus for composition or separate combat subsystem.

Each type uses actual acquisition cash, surviving commissioned family capital and maintenance needs in the existing commodity catalogue. Food claims are split across the six crops; advanced types use existing minerals as provisional maintenance inputs. Prices, needs, required capital, terrain modifiers, capacity, combat exchange, supply reach and degradation inertia are experimental. No technology-era unlock tree or production upgrade path is added. Mobility currently affects crossing duration, not multi-tile travel; non-ground attack range remains adjacent. An explicit future gameplay review must address these limitations and availability across eras.

## Integration boundary

New opt-in MilitaryCandidate composes the existing electrical/territorial startup, military industrial maintenance/effects and shared catalogue. All existing startup recipes remain unchanged. Only military industrial families are enabled by this new laboratory composition; it is not the final combined civilian-industrial profile. No units are spawned free; the real funding, worker construction and purchase contracts still apply. No new save recipe or command format, UI activation, AI planner or balance claim.

Tests verify stable identities, role trade-offs, domain coverage, detector roles, commodity IDs, explicit startup and first-close replay. Full real-price acquisition and performance calibration remain for subsequent operational tests. The native two-owner integration fixture is retained. Military-cycle review gate remains mandatory after the closing increment is homologated.
