# WORLDGEN-18SIMPLE — Return to the sufficient physical abstraction

## Decision and evidence

The original research stack remains intact through #1797 (4785a90, four green workflows, 73 tests). Resume from #1791 / WORLDGEN-18M (d66ba70), the last gate before separate navigation-domain partitioning. This is a nondestructive alternative branch, not a revert or a merge.

The 18E–18M core solves a real physical discrepancy with the existing piecewise-linear triangular fan, a single stationary conserved basin balance, the same dry productive area, and a single physical shoreline clip. Four matched worlds showed geometric area at the old stage 55–89% larger than the prior nominal proxy. The connected wetland expansion added only 0.7–2.5% of geometric area and changed no further solved stages in those arms; retain its already-tested general connectivity rule, with no new cutoff. Retain exact deterministic area/height accounting, not a finer mesh or time-stepped inundation.

Later research demonstrated diminishing gameplay leverage: 75 of 1,255 selected reaches were partially/entirely wet (24/51), 4 additional nominal-water component reconnections across four arms, and no changed nominal border cuts among 279 modeled nominal lake tiles. All 1,070 nominal local contact pairs remained connected. The 18P graph itself was cheap (6–59 ms in the latest matched CI); the reason to remove it from the integration path is extra model and resource complexity, not an established performance bottleneck.

Latest integrated #1797 CI: base planet preparation 5.131–12.089 s; alternate lake preparation 0.703–1.493 s; detached consumer audit/composition 0.278–1.727 s (not an incremental baseline comparison). No hardware-local timings or measured speedup of this new branch yet.

## Compact implementation

Retain the 18M physical shoreline complement. A nominal river resource is eligible only if its entire longitudinal interval is exposed, both nominal banks are land, and its existing calibrated section is resolved and within the approach. The native quote consumer applies the existing thermal and junction policy. Hydrological discharge is never discarded because a native river resource cannot represent it. No segment resource, new navigation location, per-face route graph, global maximum-flow or independent lake logistics ledger. Use existing nominal-water transit and certified same-body cuts (the useful 18Q projection), reuse unchanged ocean geometry, existing primary production on dry area, and the versioned shared preparation from 18S without its separate regime or navigation-domain inventory. No new calibration. Mixed edges are conservative exclusions from native whole-edge navigation only, not a claim that all physically exposed portions are unnavigable. Ground/coast transport remains under the existing nominal policy.

Reuse the validated scoped presentation approach from 18R when connecting actual player cartography; it is not a new research phase. Keep it separate from hidden full-planet data. The existing live consumer constructor still rejects alternate preparation until the runtime adapters are connected coherently.

Only two remaining deliverables: (1) opt-in normal providers and cartography, actual opening/turn, state/resource checks and timings; (2) local visual and performance acceptance, with measured optimization only as necessary. The research stack remains available if a concrete gameplay defect warrants reconsideration. The new branch is not yet validated, and neither branch is merged or activated.
