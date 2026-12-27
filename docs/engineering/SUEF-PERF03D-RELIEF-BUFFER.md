# PERF-03D — retained terrain face buffer

Base #1916 a184d286619a048ec27e2b2ecfeee01f5678bf30: four workflows green, 35 bounded pan/bearing reuses, five distant reanchors, 1000 additional coverage rays, prior zoom and picking gates green. On the same CI cases, zoom round trip including coverage took 46.96/35.82/36.16/34.12/118.81 ms. These are runner measurements, not Intel UHD FPS.

## Decision
Before building a new sector-cache architecture, remove a concrete source of temporary managed allocation on unavoidable rebuilds. A face was a reference record, newly allocated per triangle and cloned for every material-weight update. Store the same fields inline in the existing reusable List<Face> as a readonly record struct. Preserve all face order, winding, triangle intersection, material weights, texture coordinates, normal computation and mesh submission. Also stream the same ordered conserved-lake polygon fan instead of allocating a projected array per polygon. No change to mesh density or game authority.

## Gate
Use the existing cold/warm forced rebuild contract: same immutable source and camera, exact coastal geometry witness including material/texture fields, same rivers/mouths and vegetation counts, same source index and canonical bank cache reuse. Additionally require the same face count and retained list capacity, value-type storage and report warm cumulative thread allocation. Require the new witness in each actual G96 profile plus seed 555555555. Prior warm allocations on #1916 runner: A 22010616; B 24357640; C 24666104; D 29992608; reported seed 107796752 bytes. Compare to these after CI; they are not peak RAM. Preserve all coverage, picking, strategic and state gates.

## Limits
Larger contiguous managed face buffers can increase first-build allocation and retain peak capacity; value copies also have a cost. No guaranteed speedup until measured. Native mesh uploads remain unchanged, no chunks or sector caching introduced, no climate/height adjustment or quality reduction. After CI, prefer a matched manual performance check before committing to the larger sector-cache refactor. No merge.
