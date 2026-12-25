# PROVINCE-ECON-02 — Population scale and first commissioned corridor

Base #1839 / a66983e8f32940c674c0a79c4fde220f33efabee: four successful workflows, focused 1/1 (run 51786982490). Other scopes explicitly skipped. Actual G48/G12 20-owner/20-worker measured opening 727750 us, second close 51089 us, thread allocations 70603424 and 8447632 bytes respectively, preparation 13156 ms. Only 140 known tiles, 20 lots, 400 demand rows, 20 sales, no remote/cross-region goods in either close. Second-close repeat hash equal; diagnostic 20 searches, 20 ground nodes expanded, zero arcs/water. Inclusive profiled market allocation 3880 us, route search 700 us. This is a single subsequent-turn sample, not a mature market, not a whole-game time budget, and not evidence of scaling to 300.

## Increment

The existing baseline now runs all three G48/G12 stationary censuses (20, 100, 300 workers) in focused CI, with four consecutive actual closes per census and separate final-close repeat/diagnostics. The preparation and census are shared. The explicit environment opt-in still permits G96 with the same G12 region count. No artificial full-world knowledge. The first sample is excluded from the three subsequent close median; actual histories evolve between samples.

After the 300-worker baseline, select a real simple three-edge ground corridor with four occupied tiles belonging to one owner, verified known construction sites and positive natural financeability. Rank candidates by observed prior cargo summed across corridor edges, then number of primary region crossings; stable iteration order resolves remaining ties. If no candidate exists the fixture fails rather than fabricate one. This is a deterministic diagnostic selection using existing history, not a new AI planner. Fund up to half a whole work-turn per edge using earned cash and a total budget bounded by the owner's opening treasury. Reserve projects in one accepted close and commission them in the next using three distinct incident workers. Compare with two unmodified closes from the exact same opening. Verify activation, debit and construction replay; measure three further consecutive closes per branch in alternating execution order, not including build/funding turns. Same laws, no new pricing or congestion policy. Inspect actual active capital and observed physical cargo, remote goods, cross-region goods, sales using a corridor edge (goods counted once per sale), cross-region sales avoiding the corridor, freight and close duration/allocation. Sum of cargo across edges is edge traffic, not distinct goods. No assumption that a constructed asset necessarily attracts traffic. Do not claim parallel routes exist unless telemetry shows it. Cross-region sales avoiding this small corridor may use other natural paths; not all are short paths.

The built branch pays money and uses worker time, so its later nutrition, maintenance, demand and history can differ. This is a controlled scenario comparison, not isolated routing speedup. Do not interpret a positive load as proof that the infrastructure was necessary or optimal. Still not a mature long-distance network, does not include AI, military, fully explored map or viewer, and does not yet test candidate hierarchical routing. The next lab needs long-range corridors and direct local exceptions, then comparisons on matched frozen openings. No timing assertions, production modifications or save changes. G96 remains explicit local opt-in. Same command as ECON01; default now exercises G48 full scale without flags.

## Validation status

Base results observed; new head not yet executed or locally compiled. Focused CI is the only actual requested regression scope; no merge.

## Correction after failed check (run 51787723463)

All three population workloads completed before the corridor fixture failed at line 139 with a signed BigInteger to ulong conversion overflow: a civilization's cash balance can be negative after economic settlement. Skip owners with nonpositive cash before converting the bounded affordable budget. Do not clamp the authoritative balance or change the financial model.

Observed original-cost G48 baseline (three post-opening samples each, same seed, no installed infrastructure):
| Workers | Median close us | Last close sales | Remote goods micro | Interprovincial goods micro | Last close thread allocations bytes | Last close search arcs |
|---:|---:|---:|---:|---:|---:|---:|
|20|23175|20|0|0|8445152|0|
|100|123497|476|42012924|15667333|50722512|3448|
|300|467908|3136|116282612|49489321|227539848|42447|

All three final-close repeats matched their hashes and production was conserved. The test as a whole failed; corridor measurements are absent. Interprovincial trade is not necessarily international trade. The 300-worker result uses only 665 distinct revealed tiles, not a mature worldwide logistics network.

## Permissive commercial stress profile

Operator requests low freight to stimulate international trade early in laboratory scenarios. Default test-only freight divisor is 10 (set GA_SUEF_PROVINCE_FREIGHT_DIVISOR=1 to reproduce original reference; supported values 1 and 10). Divide all natural monetary land/relief/climate/drainage/transfer/wet-soil coefficients and base sea/river rate by the divisor before constructing providers. Preserve relative monetary coefficients up to existing integer rounding; monetary freight is not exactly a tenth of every realized price after congestion, capital, integer and route effects. Keep capacity, congestion sensitivities, maritime eligibility, construction cost and work-money rate, production, demand, taxes and terrain unchanged. Normalized ground effort derives from ratios of monetary coefficients; rounding may differ slightly, but this fixture has no movement. No gameplay defaults changed.

