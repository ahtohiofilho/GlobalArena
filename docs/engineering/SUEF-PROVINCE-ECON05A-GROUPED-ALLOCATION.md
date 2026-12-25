# PROVINCE-ECON-05A — Provincial allocation pilot with actual physical delivery

Base #1844 / 1f0d125acc2b510c598d67ca41c6db08a41c58f0: all four workflows successful, focused 1/1 (51794097355). Other scopes explicitly skipped. G48/G12 300-worker baseline, freight divisor 10, fourth-turn detached matched natural/installed stock.

## Observed flow audit

| Goods micro | Natural | Installed |
|---|---:|---:|
| All |157817605|157817605|
| Same tile |13873605|13851560|
| Ground 1–3 links |130438924|128880076|
| Ground 4+ links |8468853|10049746|
| Mixed/other |5036223|5036223|
| Interprovincial |72047319|72185605|
| Interprovincial short ground avoiding selected corridor |60459860|58278214|
| International |1194703|1194703|

Natural ground 1–3 links account for 82.65% of all goods (90.62% of nonlocal goods). Sparse candidate matched all 3,874/3,875 accepted nonlocal ground-only seller/OD pairs, covering 138,907,777/138,929,822 goods micro, zero misses or excess costs on these retrospective pairs. This does not prove that omitted hypothetical routes could never matter in a fresh allocation, or that mixed routes are preserved. Candidate search alone was slower and allocated more than the direct ground reference (natural 19,958 vs 15,807 us, installed 16,192 vs 10,550 us; no setup/certification included). No reason to deploy that sparse routing representation now. Preserve existing exact mixed routing.

Grouping census: 298 physical supply lots -> 157 province/owner/occupation/commodity groups; 6000 demand rows -> 1300 province/owner/commodity groups; 6000 physical markets -> 1260 province/commodity groups; 4334/4335 sales -> 505 province/owner/commodity/occupation flow keys. These are retrospective key counts, not measured performance or permission to pool prices.

## Pilot

Run a real alternative allocation on the same frozen seller openings and same actual physical market rows. Add an explicitly opt-in internal diagnostic to the existing exact close and allocator. The default call passes null, leaving the existing planning branch and canonical publication unchanged. No caller in the game enables the diagnostic.

For each real supply lot, first construct native eligible physical buyers with their admitted exact mixed route and existing safe destination caps. Group terrestrial buyers by primary province and connected ground component of that province in the seller's admitted physical graph. Keep local source-tile and mixed/aquatic destinations singleton; compare additionally keeping short direct cross-province routes singleton. Never group solely on province identity. Do not reroute through a compulsory hub. First pass uses sum of demand, sum of previous goods, maximum member freight score as conservative planning proxy, and sum of representable residual capacities saturated at the lot quantity. Native marginal solver assigns the group quota. Second pass uses the same native solver on member buyers, actual route costs and previous quantities; singletons directly receive quota. All quotas use original commodity cargo quantum. Skip grouping for single group or no reduction. Group membership and max-cost proxy are experimental, not production balance.

Final physical deliveries, prices, owner attribution, gross/net/tax/toll and congestion/learning use existing native exact audits and bridge. No free internal delivery, no state mutation or fabricated stocks, no change to price law. This is **hierarchical allocation**, not yet a common provincial price or grouped supply, and retains full exact physical route search. The group proxy can change actual demand allocation; equality to reference is not assumed. Record quantity conservation, nonnegative net, financial reconciliation and deterministic repeated sales and history. Report delivery L1 difference, interprovincial/short parallel/international flows, gross/freight/net, buyer counts at both passes, allocations and close time for three repeats on both stock arms. Compare with existing detached fine reference (three repeats). Timing order is fixed, not a randomized controlled benchmark. Include a small test of nondivisible residual capacities and cargo quantum.

## Gate and scope

Only opt-in internal diagnostic path added to kernel files; default gameplay not enabled or changed. Because exact allocator/close call sites were touched, run focused baseline plus existing recomposed economic close and consecutive civilian regressions and cross-platform state hash. Godot and depth intentionally skipped: no viewer or routing-depth change. No merge. New head not compiled locally or yet validated. If two-level allocation is not cheaper, do not promote it; next examine genuine province-level markets with local settlement and explicit costs, or alternative exact screening, according to measured economics and complexity. G96, mature worldwide coverage, AI and military remain outside this run.
