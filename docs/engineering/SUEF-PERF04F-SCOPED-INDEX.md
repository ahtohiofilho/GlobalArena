# PERF-04F — scoped relief initialization

Base #1929: four workflows green. At wide zoom, vegetation submissions in profile D fell from 6826 to 1902 (-72.1%) and in reported profile A from 1748 to 847 (-51.5%); zoom restores full counts without terrain rebuild. Actual local frame rate and aesthetic acceptance remain unmeasured.

## Decision
Before general dry-terrain topology changes, target initial tactical entry and avoid redundant whole-world indexing. The earlier local baseline measured ReliefScope at about 1.95 s and 393.79 MB of cumulative managed allocations; this is a historical baseline, not a current measurement. The scoped bank index is a presentation input index, shared by review and disclosed player rendering; no authority or geographic computation changes.

## Implementation
Build bank lookup and two-bank edge staging in a single pass over disclosed tile rows. Materialize edge arrays in encounter order and incident cell arrays sorted by cell ID. Construct wall splits in the same order, using the same orientation and BuildStrip algorithm. Only collect junction heights at endpoints of genuinely split edges, retaining every disclosed bank's endpoint height there (including unsplit banks). Keep existing validation for duplicate banks, invalid edge cardinality and incompatible endpoints. No new geometry, world data or simulation rule. Replaces the lazy second incident grouping with an eager compact index; costs may move into initialization, and the temporary pair dictionary also costs memory. No claim of measured gain yet.

## Qualification
Compare against the former grouping and wall algorithm in both existing full G96 review worlds: bank identity, edge order and contents, sorted incident cells, wall order and exact triangle sequence. Report actual constructor allocations and reference allocation sample (reference includes materialized incident lookup; warm JIT/GC differences possible). Existing geometry, picking, zoom, vegetation, river and state hash gates remain. Run dedicated fault-wall and physical-relief xUnit suites in addition to the existing focused cases. No additional world startup, but the parity witness creates the former reference index in CI only. Full regression later; no merge.
