# MILITARY-15 — Directional ground engagement range

Base #1451: all four workflows successful at 6a2abec3f6eaf5ac482ba5b5b0a7b0349a7160c0.

## Native contract
Opt-in ground range requires simultaneous combat and its existing explicit profile and canonical diplomacy prerequisites. Range measures the minimum number of owner-known ground crossings, independent of logistics cost and movement effort. An adjacent known crossing remains admissible at positive range, as before. Beyond one crossing, the target must also be in current unit sight as defined by the existing visibility projection (currently scout/worker observations); historical discovery or commercial visibility alone does not qualify. No discovery, free sight expansion or second world graph. The local query uses bounded breadth-first traversal, cached per origin and range within the close, and only builds owner graphs when explicit orders need them.

Opening validation checks each stationary attacker's own profile, target domain, hostility and range. Automatic retaliation is independently admitted against the defender's own known graph, sight and profile. The verified close witness records canonical directed retaliation orders; replay reconstructs them and checks equality. A long-range attack does not grant an otherwise impossible short-range counterattack. Hostile movement contacts remain direct encounters, independent of the explicit range search, and use the same outgoing damage budget. Existing infrastructure attack scope is unchanged.

The new policy identity prefix preserves prior policy bytes when disabled. Only the opted-in close digest includes derived retaliation evidence; replay archives keep the existing explicit command layout. No new mutable military state or hash format.

## Validation
Pure tests cover known hops, disconnected targets, current remote sight, range zero, reverse eligibility, one-sided ranged damage and direct contact damage. The native two-owner fixture enables the range policy, checks adjacent retaliation evidence and retains automatic contact, economy and replay assertions. Native multi-hop ranged engagement is not separately exercised in this increment; that behavior is covered at the range/validation/resolution boundary.

## Provisional decisions
Hop distance is a laboratory abstraction, not ballistic line of sight or a geographic distance calibration. The existing adjacent knowledge rule is retained for compatibility; stricter detection is deferred. Both participants remain stationary for explicit engagements; movement contacts still use the separate discrete encounter rule. Terrain, cover, infrastructure defense, air/naval/submerged targeting, UI and final catalogue balance remain future work. No full suite, local compile or merge.
