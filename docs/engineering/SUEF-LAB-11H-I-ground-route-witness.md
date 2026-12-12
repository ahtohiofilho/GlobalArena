# LAB-11H/I — measured marginal speedup and compact ground witnesses

Operator run at #1168 / 98bf9bce97311de5201d01eaf19f5fc005736b74, 31/31 focused tests in job 150613993497, exact detached Release worktree, Windows 10.0.26300, .NET 10.0.13, 12 logical CPUs, G48 seed 20261013, seven owners, 224 stationary workers, eight commodities, detailed instrumentation enabled. Five accepted rows, no reported failure (explicit runner summary not included).

| Turn | Total ms | Total allocated B | Distribution us | Distribution B | Search B |
|---:|---:|---:|---:|---:|---:|
|1 warmup|601.075|410351248|33275|6575656|95940688|
|2|1089.165|425657888|34877|6559840|108095584|
|3|449.499|418641424|32453|6567536|108061136|
|4|739.595|417062888|33060|6560768|109080432|
|5|407.262|410348328|34238|6558768|108409056|

5/5 format-55 hashes, sold goods, demand, sales, route hops and history counts identical to LAB11C/F. Medians excluding turn 1: total 594.547 ms vs LAB11F 771.4305 (-22.93%); allocations 417852156 B vs 590615304 (-29.25%), vs original LAB11C 607161816 (-31.18%). Distribution 33649 us vs 180219.5 (-81.33%), 6560304 B vs 179174152 (-96.34%). Search 108252320 B median, ~25.94% of aggregate turn allocation. Process peak 1339998208 B, essentially unchanged from F; process peak includes earlier fixtures/worldgen. Single-run timings variable, especially publication turns 2 and 4; not a stable speed guarantee. No global scaling, G96 or active gameplay performance conclusion.

## LAB-11I — compact witness materialization
Native direct autonomy solver builds a parent-chain list and a second step list per destination, allocating identical directed ground step records repeatedly. For a purely terrestrial winning path (including zero-step local delivery), count ground parents, fill one exact array in reverse parent order using immutable directed ground witness records prepared per arc on the current frozen seller graph. Preserve checked monetary reconciliation, read-only per-route collection, original frontier, dominance, label counts, route tie/order and all independent audits. Any aquatic/coastal service retains original witness construction. No route cache across sellers, turns or independent verification. Extra per-arc ground witness allocation at preparation trades off against repeated path records; actual net benefit unknown until measured. Reference method shares frontier and original materialization; existing maritime batch oracle adds exact sequence, cost and search-counter comparisons, including local and mixed endpoints; SUEF integrated replay and shadow-market direct consumer also selected. No new world or extended benchmark in CI. No local compile or merge. After green, decide whether another matched profile is warranted; avoid endless isolated optimizations, prioritize operational SUEF host/viewer and persistence.
