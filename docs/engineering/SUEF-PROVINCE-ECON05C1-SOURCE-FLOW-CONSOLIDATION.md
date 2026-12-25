# PROVINCE-ECON-05C1 — Source compatibility and lossless flow consolidation

Base #1846 / baffdd7119e2df1593a45edfbf1f205869428d31: four successful workflows, focused 4/4 (51795963865), state hash Linux and Windows passed (51795963822); Godot and depth explicitly skipped.

## Observed common-price pilot

G48/G12, 300 workers, 20 owners, permissive freight divisor 10, detached matched openings. Each arm conserved 157,817,605 goods micro, all audited money, and deterministic repeated physical history. Common-price pools: 6,000 physical markets -> 1,320 connected/visibility-compatible commodity pools, 239 served. First-pass buyer entries 4,382 -> 943; second pass still processed 4,151 entries in 727 calls. Physical lots unchanged at 298.

| Stock | Fine median ms | Common-price median ms | Delivery L1 micro | Short parallel interprovincial goods micro |
|---|---:|---:|---:|---:|
| Natural |170.400|152.830|2620462|60923935|
| Installed |301.167|206.727|2573880|58710572|

Half the L1 deviation divided by total delivered goods represents approximately 0.83%/0.82% redistributed between real buyer/tile/commodity rows. Natural reference short parallel 60,459,860 and installed reference 58,278,214; both still substantial. Natural gross +0.022%, net +0.010%; installed gross +0.021%, net +0.011%. No inference of unchanged civilization-level welfare or long-run balance. The three repeat samples are noisy; same-run comparisons are descriptive, not robust speedup claims. Full canonical 300-worker median close 541.764 ms, separate from detached timings.

## Region identity versus market topology

Current laboratory keeps the generated G12 strategic region geography fixed (1,442 Goldberg cells: predominantly hexagons, twelve pentagons). Physical G48 default / G96 explicit experiment is separate. A diagnostic primary region is assigned by the first board incidence in ascending strategic ID, so shared boundary tiles have a deterministic grouping key; this does not rewrite their physical identity or incidence. No border reshaping is implemented. Political ownership, physical adjacency, seller knowledge, admitted paths, and price-pool membership are distinct layers.

The experimental price pool is recomputed per frozen opening from same-province ground connectivity and identical seller visibility with jointly admitted links. An opening fixes pool membership throughout allocation. New knowledge or changed admitted links can split/merge components between openings; consequently pooled prices may change discretely, even without a physical route change. Cost changes alone do not change these component keys. Neither the province grouping nor a price-pool merge/split grants/denies physical passage; actual route access is still supplied by the native physical graph. No interprovincial boundary tariff added. No current gameplay uses these pooled prices.

If a future initial cost-based regional partition is desired, evaluate it separately against the fixed geometric partition, with stable identities and connectivity. Do not silently make territorial geography change with each turn or each road. Dynamic market catchments and long-haul corridors need not redraw province borders. Price-transition safeguards, alternative regional boundaries and lifecycle of persistent market IDs are open design decisions, not approvals or implemented policies.

## New gate

Before merging actual physical source lots, measure compatibility against complete exact seller-specific routes to all real demand locations for each produced commodity (including unsold destinations). Count grouping by connected price component, owner, occupation, item, then refine by identical reachable destination pool sets. Compare per-pool maximum raw exact route cost among each source's reachable destinations; record equal versus differing proxy groups, maximum spread, real output represented and possible source-to-pool quote count reduction. Equal reachability is only a necessary compatibility screen, not sufficient to guarantee common residual capacity, shared quotas, last-mile feasibility or identical scores. No source relocated to a fictitious anchor. This audit reuses the native exact route search outside the timed economic close. Do not claim fewer actual searches or merged lots.

Construct a lossless compact projection of the actual pooled-price sales by source/destination component, seller, buyer, occupation, commodity and physical route category (same tile, 1–3 terrestrial links, 4+ terrestrial links, mixed). Preserve goods, differentiated cargo, gross, freight, toll, tax and net totals and ownership attribution. Check short cross-province volume independently from the physical sale rows. Keep the original physical routes and sale witnesses; consolidated rows do not replace physical load accounting or authoritative settlement. This is a concrete consolidated read ledger, not a second market solver or canonical storage change.

Run once on each stock arm outside timed measurement, preserving earlier repeated close tests. Report actual grouping/quote/ledger sizes and diagnostic cost. Next step: use measured compatibility to decide whether joint source-group planning offers sufficient ROI; require a feasible physical quota decomposition and shared destination caps before adopting it. No new production code, changes to region borders, gameplay flags, naval rules, save schema, or merge. G96 and mature world coverage not measured. New head not locally compiled or validated.
