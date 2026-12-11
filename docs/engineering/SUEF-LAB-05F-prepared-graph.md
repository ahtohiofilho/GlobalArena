# LAB-05F — Prepared graph and two endpoint trees (2026-12-11)

Base #1059 / 83fd3100d579dfb1a840157cd901595c47bd723b: both triggered workflows green. Focused job 149771034817: 111/111, 48.3683s test execution, approximately 93s total; selector self-tests passed, 24 classes, zero extensive economic cases. No R118 run triggered for this test-only change.

Six G8/G48 disjoint regional triples: center/multi effort 152/146 (two improved, four equal; 3.95% total reduction). All six multi costs equal direct physical lower bounds. Measured cold-ish query time sums 1650.670/1721.749ms, allocations 709901072/772867072 bytes. Cumulative allocations are not live memory; small sample and shared runner timing do not establish production overhead. Cross-product 228 vs 36 same-anchor candidates with exact parity (84.21% fewer combinations). Mixed geography witnesses repeated unchanged.

## Optimization screen

Keep existing exhaustive screen as reference. In the same six fixtures, use already prepared immutable board references and one known physical adjacency graph. Derive edge cost via existing KnownStepEffort in both directions; assert symmetry and exclude unknown/unpassable edges. Two single-source shortest-path trees from fixed outer endpoints provide distances and predecessors for all reached candidate middle anchors. Evaluate center cost and min summed distance at an eligible middle anchor, tie by physical ID. Reconstruct actual paths for both arms, including selected intermediate anchor, verify exact effort parity with exhaustive reference, endpoint identity and known-edge continuity. No extra world generation. One first-case warmup. Report graph edge count, settled count, searches, selected anchor, time and allocations for prepared graph build, two searches and both path reconstructions together; membership verification and prior geometric preparation excluded from this timing, so not directly equivalent to cold full enumeration. The original measurement includes geometry and verification. Do not claim whole-turn speedup or use arbitrary latency threshold. No production optimizer yet.

The reference graph is the same static symmetric categorical effort for both arms; no extension to distinct infrastructure, congestion, multimodal or directed cost before evidence. No automatic anchor placement or economic graph binding. If parity and cost favorable, carry multiple anchors as laboratory hypothesis into infrastructure, with fallback preserved and production scalability still open. No need for endless additional terrain-only benchmarks.

## CI preflight

Existing LAB-04/05 test class and docs only. No application or workflow changes, no broad fallback authorization, no new world generation, no new test class. Expect existing 24-class floor and genuinely affected test classes only, no extensive economic cases. Full integration regression remains required. No local C# compilation; scope and runtime pending. Draft, no merge.
