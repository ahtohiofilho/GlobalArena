# LAB-03E — Retention geometry and topology (2026-12-10)

Stacked on #1045 / c203403726a174ee84b95acffaf1dd82d9441554: 3 workflows, 4 successful jobs, 382 focused tests. No merge or production activation.

## Motivation

LAB-03D's corner coverage is measured at potential spill level, while the candidate water level is usually lower. A single equal-spill component can contain multiple disconnected pockets at that lower level. Compare the original proposals with a stricter, read-only geometric proxy before selecting coefficients or activating surface changes.

## Comparison

Keep the original LAB-03D supply, loss, candidate level, tile assignment and depth threshold unchanged. Within each assigned retention basin, connect vertices only along existing two-land-bank physical edges whose bank elevation sum is strictly below the candidate level. Equality is excluded as a conservative, zero-depth boundary convention. No additional numeric threshold. A vertex without such an internal connection is not counted; count only corners belonging to a single connected subcomponent. Reapply the existing discrete classifier with that count to LAB-03D proposals. No new proposals, no terrain-family quotas or tactical elevation modifiers.

This is a conservative channel-sill proxy, not surveyed vertex elevation, measured area or proof of inundation. It may reject real isolated pockets; a common level across disconnected pockets is still a LAB-03D approximation. The comparison does not recalculate basin allocation, evaporation, loss or water level. A separate candidate ledger will be necessary before selecting a final hydrologic method.

Group refined lake tiles by shared physical edge (not corner contact); report component count, largest component, multiple source basins and adjacency to pre-existing water. Cross-basin or sea contact is diagnostic, not evidence of a hydraulically valid connection.

For every existing raw drainage edge, report zero, one or two proposed water banks and contact with proposed lake tiles at each endpoint. Two-land-bank edges remain candidate river geometry; one-bank edges are candidate shorelines, two-bank edges candidate submerged courses. Endpoint contact flags are potential inlet/outlet interfaces, not confirmed flow exchange. Neither remove nor reroute edges. Keep the original flow unchanged; do not infer a post-retention water budget. Wetlands remain land.

## Gate

Reuse the four G48/G96 and two-seed fixtures and all three LAB-03D loss profiles. Report refined counts, changed classifications, lake adjacency components, per-source terrain residuals and five existing candidate river cutoffs. Assert determinism, no promotion/new proposal, coverage bounds, independent reachability of retained lake corners, lake tile accounting, exact edge-bank and endpoint incidence, and immutable terrain/flow. No new quota or final cutoff. No local compilation performed; CI pending.

Next: inspect counts and spatial previews before selecting or replacing this geometric proxy. Resolve water accounting, hydraulic inlet/outlet connectivity, lake/ocean distinction, disconnected levels and shore semantics before activation. River SVG review remains pending. No Godot, economy, military, production, CI workflow or authoritative drainage changes. Integrated economic baseline remains due before LAB-08.
