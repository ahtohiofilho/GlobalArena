# LAB-01C — regional board continuity and vertex witnesses (2026-12-10)

LAB-01B #1036, SHA 8a1ef2d1c8314a875af07fe2db845a116fdf5440: three workflows / four jobs passed (R118 148933905537, state hash Ubuntu 148933905744 / Windows 148933906210, focused 148933906412: 377/377). Both geometry cases passed.

| Regions / tiles | Exclusive | Double | Triple | Regional vertex signatures | Audit ms |
|---|---:|---:|---:|---:|---:|
| G8/G48 | 16482 | 5280 | 1280 | 1280/1280 | 536 |
| G12/G48 | 12662 | 7800 | 2580 | 2580/2880 | 701 |
| G8/G96 | 78042 | 12840 | 1280 | 1280/1280 | 1932 |
| G12/G96 | 71282 | 18360 | 2520 | 2520/2880 | 2458 |

All four: no uncovered tiles, >3 memberships or unexpected pairs/triples; all regional edge signatures represented. Times are CI observations only. Missing triple signatures are not assumed to be errors or to be boundary cases until independently classified.

LAB-01C reuses the existing spherical probe and its ephemeral membership references, adds BFS connectivity within each regional board on the immutable physical graph, verifies reference accounting, and separately locates each regional vertex in the fine polygons (closed containment vs strict interior, with the existing diagnostic epsilon). Strict interior must witness all three incident regions in that tile; for boundary points, the union of touching tiles must witness all three. The missing triple signatures should be accounted for by boundary cases; any ambiguous point or contrary evidence fails visibly for investigation. No imposed board size, shared-ring pattern or count. The point-location scan is independent of the candidate membership lookup but uses the same geometry and tolerance, not a fully independent exact arithmetic oracle. Brute-force cap scans are research reference only.

No terrain taxonomy, gameplay, regional ownership, population allocation, persistence, production materializer or CI changes. Prior PRs remain open, no merge. If structural gates pass, proceed to LAB-02 fine-first worldgen experiments; defer further geometric optimization and exact fractional area weights until a concrete need. Integrated baseline remains required before LAB-08/09.
