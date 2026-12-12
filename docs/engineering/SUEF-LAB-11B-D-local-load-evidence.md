# LAB-11B/C/D — local operational load evidence and accounting optimization

Approved baseline #1165 / 873732cdba660fe7e6a036e56f6bcd8b6119e11a, four green workflows, focused job 150600788202 (2/2). Operator local Windows 10.0.26300, .NET 10.0.13, 12 logical CPUs, Release, seed 20261013, G48 / 23,042 physical tiles, 7 owners, 8 commodities, fixed population, stationary, no orders. Exact detached worktree SHA above. Both commands completed and printed five accepted turn rows; supplied extracts contain no failures, but do not print explicit runner summary. First row warmup; statistics over turns 2–5 only.

| Workers | Turn | Total ms | Proposal ms | Verify ms | Publish ms | Allocated B | Known tiles (union) | Demand rows | Sales | Route hops |
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|56|1|406.146|108.508|203.121|94.217|67268328|120|448|575|1665|
|56|2|345.150|193.909|131.832|19.393|71401208|120|448|572|1518|
|56|3|304.111|116.382|166.493|21.219|71348488|120|448|573|1488|
|56|4|246.028|87.204|145.097|13.714|71535856|120|448|574|1577|
|56|5|176.661|85.909|82.360|8.379|71512744|120|448|573|1566|
|224|1|1334.718|576.990|412.847|344.682|605066664|337|1792|8096|45595|
|224|2|822.780|316.185|429.770|76.812|616216232|337|1792|7714|38218|
|224|3|681.870|316.173|341.421|24.265|608022016|337|1792|7261|34797|
|224|4|683.403|298.696|323.735|60.962|606301616|337|1792|6888|34698|
|224|5|1117.118|349.135|740.125|27.848|597369104|337|1792|6521|31042|

Median total 275.0695 -> 753.0915 ms (2.738x); allocated 71,456,976 -> 607,161,816 B (8.497x); sales 573 -> 7074.5 (12.346x); route hops 1542 -> 34747.5 (22.534x). 224-worker aggregated turn 2–5 proposal 38.73%, verification 55.52%, publication/other 5.75%. Peak process working set 1,031,536,640 -> 1,513,648,128 B, includes earlier world generation and fixtures. No causal claim about GC from these timings. Sold per turn 62,995,144 and 253,334,953 micro goods respectively. Last hashes format 55:
- 56: D973831C12FFA25024545F15D4397B953EE11661B6AE396A20784539B66745AF
- 224: 4E25711A64DF4B1D55DAD26FC6DED356A988100AA41E1606EF1C0548637A69BB

No head-to-head claim vs legacy or extrapolation to full-game performance. No mandatory 896-worker run yet: prioritize avoidable work and retain baseline for a matched later retest. Exact verification remains intact.

## LAB-11D
Actual shared allocator performs final integer sqrt per allocated sale even though final shared demand and delivered quantity are fixed, and scans buyer totals per physical market. Cache exact price lazily per served market, index checked independently attributed buyer totals once. Preserve sale sequence, price formula, integer rounding, audit and monetary reconciliation, empty-market handling and all canonical/replay rules. No change to allocation, freight, game policy or verification. This is a proven redundant operation, not measured attribution of overall bottleneck; expected gain unknown pending comparable benchmark. Existing integrated H17 close asserts individual prices and gross using direct expression and verifies replay; direct legacy shadow-market consumer selected too. No additional world or turn in CI, no extended local run. No local compile or merge.
