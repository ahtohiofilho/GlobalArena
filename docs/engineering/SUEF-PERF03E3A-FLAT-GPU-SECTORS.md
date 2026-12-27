# PERF-03E3A — first resident canonical GPU sector path

Base #1919 c47128fd0aa738c4ab2a117d4526b2ad1eddb892: four workflows green; 27,707 canonical fan readings reused on the five revisits; 344,655 submitted terrain vertices independently checked against the canonical horizontal projection. Worst discrepancy 0.00001945 local units. Existing geometry, picking and coverage gates passed.

## Actual GPU residency, deliberately narrow first increment

The existing flat-face subset with all three shared vertex normals exactly vertical and all heights equal can be reprojected without a new normal field. Group those faces by stable geographic sector, retaining exact ordered canonical anchor, height, tint and material selector payloads. Keep one ArrayMesh per cached sector; when the ordered payload is identical, reuse that resource even after the camera changes projection anchor. Update the shared shader's east/north/factor uniforms instead of uploading those vertices again. All other faces remain on the original projected mesh, with original shared normals. CPU faces, picking, wall and lake/river geometry, fog and simulation stay authoritative and unchanged. No permanent whole-world mesh.

Enable only for the calibrated full-geography manual A/B/C/D relief profiles. GA_SUEF_FLAT_GPU_SECTORS=0 provides the old monolithic submission for comparison. Clear on source change or invalidation; discard inactive least-recently-used sectors until the retained count is at most 600,000 vertices. If the active eligible set itself exceeds the budget, fall back entirely. The count is not a VRAM measurement; there are retained CPU payloads and native resources. Temporary construction can exceed the retained budget. A changed partial sector is replaced, not reused; no quantized comparison or hash collision assumption.

## Validation

Retain all prior gates. In each of the five actual G96 scene cases, build a wide ocean window and force a different projection anchor .009 radians away. Require positive actual ArrayMesh reuse, 50 sampled CPU geometry rays, and active native mesh array count/anchor/height/UV verification plus the independent canonical projection witness. Verify no face is omitted or duplicated in the combined submission. Let the GL compatibility renderer consume the new resources before closing the smoke scene; retain shader error gate. This does not prove pixel-identical rendering or frame-time improvement; local Intel UHD visual and performance homologation remains required. Log cumulative sector hits, uploaded/reused vertex counts and budget at F9 probe boundaries.

## Remaining work

This is real GPU resource residency for a restricted subset, not general chunk streaming. The CPU still constructs all local faces, shared normals and river/asset geometry on a re-anchor. The remaining sloping terrain still uploads through the existing path. Extending the cache to sloping sectors requires a camera-independent normal/seam contract and geometry payload preparation; do not extrapolate the flat-face results. Evaluate total allocation/mesh upload and frame time, including the additional grouping overhead and draw calls, before making the experiment permanent or broadening it. No climate, economic, resolution or kernel changes. No merge.
