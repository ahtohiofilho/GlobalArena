# SUEF — Mobile operational presence and logistics (decision 2026-12-31)

Status: design direction accepted by the operator; implementation, numerical calibration and new military behavior not approved. This is a documentation-only checkpoint. Base: #2111, 8cb98d5b05b07cb26acf1805dec92d117ee9d53d. #2112 is a separate suspended experiment, not an ancestor of this decision.

## Design decision

Choose model B (mobile island / continuously sustained operational presence), not model A (retrospectively prepaid voyage with progressively charged provisions). The unit has a precise canonical spatial position even in tactical G96, but represents an aggregate operational capability, not necessarily one literal hull, aircraft or vehicle with its individual tank. Support, crew rotations and deliveries are abstract logistics services. Geographical precision, operational abstraction and economic causality are compatible. Civilian and military activities use the same SUEF market, demand attribution and logistics authority.

A remote force attracts real demand through admissible logistics. Distance raises the work/cost of sustaining the presence, not intrinsically the fuel consumption of an idle vehicle. Continuous presence is admissible as long as actual economic and physical support is sufficient; no arbitrary expiration. Nearby ports, access rights and economically viable alternative routes should make overseas bases and diplomacy meaningful without bonuses scripted for those outcomes.

Model A remains a documented rejected alternative for the current direction: retrospective loading would incentivize duration limits, scales and return to port, but requires a causal account of resources loaded at departure versus future receipts. Do not add its duration penalty to model B. Reconsider only if actual product evidence warrants a change.

## One phenomenon, one responsibility

| Phenomenon | Responsibility |
| --- | --- |
| Operating fuel and other indispensable inputs | Actual activity and actual availability, no inertial substitute for missing input |
| Food | Human nutrition/condition, H10 approved for civilian D1; military application not yet qualified |
| Materials for maintenance or damage | Surviving physical capital; recovery requires real recomposition |
| Moving goods to remote presence | Accepted cargo and path, existing SUEF freight, distance/autonomy quotation |
| Port/river/other finite infrastructure load | Real shared traffic versus capacity; no accumulated time-at-sea surcharge |
| Route familiarity | Existing use consolidation, separate from finite congestion |
| Price/cost | Actual single economic settlement; no extra debit for the same service |

A voyage-duration clock, individual fuel/provision tanks, postpaid hypothetical inventory, universal hard range, compulsory return and open-ocean finite congestion solely as an autonomy proxy are out of scope. Do not create a second market or logistics network. Do not assume a fixed proportional bound is automatically a fully defined movement/combat rule. A cost may represent an abstract carrier's fuel and other work; own-force operating inputs must not pay again for the same carrier service. Distinguish transfer cargo, self-propelled movement and passengers before combining charges or loads.

## Evidence at the reviewed base

- `MilitaryUnitRuntimeState.SupplyTile` selects AirBase, Embarkation.Port or TacticalTile. `SuefMilitaryUnitPolicy.TimedPosition` and `SuefMilitaryPresenceCalendar.Attribute` retain remote presence and divide each basket by time, preserving exact demand. A crossing is attributed to departure until actual arrival; this is a simulation abstraction.
- `SuefMilitarySupplyPolicy.TemporalClaims` classifies remote requests against opening admissible routes; inaccessible requests are excluded from procurement, not from the need ledger. Native mode has binary access rather than a second distance-delivery discount.
- `SuefMilitarySeaFreight.ReadShared` settles only the remote leg from procurement anchor, using actual attributed received cargo and the existing shared history. It excludes Air claims from this sea freight calculation; do not assert equivalent priced air freight exists.
- `FoundationMaritimeAutonomyPreview.Quote` has the shape c*d/F * (1+d/(A*g)), where g is F or 1 according to the existing law. This is a distance-dependent freight rate, not a timer for a naval force. Preserve as baseline, not as a newly calibrated policy.
- `FoundationUniversalUseConsolidationPreview` distinguishes finite congestion resources from open-sea familiarity. Open sea has memory but no finite congestion capacity. Preserve this separation.
- #2110 causal classification and #2111 exact accepted input receipt read are reusable evidence, not authorization to activate a new movement rule. #2112 is opt-in terrestrial time-budget experiment. Its passed checks cannot substitute for architectural approval or integrated gameplay qualification.

## Audit backlog (no implementation authorization)

1. Trace commercial maritime freight versus remote military freight and self-propelled effort/operating inputs. For each charge and each capacity benefit document source, quantity, route, payer and represented physical service. Confirm no duplicated transfer, fuel, tariff, congestion or capital advantage; do not remove independent costs simply because both correlate with distance.
2. Confirm current procurement anchor semantics, rights, route discovery, alternative port/base choice and ally access. Do not equate the existence of a friendly port with a valid service entitlement. Candidate base selection should reuse existing authorized logistics and economic cost comparison. Verify separately air last-leg pricing and physical interpretation of air presence.
3. Evaluate the existing autonomy variants (port capability in rate and autonomy versus rate only) by isolating represented effects; no parameter or exponent is approved here. Test uniform treatment, finite shared resource pressure and repeated-use consolidation independently. No duration-dependent cost in model B.
4. Before any later operating consumer: establish accepted receipt provenance, timing and shared resource allocation, stationary versus moving demand, no duplicate charge, no fictitious input and no double use of the same availability. Retain historical replay and existing combined loss until qualified replacement channels are ready. Neither #2112 nor its extensions are a current delivery commitment.

Acceptance for future work: actual conserved commodities and settled accounts, reproducibility, isolation of effects, reachable versus blocked support, valid rights and no hidden duplicated costs/benefits. Compare stationary equal-distance forces with different deployment ages under identical current conditions: same per-turn support quote, other things equal. Distinct route histories may naturally change consolidation/finite congestion; elapsed time alone must not. Assess long-range support and alternative bases with controlled tests, then real Manual Lab evidence; no arbitrary range calibration now.

## Governance

Keep #2112 draft, suspended, unmerged and outside the next baseline. No change to kernel, Worldgen, Godot, military rules or game profiles in this decision. Do not resume a military development cycle automatically. The next proposed activity is a read-only cross-system logistics/accounting audit under the existing economic roadmap, not new military functionality. Return to the operator for any material choice of physical law or calibration.
