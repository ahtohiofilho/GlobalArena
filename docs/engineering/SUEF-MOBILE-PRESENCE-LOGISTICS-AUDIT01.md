# SUEF — Mobile presence audit 01: freight, operating consumption and access

Date 2026-12-31. Read-only source audit at #2113 d26c3dbe4467847ece08aa794d3c80d00d2b3119 (documentation decision based on the green #2111). #2112 remains outside ancestry, suspended despite successful checks. No workflow runs listed for the documentation-only #2113 head at review. This is a trace of existing code and test contracts, not newly executed numerical evidence or a new military development cycle.

## 1. Accounting responsibility matrix

| Service or quantity | Current authority / evidence | Payer or effect | Audit disposition |
| --- | --- | --- | --- |
| Commodity sale to land procurement node | FoundationPhysicalEconomicAccountingProposal; SuefEconomicClose | Seller net = gross minus physical freight, third-party tolls and tax; buyer's realized maintenance burden = maintained quantity * common local price | Distinct from remote continuation. Do not add seller freight again to buyer price. |
| Actual remote maritime delivery from anchor | SuefMilitarySeaFreight.ReadShared; SuefRealizedMaintenance.Read; SuefSustainabilityPressure.Read; SuefFirstEconomicPublication | Owner of supported unit pays the additional remote freight in the single verified maintenance settlement | Explicitly separate segment; no structural duplicate of the land-destination purchase identified. |
| Fuel of the supported presence | SuefMilitaryCandidateCatalogue; SuefMilitaryUnitPolicy.Project / Close; #2111 receipt read | Fixed per-turn commodity basket; today mixed into integrity loss | Distinct from abstract carrier service in principle; current coefficients do not separately identify carrier fuel. No new explicit carrier fuel ledger. |
| Actual unit movement | SuefMilitaryUnitPolicy.Move; SuefBoundNaturalLogistics.QuoteMilitaryNauticalLeg | Existing physical time/effort, actual shared finite-resource load | Not a second commodity delivery. Keep distinct from supplies transported to it. |
| Finite congestion | SuefAquaticResourceScope.Shared.Next | Commercial deliveries and actual remote maritime cargo, plus verified movements through finite resources | One shared load history; no deployment-age input. |
| Route familiarity | FoundationUniversalUseConsolidationPreview; shared history | Prior use changes the route premium, including open sea | Independent of finite capacity; no artificial open-ocean congestion. |

### Trace and limitations

- SuefPhysicalCalendar.Evaluate projects opening needs, attributes them along actual presence, classifies unreachable requests, and merges admitted demand into the existing market. Temporal claims retain actual remote position, procurement node and commodity. The total basket remains constant per turn; movement redistributes it rather than increasing fuel with operating effort.
- SuefMilitarySeaFreight.ReadShared groups actual accounting receipts by owner/node/item; quantity for each admitted remote group is floor(requested * min(total demand, actual received) / total demand). Convert only that quantity to cargo and calculate its remote burden. Air rows are explicitly excluded. First hop represents port access; subsequent sea hops are quoted using the existing autonomy function. No extra destination-port charge for a remote force in open water. River routes use their admitted aquatic witness.
- SuefEconomicClose.Evaluate calculates market/accounting first, invokes remote freight on those actual receipts, then closes shared traffic history. SuefSustainabilityPressure.Read adds bucket burden and remote sea freight once. SuefFirstEconomicPublication publishes the verified total once and verifies cash/debit reconciliation. This is evidence of separate accounting stages, not proof that all paths or rounding cases have been exhaustively tested.
- Important residual: final remote price is not a fully integrated input to the market's source/base choice; the current flow is procured at the specified anchor, then the remote cost is assessed. A negative balance can be recorded rather than rejecting already received cargo: cash insolvency must not be described as immediate physical cutoff. Confirm desired finance/admission behavior separately; do not create a military-only wallet.
- Potential numerical mismatch to audit before further consumers: remote freight floors each group's proportional delivered quantity to integer microgoods while sustainability attribution retains rational shares. With multiple remote slices the sum of freighted quantities can be below the exact attributed total by rounding residues. Not proof of a material product defect or authorization for a new rounding law.
- Existing combined military integrity loss still includes food, fuel and materials. #2110 classifies, #2111 reads; neither replaces the loss. This is a known causal mismatch with the accepted three-channel direction, not an additional monetary debit.

