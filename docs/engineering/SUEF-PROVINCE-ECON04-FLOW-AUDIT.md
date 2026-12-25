# PROVINCE-ECON-04 — Commercial flow audit and provincial grouping census

Base #1843 / 6c3def32e78650ac7575afb2243005580ec0c833: all four workflows successful, focused 7/7 (run 51792265184); unrelated scopes explicitly skipped. G48/G12, 48-province patch, 2,304 ordered query pairs:

| Stock | Exact sparse | Missed reachable | Overpriced | Truly unreachable | Certified-mode fallback queries |
|---|---:|---:|---:|---:|---:|
| Natural | 116 | 1960 | 42 | 186 | 2224 |
| Installed spine, 38 edges | 434 | 1534 | 150 | 186 | 2234 |

The certified mode recovered all 2,118 reachable minimum costs in each stock. The 38-edge spine improved reachability of sparse paths, but the sparse-only graph still missed 72.43% of reachable pairs, and the conservative certification fell back for 96.96% of all pairs (including unreachable). Overpriced reachable pairs in the installed case averaged 4.57% excess, max 30.92%. The all-pairs matrix is a geometric stress case, not a distribution of actual commercial importance. Do not adopt this sparse-only graph or its current certification as production replacement. The fallback's work in this patch still settled 27,464 fine nodes per batch, equal to the matched direct fine variant, plus sparse work. Do not infer acceleration from different run timings.

## New gate: weight by actual commerce

Extend the validated ECON02 paired detached market: 20 owners, 300 workers, G48/G12 by default, freight divisor 10 (original divisor 1 and G96 remain explicit options), same actual demand and supply rows, same seller knowledge, identical starting empty congestion/learning history, natural stock versus hypothetical capital on three existing ground crossings. Reuse both accepted exact market results; no changes to sales, prices, financial reconciliation or runtime. The audit runs outside timed close. Report sale count, goods and differentiated cargo separately:
- same-tile, terrestrial nonlocal 1–3 links, terrestrial nonlocal 4+ links, mixed/other nonlocal;
- interprovincial, interprovincial short ground, short ground avoiding the selected corridor, all interprovincial avoiding corridor, international.

Categories in first group partition all sold goods and cargo; the second group overlaps intentionally. Ground-only shortest-route audit excludes mixed/aquatic routes, whose stateful cost is not generally additive. Use the existing frozen seller-specific graph, not omniscient planetary geometry. Register all known positive demand/supply endpoints; query only actual accepted ground-only nonlocal seller/origin/destination pairs. Compare exact ground-only reference, sparse candidate and certified fallback on matching quotes. Audit original accepted geometry, candidate physical witnesses, cost and reachability. Ground reference is no worse than accepted ground witness, and certified must match reference; no short accepted path can become unreachable in sparse candidate. Report distinct pairs and actual accepted goods/cargo weighted by exact/missed/overpriced classification, not just geometric pairs. Report allocation/search times for matched actual-pair batches, excluding graph preparation and certification; counters explicitly identify cumulative work including certification. This is retrospective demand-weighted evidence, NOT an allocator rerun or proof of unchanged economic equilibrium.

Also count possible provincial grouping keys for supply (province, owner, occupation, commodity), demand (province, owner, commodity), market (province, commodity) and deliveries (origin province, destination province, seller, buyer, occupation, commodity). Verify quantity conservation. Retain all original physical rows and accounting. These counts are potential consolidation, not permission to pool disconnected markets or give free internal freight. They are not adopted economic rules.

Next decision: prioritize actual economic consolidation and local exceptions over more exhaustive routing optimization if geometric sparsity is not justified by flow-weighted results. A later provincial market lab must preserve owner attribution, physical access and internal costs, then compare actual settlement and performance. No hard distance restriction, no changes to production laws, no maritime simplification, no merge. The new integrated audit has not been compiled or executed locally; validate focused CI before advancing.
