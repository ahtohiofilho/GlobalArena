# R240N.5.4 — Freight sensitivity of progressive scarcity

Base #889 HEAD 0229d78: all 12 retrieved workflows successful. Dedicated job 144241489017, run 47103048383. All 19 matched closes passed, with six workers, no zero H and no actual output quantization.

| Close | Control food micro | Stress food micro | Stress H sum micro (six workers) | Stress food imports micro |
| --- | ---: | ---: | ---: | ---: |
| 1 | 11411988 | 11411988 | 8274768 | 5681357 |
| 2 | 15737727 | 10491820 | 7934154 | 5224208 |
| 3 | 18481110 | 5029983 | 5493618 | 2507787 |
| 4 | 20027127 | 1817562 | 3302325 | 907889 |
| 5 | 20847917 | 1094004 | 2562033 | 546585 |
| 6 | 21270813 | 848664 | 2256540 | 424047 |
| 7 | 21485451 | 4291995 | 5074635 | 2140313 |
| 8 | 21593575 | 9651618 | 7609835 | 4806656 |
| 9 | 21647834 | 14473159 | 9318729 | 7201417 |
| 10 | 21675011 | 17723109 | 10312048 | 8813914 |

In the low-cost transport fixture, food output at close 6 was 3.99% of control; close 10 reached 81.77% of control. No recipient agriculture in closes 4–6, but positive food imports sustained all six workers. These are conditional results for the chosen geography, freight, population and orders.

## Next gate

Keep the certified R240N.5.3 case intact and share its actual phase/replay assertions with three new freight experiments. Re-seed natural transport at genesis using the same signed geography, identical chosen sites, production/demand rules, reference cargo capacities, slope term, monetary construction coefficients and ordered labor allocation path. Each profile forks from its own common first close, comparing six-farmer control versus stress (4/2/1/1/1/6/6/6/6 farmers).

| Factor | Land base cost | Coast base cost | Sea base cost |
| --- | ---: | ---: | ---: |
| 1 | 250000 | 500000 | 25000 |
| 10 | 2500000 | 5000000 | 250000 |
| 100 | 25000000 | 50000000 | 2500000 |

Micro-money per whole cargo unit; land slope adds to the base. These are explicit test fixture seeds, not newly adopted runtime balancing values, and the factors scale the base bands, not the slope or all effective freight quotes. No midgame transport mutation, route blockade, forced allocation, or artificial rescue. Use actual imports, attributed nutrition, output and replay. Dedicated CI verifies 57 closes and 114 regional rows. No required recovery percentage, monotonic freight response or zero-H outcome. Report observed results per profile.

Fixed population and manual orders isolate the trade channel. This is not a spontaneous AI crisis, a comprehensive freight calibration, or a proof across seeds. It may expose persistent regional zero H if transport becomes prohibitive; newborn bootstrap and regional rescue by new infrastructure remain distinct tests. No runtime policy changes, local compilation or merge. CI pending.