Retain the original dispersed census and all 20/100/300 workloads. Also add an independent 20-worker/20-owner opening at ten pairs of adjacent productive tiles drawn from the same geography and census. Verify mutual one-ring knowledge, prefer different production items, use actual quotes and actual settlement for two consecutive turns. This intentionally creates foreign trade opportunities without prescribing flows or granting full-world discovery. Log actual foreign sales and goods. No minimum trade-volume assertion: the market decides whether a reachable trade is viable. In the population and corridor runs, report international goods separately from cross-region goods. No forced movement, extra cash or synthetic demand. The separate contact scenario is not directly comparable with the dispersed opening. A 10x reduction alone cannot connect geographically isolated founders; do not change the visibility law.

New head requires focused CI. Preserve old workflow result as a failed test, not a completed validation.

## Revised gate after run 51788463597

The signed cash guard worked. All population workloads and the international-contact fixture completed; the final corridor selection failed with "No financeable occupied three-edge corridor in the controlled census." The test imposed a combination of early solvency, four same-owner occupied sites, and three linked financeable crossings. This is a fixture admission failure, not evidence that the economic allocator or construction kernel is broken.

Observed permissive freight (divisor 10), G48/G12:
| Workers | Median close us | Last close sales | Remote goods micro | Interprovincial goods micro | International goods micro | Thread allocations bytes | Search arcs |
|---:|---:|---:|---:|---:|---:|---:|---:|
|20|25563|20|0|0|0|8445368|0|
|100|107747|500|48556977|18547980|0|50939920|3609|
|300|559091|4327|143700823|71555877|1191651|244237696|46068|

300 workers had 2277089 international goods micro in turn one. The separate 20-worker contact opening yielded 20 international sales in each of the first two turns, with 10231653/21240176 and 8454237/17482320 goods micro traded internationally, respectively. All population replay hashes matched and production was conserved. Whole test failed only at the corridor selection. The recorded 300-worker close median increased from 467908 to 559091 us between different CI runs; this is indicative only, not a controlled timing experiment. The actual fourth-turn route search phase in the separately profiled repeat was 97986 us inclusive, allocation 238634 us inclusive. Do not add nested phase durations.

### Superseding corridor protocol

Replace the early earned-cash construction fixture described above with a detached paired mature-stock comparison. Do not relax treasury or construction eligibility rules. Use the existing CaptureKnownRights diagnostic path, actual seller-known terrestrial geography and genuine prior closed work, and the exact same 300-worker market input snapshot in both arms. Choose a simple three-edge path from financeable known ground crossings (not necessarily occupied), ranked by prior observed edge cargo, then provincial boundary crossings, with stable tie breaks. Capital is explicitly hypothetical surviving stock of one existing whole work-turn money reference on each of the three edges, with one selected owner. No cash, construction completion, new visibility, or state is injected into the canonical game. No new toll agreement. Keep all natural routes and the existing access rules.

Freeze both arms once with identical empty opening congestion/learning memory. Reuse actual market inputs and exact allocator, financial reconciliation and shared resource-load calculation; repeat each arm three times on the same frozen opening, alternate order, report allocation/close time excluding preparation/freeze and not compare directly with full publication times. Verify same supply conservation, deterministic repeated sale identities/volumes and freight/net totals, three distinct physical capital profiles, and untouched canonical hash/empty construction ledger. Log actual corridor traffic and other interprovincial flows; do not assert that capital necessarily attracts traffic. No claim that construction occurred or that this is a whole mature global economy. Existing native construction tests cover actual funding/work/commissioning separately. This narrower experiment is more suitable for later A/B graph comparisons. All production laws unchanged, permissive profile retained. New head requires CI; no merge.

## Correction after run 51789090609

Population and international-contact workloads again completed, with matching deterministic contact volumes (10,231,653 and 8,454,237 goods micro in turns one and two). G48 permissive median times were 32,822 / 160,554 / 677,589 us for 20/100/300 workers. The prior run measured 25,563 / 107,747 / 559,091 us; variation between shared CI runners is not a regression measurement.

The new detached corridor failed before either market measurement at RequireCyclePolicy: CaptureKnownRights constructs ordinary scopes, while ExperimentalShorelineMarket is true. The canonical recomposed close explicitly calls ForShorelineShadow before CloseExactCivilian. Apply that same verified transformation to both laboratory arms before policy validation and FreezeExact. Do not disable the shoreline policy or weaken validation. Add a matched-profile assertion: both arms retain identical physical resource IDs and all noncorridor profiles, and exactly the three selected ground edges acquire the stated capital with no increase in free unit cost and unchanged natural reference cargo/construction references. Verify capital before allocation as well as in the resulting history. No production source changes. This fixes the identified mismatch; new CI has not yet established the complete paired result. Do not start the hierarchy gate on a failed baseline.