## 2. Capital / autonomy comparison

FoundationMaritimeAutonomyPreview.Quote uses c*d/F*(1+d/(A*g)), with g=F (OriginCapabilityInRateAndAutonomy) or g=1 (OriginCapabilityInRateOnly); fractional implementation is consistent at integral distances. SuefExperimentalStartup composes the full law by default, with A=1 half-edge in that constructor. This is existing policy, not a newly endorsed calibration. F is derived from activated port capital. The departure physical rate also responds to capital; finite port congestion and effective capacity are independently modeled. Different services can legitimately benefit from the same capital. The extra F in the nonlinear open-water term is the specific candidate for isolated comparison, not proof of duplicate benefit.

Illustrative normalized arithmetic, c=1 and d/A=10, costs expressed in units of c*d:

| F | Full law | Rate-only law |
| --- | ---: | ---: |
| 1 | 11 | 11 |
| 2 | 3 | 5.5 |
| 4 | 0.875 | 2.75 |

At long distances the dominant term scales approximately as 1/F^2 in full versus 1/F in reduced. Both retain convex distance and no hard range. Under full law port investment may substitute strongly for geographic proximity; rate-only retains stronger incentives for an advanced base at the same capital. Whether that is beneficial is a product/physical calibration question. Preserve current law for now. Do not stack a deployment-duration penalty or a second distance-based fulfillment discount on native mode.

Existing FoundationMaritimeAutonomyTests.CandidateAndReducedLawPreserveCapitalResponseAndNoHardRange already isolates the variants; CoastalScaleCalibrationRetainsEconomicThresholdAndSharedCongestionResponse verifies a commercial intermediate scale may compete with direct shipment, with real congestion. These fixtures are not evidence that the remote presence can select alternative bases. No new tests run for this document.

## 3. Bases, access and air: audit findings

- MilitaryUnitRuntimeState.SupplyTile selects AirBase, Embarkation.Port, or TacticalTile. SuefMilitarySupplyPolicy.ProjectRequests groups by owner and that existing anchor. Maritime launch requires surviving owner port capital and known admissible water access, including hostile blockades. Air requires owner's surviving aeronautical industry at the existing anchor and known route. Native procurement is binary reachability; no arbitrary maximum hops or legacy distance discount. River access extends verified aquatic routing.
- Current paths from this anchor are not a general least-total-cost choice among all bases: ocean-only path uses hop BFS and port tie ordering, river fallback uses existing aquatic solver. Commercial route evidence can include coastal scales, but the fixed-anchor remote consumer does not thereby acquire arbitrary allied base rights or dynamic anchor selection. SuefOperationalAccess forbids hostile titles and owners; non-hostility is not a paid service grant. Do not describe alliance-based procurement as implemented.
- Maritime and air share remote-demand provenance but not fully equivalent pricing. Air last-leg work is identified, and the maritime settlement explicitly omits it. Treat as missing verified air-freight integration in this path, not as proof of free air operation throughout every subsystem. No proposal to replicate sea law blindly for air.
- Existing infrastructure service rights, tariffs and route selection should be reused, if future product scope warrants alternative bases. No new market, second logistics network, or ownership rule.

## 4. Recommended disposition

1. Retain model B and all existing dynamics as the baseline; no evidence in this static trace justifies deleting the maritime last-leg charge or disabling physical movement/congestion.
2. Before changing autonomy parameters, compare matched full versus rate-only freight under identical distance, port capital, actual cargo and prior congestion. Compare nearby versus distant admissible bases with commercial access cost included. Hold deployment age out of the inputs; same current circumstances must give same rate. Use existing contracts, then real product evidence if warranted.
3. Keep alternate base selection and missing air last-leg integration as backlog, not an immediate new military feature cycle. Current fixed anchor is an important limitation on the expected emergent geopolitics.
4. Before approving any use of fuel availability in movement/operation, reconcile actual operating need versus fixed basket, same-turn versus prior-close causality, financial admission versus actual settlement, rounding and the combined integrity loss. Do not reinstate #2112 by default.

No production file, policy, hash, scene, profile or gameplay changed. No numerical calibration approved. No merge. Next decision should concern whether the identified gaps are material to the current economic/product roadmap; avoid expanding the military subsystem solely to close an audit checklist.
