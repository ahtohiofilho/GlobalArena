# Focused G96 renderer iteration gate

The full `suef-worldgen-review` Godot scope currently launches five complete worlds serially: seed 1618033 profiles A/B/C/D, followed by seed 555555555 profile A (24 founders). Each starts the real G96/G12 scene and exercises the accumulated rendering contracts. The other visible workflow steps for electrical construction, civilian turns, founders and fault review are conditional on different scopes; their presence in the Actions UI does not imply execution.

## New explicit scope

`GA-CI-Godot: suef-perf-review` runs the same existing assertions on two worlds:
- seed 1618033, profile D (compact relief, 300% independent fault amplitude): retained high-fault stress witness;
- seed 555555555, profile A, 24 civilizations: retained reported-world benchmark and complete frame-paced F10 replay.

The three omitted profile launches are deferred, not deleted. The full `suef-worldgen-review` scope still runs A/B/C/D plus the reported world. The new scope uses the existing exact-head reviewed CI plan and selector self-test; no inferred impact or silent skip. Keep the full scope for world generation, height/climate changes, physical geometry, shader/normal or seam changes affecting the different relief profiles, and integrated release qualification. Use focused scope for incremental performance, cache bookkeeping, telemetry and equivalent presentation work only when the two witnesses cover the affected contract. Add other relevant scopes explicitly if changing their behavior.

All existing checks for the retained worlds remain: compilation, coverage, picking, zoom/pan, cache bounds and revisits, actual mesh resource reuse, normal audit, geometry parity, matched replay, screen projection, F10 restoration, shader errors and accepted-state checks. The independent selected xUnit and cross-platform state-hash plans remain unchanged in this PR. No runtime code, quality, worldgen or gameplay modification. Five to two world launches is a 60% reduction in launch count, not a measured 60% reduction in CI time; the reported-seed replay is relatively expensive. The full matrix must be rerun at the next relevant milestone. No merge.
