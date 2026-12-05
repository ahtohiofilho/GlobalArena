# R243V — Integrated visual QA for B.2 thermal hydrology

Certified #941 3feaa260: 10/10 workflows, 340/340 focused selected tests (job 145610806037; changed-file selection differs from R243T). R243U fixture 526 rivers, 176 candidates, 3418 nodes, 10202 mixed links, 41 river-sea links, 153 asymmetric links, state preserved. No assertion of 41 distinct mouths.

Opt-in diagnostic uses the exact R243S and R243U signed graph; validates candidate ordinals against the aquatic topology. Three modes and OFF, same world:
1. Navigation: cyan navigable candidates, blue other rivers, amber potential whole tiles (not lakes).
2. R243Q baseline: all rivers in the previous uniform blue, same positions and visual width.
3. Connections: same classified rivers, thin green independent river-bank access lines and white downstream-to-open-water mouth links. Potential access is not constructed capital or authorized boarding. No full sea network drawn to avoid clutter.
4. OFF: existing diagnostic toggle.

Width is unchanged from the accepted R243Q comparison (uniform, not flow proportional in the actual source). Colors separate navigability from width. No geometry influences simulation; only presentation ribbons use vertices and centers. B.2 potential tiles derived from the thermal graph; geometry remains unchanged. Log reports counts, no hard-coded viewer counts. No economics, tariffs, congestion, virginity, icebreaking or authoritative routing changes. Existing modes and launcher default untouched. Launch in existing QA worktree with GA-Next-R243L-Abrir-Visual.ps1 -IntegratedSpillNavigation after successful CI. Manual acceptance: one session, compare modes 1/2 and check mode 3 independent access/mouths, zoom/poles/visibility as applicable, then OFF. Do not repeat R243Q calibration. No local rendering performed, no new workflow, no merge.
