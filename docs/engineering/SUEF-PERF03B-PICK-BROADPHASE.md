# PERF-03B — resident picking broad phase

Base #1914 eb7e68b43cdaf311aa43c0d02bc92cdf7909f293: all four workflows green. Five actual G96 review cases passed 20 camera-only zoom changes, zero relief rebuilds and 500 sampled coverage rays, in addition to the 375 fresh coverage rays. This is a qualified bounded zoom path, not a local FPS result.

## Why this increment
The operator's full-review pan sample measured 55 Hit calls, 20.78 ms mean, 32.89 ms maximum, with no relief build in those calls (low allocations); the zoom sample also included synchronous preparation inside Hit. Picking previously tested every submitted face on every pointer event, including about 234000 faces per pan-window submission in the local sample. Avoid this unnecessary scan before taking on the more invasive spatial mesh-cache architecture.

## Implementation
Build conservative axis-aligned bounds for contiguous runs of up to 64 faces from the same tile, once at resident mesh construction. Include walls and wet faces in their original order. Reuse list storage and keep bounds in the same world coordinates as the triangles, independent of camera pan, bearing and zoom. At pick time, reject blocks using a double-precision slab test with a small conservative padding. Test surviving triangles using exactly the prior intersection formula and strict nearest-distance tie rule. No replacement mesh, no change to disclosed source or picking authority. No new per-pointer collections.

## Gate and limitations
Compare indexed and exhaustive triangle scans on 25 rays at all three independently built zoom levels and four reused zoom levels in each of the five actual G96 review cases (875 paired rays). Require identical tile IDs and fewer exact triangle tests in each configuration. Preserve the existing coverage, atlas, zoom reuse and state-hash gates. Log triangle test counts and timings separately; exhaustive parity work excluded from the PERF03A zoom sample. This is not an exhaustive proof for every possible ray, nor a measured Intel UHD speedup. Bounds construction adds work to each rebuild. No changes to terrain rebuild frequency, GPU uploads, climate, game rules or quality. The larger pan/sector-cache work remains the next architectural target; do not infer that picking alone resolves the 827 ms local rebuild bottleneck. No merge.
