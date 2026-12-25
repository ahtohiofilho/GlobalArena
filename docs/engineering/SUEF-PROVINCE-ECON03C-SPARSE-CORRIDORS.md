# PROVINCE-ECON-03C — Sparse installed corridors and local alternatives

Base #1842 / 38d7145d5736aa37e4d4485c1b264ca5a65a91c1: four successful workflows; focused 5/5 (run 51791362354). G48/G12 12/48-region tests completed; G96 not measured.

## Observed reference results

Same experimental route representation and ordered query batches, repeat mean of two batches (milliseconds):

| Region count | Fine | Eager overlay | Compact overlay | FIFO 32 |
|---|---:|---:|---:|---:|
|12|2.469|2.545|2.858|25.241|
|48|17.593|30.050|15.813|88.846|

At 48 regions: 609 physical nodes, 421 retained nodes, 3,120 directed physical arcs, 960 directed crossings, 3,960 cached shortcuts. 2,118 reachable / 186 unreachable ordered pairs; exact reachability and costs preserved. Last repeat allocation: fine 9,380,776 bytes, eager 8,568,168, compact 11,371,768, FIFO 125,801,152. FIFO evicted 57,754 local source entries cumulatively over three batches, causing expensive recomputation. A fixed tiny global cache is not a viable default in this workload. Compact repeat is only modestly faster than matched fine and allocates more; no decisive ROI for exhaustive interfaces. Fixed-order timings are noisy and not full economic turns; cold measurements and setup differ. No production decision on this evidence.

## Sparse candidate

Retain registered economic query endpoints plus endpoints of admitted installed ground links. Preserve installed directed edges. From each retained node lazily explore paths of at most three physical edges, independent of provincial boundaries and without forbidding use of installed edges. Use dynamic programming with a separate label for each exact hop count, so cheaper longer prefixes cannot incorrectly suppress shorter ones. Record the cheapest witnessed path to each reachable retained node. Cache within this seller's frozen graph only. Search the resulting sparse graph with Dijkstra. Local connections may be chained and can cross any provincial boundary; three is a search radius, not a maximum legal trade distance. All links retain original physical resource IDs and directed rate/tariff. No capacity duplication, no new access, no forced infrastructure stop.

Compare three modes:
1. Candidate: sparse graph only, quantify missed reachable pairs and relative cost excess.
2. ReachabilityFallback: fine search for targets missed by sparse graph, but reachable sparse detours may remain expensive; not a valid exact replacement.
3. Certified: accept a sparse candidate only if its cost is no larger than the minimum cost of an exactly radius-edge prefix from the origin (or no such prefix exists). Every longer physical walk has such a prefix and strictly positive remaining cost; all paths up to the radius were considered, including a direct shortcut to any query anchor. Therefore such a candidate is optimal. Otherwise use one exact fine search per origin for all uncertified/missing targets. This deliberately conservative bound allows cycles in prefixes; many longer routes will require fallback. Equal minimum costs do not certify identical tie-break route or settlement. This mode provides exact distance/reachability only. Fallback does not use an omniscient oracle to decide which candidates are wrong.

## Validation and metrics

Two additional synthetic tests: natural cross-province access and fallback for a longer gap; an installed detour that is reachable yet strictly worse than an uninstalled four-edge alternative, including direction-dependent reverse cost. Existing five tests retained. Real G48/G12 nested 12/48-region patches compare natural stock and one hypothetical installed spine selected deterministically from the longest existing anchor route by tile count; each edge receives one whole work-turn monetary capital reference through existing detached ground provider. No treasury, construction, knowledge or state mutation. Same physical link inventory and query anchors, identical stock within each comparison. All sparse results must be real continuous paths and cannot undercut fine minimum cost. Unreachable cases must not fabricate paths. Both fallback modes must recover reachability; certified must also match every cost. Report two batches per mode with setup and thread allocations, exact/missed/overpriced counts, average/max excess over overpriced pairs, cache nodes/arcs, work counters, fallback and certification counts. Distinguish cumulative search counters and per-batch fallback counts. Existing fine oracle for natural terrain remains exercised by earlier test; matched wide fine reference for installed stock. No timing assertions.

The three-hop radius and illustrative spine are test choices. No approximation adopted, no permanent cache, no provincial market or aquatic routes, no production rules changed. If certified fallback overwhelms savings, use exact fine search for local/poorly connected markets and refine the sparse network/certification only where evidence warrants. Assess G96 and economic flow sensitivity before deployment. New head uncompiled locally and not yet validated. No merge.
