# LAB-05B — Multiple physical anchors without regional teleportation (2026-12-11)

Base #1056 / 1f98c2cb52f4816812ade70320a9ad71d2be7ed5: workflows green. Focused job 149238248178, 111/111 tests, 51.5121s test execution, 24 selected classes, no extensive economic cases. Actual G8/G48 seed 20261013, regions 1->3, anchors 707->711, 2 edges and effort 4.

## Contract

A region is not a physical position. Preserve each physical endpoint in the regional connection witness; two links sharing a region do not necessarily share an anchor. Enumerate candidates for adjacent regional pairs using supplied, physically reached anchors, deduplicated by (region, tile) and ordered deterministically. Reuse LAB-05A pair-exclusive association, physical known-route planner and reverse tie rule. Do not select a single cheapest regional edge or a mandatory center. Compute geometric board references once per query rather than once per anchor pair. No automatic anchor placement or persisted graph.

A connector between distinct reached anchors is a real known physical path with separate categorical effort; equal tile is a one-tile, zero-effort path. The connector may leave a regional board; this is a physical witness, not a policy for within-region transport. A caller cannot infer a free connector merely from regional labels. No implicit route stitching, economic optimization, freight conversion or production activation. Candidate enumeration and repeated shortest-path calls are intentionally research scope; cache/multi-source optimization and graph composition require evidence, not speculative complexity.

## Tests

Reuse the existing generated G48 crossing fixture; explore a second distinct pair-exclusive anchor selected from a real land path on either side. Before arrival it cannot produce another witness or a connector. After arrival test exact two distinct anchor-pair witnesses, deterministic order under shuffled/duplicate/invalid input, parity with single-pair API, known-only paths and effort, positive-cost physical connector and zero-cost same-tile control. No mutation from queries. Existing lake, river, fog and minimum-effort tests unchanged. No additional world generation, no CI policy change.

This does not yet certify three-region composition, naval connections, automatic anchors or the eventual economic graph. Gate A player-facing visual and interactive review remains pending under the 2D relief direction documented in LAB-05A. No Godot, economy, infrastructure, persistence or production changes. No local compilation; draft, CI pending, no merge.
