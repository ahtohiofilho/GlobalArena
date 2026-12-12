# LAB-11F/G — measured allocation hotspot and exact threshold specialization

Baseline #1165 873732cdba660fe7e6a036e56f6bcd8b6119e11a. Local repeat #1167 / b909962cdfefbac1843c35e99060a8c9f4f8d058, CI 7/7 focused tests (job 150605076375). Windows 10.0.26300, .NET 10.0.13, 12 logical CPUs, G48 seed 20261013, seven owners, 224 stationary workers, eight commodities, five turns; detailed profiling enabled only in repeat. User supplied five complete accepted turn rows, no reported error or explicit runner summary.

| Turn | Baseline ms | Repeat ms | Baseline bytes | Repeat bytes |
|---:|---:|---:|---:|---:|
|1 (warmup)|1334.718|923.872|605066664|583417456|
|2|822.780|953.057|616216232|597943400|
|3|681.870|665.742|608022016|591334304|
|4|683.403|877.119|606301616|589896304|
|5|1117.118|631.366|597369104|582748240|

All five hashes format 55 equal baseline, sales/remote sales/hops/history/production equal per turn. Median (2–5) time 753.0915 -> 771.4305 ms (+2.44%); allocations 607161816 -> 590615304 B (-2.73%); process peak 1513648128 -> 1338048512 B (-11.60%). No wall-time speedup established; detail overhead and runtime variability, peak includes world/setup and earlier fixtures.

Detailed median bytes (both proposal and verification): distribution 179174152 (30.34% of summed turn allocations); route search 108252200 (18.36%); market audit 33631364 (5.71%); history audit 32371992 (5.50%); accounting 12856576 (2.18%). Nested aggregate scopes excluded from sum. Distribution and search are the next evidence-based priorities.

## LAB-11G
Invariant numerator, capacity, cost and previous quantity prepared per buyer per lot. Fixed-width branch only when numerator fits UInt128 and lambda/cost both fit signed Int64. Positive sum of signed Int64 operands fits UInt64, square fits UInt128; exact division, truncation and cap are unchanged. All other inputs use BigInteger. Accumulate threshold totals in UInt128 (int-count times UInt64 max is bounded below 2^95), convert exactly to BigInteger. Original bisection, incumbent behavior, final proportional ties and conservation unchanged. No float, no approximate thresholds, no cap or gameplay change. Retain original threshold expression as internal differential reference. 72 deterministic cases with and without incumbents, common and wide inputs, varied quanta, prior goods and caps; no generated world for new arithmetic test. Shared distributor and global coordinator, progressive market route and existing SUEF/shadow integration selected due to common arithmetic impact. No new extended profile in CI. No local compile or merge. Rebenchmark after acceptance; no speedup claimed yet.
