# R238D.3 — Planetary mineral calibration

Read-only calibration of the R238D.2 projection. No change to the
119-focus matrix, areas, grades, sampling, economy or canonical world identity.

The dedicated Linux workflow tests 200 consecutive seeds starting at
20261012 on each signed fine resolution G12 and G18, paired by seed.
Four shards of 50 paired seeds yield 400 worlds and 4,800 mineral rows.
Default regression execution checks one seed per resolution.

Per-world and per-mineral CSV evidence records emerged/submerged tiles,
sea-ice and completely snow-covered land deposits, distinct accessible
foci, connected land components, area conservation, peak grade,
mean grade across mineralized terrestrial tiles, overlap multiplicity,
and projection duration. Mineralized area is additive across foci,
not a unique union. The aggregation rejects missing or duplicate
seed/mineral rows and verifies total area invariance across resolutions.

Access diagnostics use the actual two preview founder tile identities,
with shortest ground-edge hop distances to terrestrial deposits. Report
direct access (zero hops), proximity (within three hops), and any
ground-reachable deposit, including allowed firm sea ice traversal.
Founders on open water have no ground route and are reported separately
by surface. These are QA opening positions, not claims about eventual
political territory, player knowledge, maritime access or profitability.
Three hops is an exploratory reporting window, not a gameplay restriction.

No balance cutoff or minimum presence is enforced. Missing minerals
remain legitimate statistical outcomes. The report will inform a
calibration decision before any world/economic integration. Extreme
small meshes were covered by D.2's raw geological invariants, not this
signed 400-world availability sample. High-resolution scalability
and numerical grazing limitations remain as documented in D.2.

The PR is draft, conditional on the exact D.2 parent gate. No merge,
no promotion of an unvalidated baseline. CI results must be inspected
before interpreting the statistical sample.
