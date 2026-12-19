# WORLDGEN-LAKE-MOUTH-02 — Lake receiving terminals

Base #1551 exact head green, 21 focused tests. First policy resolved 513 of 517 direct inlets across four seeds; seven weak inlets removed. User approved a simpler rule: every course entering a lake ends there, no main inlet inherits the ocean mouth. A lake can have rivers entering it without a materialized downstream river. Preserve 4/8/16M reference thresholds.

## Implementation

In the calibrated candidate only, classify direct lake inlets as receiving mouths independent of downstream flow. Distinct, unambiguous inland lake-to-lake contacts are also receiving mouths. Reverse traversal of the conserved DAG resets terminal and branch discharge at each inlet, while ordinary terrestrial junctions retain largest-incoming continuity and weakest branch discharge inheritance. Lake terminal threshold is 8M, ocean terminal threshold 16M, local 4M, subordinate branch 8M. No length rule. Keep the original ocean discharge map as a diagnostic, not the gate for lake-terminating courses.

For the apparent short river returning to the same lake, distinguish verified inland, single-basin components (same spill level). Suppress the gameplay materialization of a direct same-component contact, or a directed outlet-to-inlet excursion through terrestrial reaches without a separate lateral feeder reaching the local cutoff. Keep ambiguous contacts, coastal/multi-basin returns and excursions with a potentially independent visible feeder unchanged. This is a conservative classification criterion, not a claim that every such course is physically impossible. The screenshot has not been matched to actual edge IDs. No raw flow is deleted or rerouted. The new receiving boundary sets and canonical river IDs are tagged in physical identity. Prior policies remain available for matched diagnostics. No renderer changes.

## Validation

Synthetic thresholds including largest inlet below 8M, lake tributaries without a qualifying ocean outlet, same-lake short excursion, separate lake contact and independently fed excursion. Four matched G48 worlds check unchanged raw edges, retention geometry, lake outlet flow, water losses and conservation; verify actual receiving-mouth masks, suppressed returns, identity and record changes. Run prior lake-mouth regression and physical calibration native startup/turn cases. No Godot or cross-platform hash/depth execution required for this classification-only gate.

## Next increment: WORLDGEN-LAKE-EQUILIBRIUM-01

Approved scope: generation-time water balance using all explicit and implicit runoff, including imported residual inflows once (not a second local water source). Determine topographic inundation-area/depth/volume relationship from existing shared field and connected basin geometry. Volume is storage, not continuous throughput. Resolve equilibrium level below spill when losses can consume supply; at spill pass excess to downstream basin/ocean. For discrete area steps, use a continuous or bounded partial-inundation approximation with explicit conservation; no arbitrary minimum lake-size/river-flow ratio. Use existing climate-dependent lake loss response first, disclose limitations of dimensionless units and ice losses. Existing raw DAG routes to ocean and current overflow-only acceptance is not yet a closed-basin model: implement conservative routing/loss accounting before claiming endorheic lakes. Keep the physical runoff from nonmaterialized tributaries. Test nested basins, dry/closed/overflow cases, no duplicated imported supply, and local/global conservation. No per-turn water simulation. This next increment has not been implemented here.

Then independent 16-seed panel, effective soil moisture and LOGISTICS-PHYSICAL-01. Preserve approved relief and thermal sensitivity; avoid optimizing on extreme seeds. User's port discussion: candidate distinction between port capital and natural waterway capacity remains a proposal for the logistics cycle, not a committed numerical balance.

No merge.
