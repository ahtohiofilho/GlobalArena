# R243C — Raw fine polygon-boundary hydrology

Certified base #920 HEAD 76684dc: 30/30 returned workflows, 61 consolidated tests; 524 analytical catchments, 510 coastal and 14 inland, 1134 land tiles, total runoff proxy 592482044, largest catchment 18 tiles, maximum catchment runoff 13159908. Source: run 47305451274, job 144947166306.

## Boundary graph

Rivers must run longitudinally along shared polygon edges, while movement and trade cross edges transversely. Reuse existing fine Goldberg vertex and edge identities; no mesh cutting, new geometry, or center-to-center rendered river lines. Keep R243A/B cell drainage and catchments unchanged. This is an independent candidate boundary-flow projection of the same signed elevation and moisture inputs, not an embedding of the existing cell drainage paths; destinations and basins need not coincide. Do not combine the runoff totals of the two models.

Every land tile contributes its raw moisture proxy exactly once. Divide among its 5/6 incident edges then between their two endpoints, assigning integer remainders by canonical identities; coastal edges contribute but ocean tiles do not. Vertex elevation is the sum of its three incident tile elevations (proportional to their mean), not a measured physical vertex altitude. All-water vertices inactive, mixed vertices terminal coastal outlets, all-land vertices route along one incident edge to the strictly lower vertex with lowest elevation sum, tie-break by vertex ID. Inland minima remain sinks. Accumulate high to low, preserving raw selected directed edge flows even when zero. Unselected edges have no directed flow row. Strict descent excludes cycles and opposite directions on an edge. At most one outgoing edge per vertex; converging flows add. Coastal edges may contribute locally but do not carry longitudinal routed flow in this prototype; rivers can reach the shore on interior edges.

## Boundaries

This is a minimal single-flow candidate consistent with R243A/B's current C# descent contract; historical alternative multi-flow slope weighting, terrain carving and coastal-edge routing are not ported. These choices, including approximate vertex altitude and terminal shore behavior, require evaluation before final hydrological acceptance. No physical discharge or area weighting, lakes, canonized river mask, threshold, ice navigation rule, gameplay, UI, save/hash format or AI change. The underlying geography identity is preserved, not a new signed boundary algorithm format.

One additional real-fixture contract in consolidated CI checks actual edge endpoints, strict descent and canonical choice, unique directions, vertex/local/global conservation, deterministic repetition and unchanged world state. No new workflow or test matrix, no local compilation or merge. Next R243D: inspect actual raw flow evidence, reconcile threshold and any prior canonization requirements, and keep the raw layer intact. No artificial target river count. #906/#913 preserved.
