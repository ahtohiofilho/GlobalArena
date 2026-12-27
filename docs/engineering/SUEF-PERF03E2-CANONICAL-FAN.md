# PERF-03E2 — canonical fan geometry, preparatory layer

Base #1918 8fb054ba95f8977e4c4b3b10e22ed0a6c2556165: all four workflows passed. Five distant-return cases reused 3168, 3012, 3000, 3000 and 15702 bank entries, with 375 coverage rays and exact returning geometry/material parity. No eviction occurred in that panel; maximum retained entries 72586 of 98304.

## Geometry separation
Ordinary banks in the calibrated full-review sector cache now retain five immutable canonical fan vertices: chord fraction, interpolated unscaled height and globe-fixed scaled 3D anchor. The vertex pairs are consumed by the terrain triangle builder rather than recomputing heights and UV anchors on each rebuild. Project the cached fraction through the existing current-view endpoint mapping to preserve float seams and shared normal keys. Fault-specific variable subdivisions retain the direct path. Lake clipping, material blending, normals, tree sites, rivers, picking and mesh submission retain the existing implementation. Immutable source identity and sector eviction own the cached fan lifetime; no cross-source disclosure.

This is a first canonical geometry component, not yet complete independent triangle-sector rendering. The five-vertex array increases retained memory; entry budget is unchanged but not a byte cap. Do not interpret input-cache hits as avoided mesh builds or uploads.

## Qualification
Retain all prior tests. On the warm identical-window build, verify each cached ordinary fan vertex against direct calculation and preserve exact returning geometry/material witness. On the distant-return path, require positive fan cache hits and verify every submitted terrain triangle vertex (including wet faces and walls) against the independent horizontal projection of its canonical texture anchor, within .001 local units. Log checked vertex count and maximum discrepancy. This tests the mapping needed for a future shader or sector transform, not equivalence of GPU normals or independent sector seams. No local FPS claim.

## Next decision
The remaining structural target is persistent sector triangle payloads and GPU resources across re-anchors, with canonical projection, conservative local coverage, and explicit shared-normal/river/selection contracts. Evaluate whether this architecture is affordable rather than expanding the world into a monolithic permanent mesh. No new quality reduction, climate adjustment or accepted-state changes. No merge.
