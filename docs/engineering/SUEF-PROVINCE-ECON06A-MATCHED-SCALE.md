# PROVINCE-ECON-06A — Matched scale and lot-order homologation

Base #1848 / 04a54cc3be970da250a37b5fd4bad82626185bfe: all four workflows successful; 4/4 focused tests (51798381197), Windows/Linux state hash passed (51798381291); Godot/depth explicitly skipped.

## Validated joint-source pilot

G48/G12, 300 workers, 20 owners, fourth-turn detached matched natural/installed openings, freight divisor 10. All 82 multisource batches succeeded, 222/298 physical lots jointly planned, zero fallback. First-stage solves 298 -> 158 (47.0% fewer); first-stage buyer entries 4382 fine -> 943 pooled -> 521 joint. Local second-stage calls remained 727 with 4153 buyer entries. All 157817605 goods micro conserved, nonnegative net, native accounting and resource history replay passed. No physical source lot or original route removed.

| Stock | Fine median ms | Pooled median ms | Joint median ms |
|---|---:|---:|---:|
| Natural |232.665|184.701|177.833|
| Installed |234.154|156.640|162.410|

Joint delivery L1 deviation from fine 4782660/4702534 goods micro, or 1.515%/1.490% of goods reassigned between real buyer/tile/commodity rows (half L1). Prior pooled-only deviation 0.830%/0.815%. Joint net change from fine -0.0109%/-0.0100% at aggregate level; per-owner consequences not yet isolated. Short parallel interprovincial goods 60630410/58384156, versus fine 60459860/58278214. No elimination of direct trade observed. Joint current-thread allocation still approximately 152.24/152.25 MB per close (cumulative, not RSS). Three fixed-order samples do not establish a consistent speedup over pooled-only. Canonical 300-worker full-turn median 607.446 ms, distinct from detached close times.

## New gate

Retain all existing G48 tests and audits. Add a dedicated G96/G12 focused fact, same seed, 20 owners and 300 initial workers; prepare actual geography and run four real canonical closes plus deterministic replay. Use the existing natural/three-edge hypothetical capital fixture to compare the same detached economic snapshot. The dedicated G96 fact omits the separate 20-worker contact scenario and earlier detailed G48 exploratory audits; it executes the matched gate instead, with no required minimum joint group count or foreign trade volume. Geography is regenerated, not an identical fine graph. The selected corridor is not a mature worldwide network. Default CI now executes both resolutions; the old environment-selected baseline remains available (selecting G96 there also repeats the dedicated scale experiment).

For each frozen stock arm compare four modes:
- Fine: unmodified physical allocator and physical prices.
- Pooled: connected common-price model, original physical lot order.
- Order-only: same pooled model with identical physical lot multiset ordered exactly by the joint model's first-occurrence source component/owner/occupation/commodity groups. Construct the reordered read model outside timed close. This control isolates the changed lot order, not a new production mode.
- Joint: pooled prices and joint-source quota planning with native physical splits and internal grouping cost included.

One untimed warm-up per mode, four timed rounds with cyclic rotation so each occupies each ordinal once, then a separately profiled replay. All timings exclude geography/capture, order-control input preparation, assertions, telemetry and profiling; include actual allocation, native audit, accounting and history derivation. Four sample median and range, current-thread allocation median, inclusive phase calls/time/allocation; nested phases overlap. Not randomized or statistically definitive, but better matched than the preceding fixed-order comparisons. Keep snapshots identical within each comparison and verify deterministic sale/accounting/history repeats, conservation, nonnegative net and independently reconstructed pooled prices. Report delivery L1 against both fine and order-only, per-owner net receipts and aggregate owner net L1, actual short parallel/international/interprovincial flows and monetary totals. No numerical performance threshold or automatic selection.

Fixed province policy: continue using the immutable generated primary grouping; neither current nor future experimental economics requires moving borders between turns. A possible geography-adapted initial partition is a separate design decision, not implemented. Distinguish dynamic connected price pools and logistics from province identity.

## Limits

No new kernel changes in this PR. G96 is first measured scale gate, not a complete mature world benchmark: limited discovery, fixed 300-worker census, no native international infrastructure network or long-term provincial trajectory. Joint mode remains detached; no gameplay activation, balance change, final architectural adoption or merge. Next review actual G96 results and order-only divergence, then choose whether more meaningful mature/longitudinal evidence or a targeted exact optimization has higher ROI. New head not locally compiled or executed. Focused CI only; unrelated expensive gates explicitly skipped because production code unchanged.
