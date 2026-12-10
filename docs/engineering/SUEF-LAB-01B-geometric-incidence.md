# LAB-01B — geometric incidence candidate (2026-12-10)

Baseline #1035, SHA 7de28f78e971075db3bbfffdae6a9d01b61495fc: 3 workflows passed, 4 jobs (R118 depth 148924849211, state hash Windows 148924847041 / Ubuntu 148924847323, focused 148924847809 with 377/377 tests). Both LAB-01A cases passed; topology IDs, adjacency, cell kinds and incidence unchanged by regional aggregation.

Focused log telemetry (single CI observations, not performance targets):

| Regions / physical | Fine tiles | Exclusive | Double | Triple | Graph generation ms | Audit ms |
|---|---:|---:|---:|---:|---:|---:|
| G8/G48 | 23042 | 19842 | 1920 | 1280 | 1016 | 1746 |
| G12/G48 | 23042 | 18722 | 4320 | 0 | 1016 | 984 |
| G8/G96 | 92162 | 85122 | 5760 | 1280 | 6974 | 4661 |
| G12/G96 | 92162 | 79202 | 12960 | 0 | 6974 | 4684 |

All coarse edge signatures matched; unsupported owner counts zero. G8 matched 1280/1280 vertex signatures, G12 matched 0/2880 at both resolutions. These are nearest-graph-anchor memberships, not physical polygon intersection. Do not enforce triple sharing or discard G12/G96 on this evidence.

LAB-01B compares the existing spherical geometry of independently generated physical and regional meshes using convex polygon separation on oriented great-circle edge planes. Conservative chord-radius broad phase; tolerance 1e-10 is diagnostic, not a canonical threshold. Point/edge contact alone excluded; near-degenerate slivers may be omitted. Assumes convex polygons within a common hemisphere for nearby candidates; invalid convexity fails visibly. Measures exclusive/double/triple/other/uncovered, expected and unexpected regional edge and vertex signatures. All physical tiles must have at least one positive-area candidate; no predetermined membership distribution. Broad phase scans all region/tile pairs, acceptable as a research reference, not a production performance contract. No new ownership map, no weighting, no terrain, no economic changes. No production activation. Compare telemetry before deciding whether actual overlap, graph membership, or another coherent rule is suitable; follow-up should independently validate geometry/tolerance and connected footprints if warranted.

CI pending. Keep scale-six production materialization unchanged. Branch stacked on #1035; no merge to main or laboratory integration branch.
