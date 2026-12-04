# R243B — Fine-first terminal catchments

Certified base #919 HEAD 042adb0: 30/30 returned workflows, 60 consolidated tests; real fixture 3242 nodes, 1120 downhill transfers, 2108 marine terminals, 14 inland sinks, total runoff proxy 592482044 equal to terminal flow. Source: run 47302254320, job 144936447433.

R243B derives a partition of geological land from the existing strictly descending drainage graph. Each land tile is assigned to its ultimate terminal, which is its stable fine-tile basin identity. All land is included, even zero local runoff. Marine cells are not basin members; only marine outlets receiving drainage from at least one land tile identify a catchment. Several land branches terminating at the same marine cell belong to the same analytical catchment; distinct marine terminals are not merged. Inland depressions are terminal catchments, not yet lakes. These are analytical catchments, not a final hydrographic basin delineation at river mouths.

Resolve paths iteratively with memoized terminals, without recursive stack growth or new flow calculations; canonical basin order by terminal ID. Retain signed source geography identity and report land tile count and summed raw runoff proxy per basin. Tile count is not physical surface area; runoff is not physical discharge. No modification to terrain, climate, strategic geography, prior hashes, economic rules, AI or UI.

One additional real-fixture contract in the existing consolidated workflow verifies every land membership against independent downstream traversal, marine exclusion, unique basin partition, per-terminal and total conservation, deterministic order and replay-independent unchanged world state. No new workflow or test matrix. No local compilation or merge; CI pending.

Next R243C: develop connected vertex/edge drainage representation separately, honoring the user constraint of rivers on shared polygon boundaries; the current center-to-center adjacency is analytical only. No claim that a basin already has a canonical river or lake. Threshold, boundary-routing choice, lakes, physical area weighting and economic integration remain open. #906 and #913 preserved; AI expansion deferred.
