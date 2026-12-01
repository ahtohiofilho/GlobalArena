# R238D.4A — Worldgen ownership of planetary minerals

Baseline #809 and #810 exact heads are green. R238D.3 aggregate run
46550432203 job 142312814575: G12 188/200 all twelve, 12/200 missing one;
G18 191/200 all twelve, 9/200 missing one; zero worlds with more than one
missing. Paired area conservation passed. Gold missing 6/200 and 2/200,
uranium 5/200 and 7/200, lithium 1/200 and 0/200 respectively. All other
minerals present in every audited world. Mean terrestrial tiles (G12/G18):
gold 6.14/9.62, uranium 5.79/8.77, iron 75.90/143.09, coal 83.08/163.90.
Retain the 119-focus calibration unchanged. This is a technical
recommendation, not a guarantee about all seeds or access by civilizations.

Move V2 field, projection and shared mineral IDs from Simulation to World.
Historical V1 calculation is unchanged and uses the shared enum.
FoundationFineFirstPhysicalGeography owns immutable seed-derived foci
and one signed-surface projection, cached lazily and thread-safely.
The canonical path reuses the fine topology and spherical geometry
already generated with the physical fields; it does not generate another
world. Retaining these geometry objects until projection is requested is
a memory tradeoff. The separate public Build path remains an independent
regeneration witness. Canonical and independent projections must match
all contributions and signed digests. The 400-world calibration now uses
the actual Worldgen-owned projection. CI path filters follow the move
and R213 now explicitly triggers on World changes.

This is ownership integration, not yet canonical identity activation:
existing world signatures, runtime binding, saves, production, prices,
mineral UI and historical economy hashes remain unchanged.
Next R238D.4B: version and bind the mineral field/projection digest to
fine-first identity with explicit backwards compatibility and replay
tests. Marine geology is stored in the immutable generated projection,
not exposed as currently extractable. No save persistence claim yet.
CI pending. Draft only; no merge.
