# R238E.1A — Independent per-item basal demand

User explicitly approved one unit of basal demand per commodity per
standard worker-turn, without category normalization and without
removing other demand modifiers. The current purchased-demography
profile erroneously selected the older crop intensity 166667 micro
per worker-turn instead of the unit-demand configuration. Wood and
stone each already had intensity 1000000.

A catalog-driven independent demand factory sets the same basal
intensity for every enabled commodity and activity profile. The
purchased-demography opening now uses it, as the individual unit
opening already did. Historical non-unit QA configurations remain
unchanged. No changes to worker multiplier, temporal presence, rounding,
market distribution, prices, monetary parameters or capital output.

The existing roadmap (GA-NEXT-ROADMAP-PRIMARY-ECONOMY-20261126.md)
specifies future additive inventory demand from installed productive
and transport capital and military units. This is not yet active in
the present worker-time demand configuration. Do not divide those
future contributions across categories by default or conflate
production-capital output with demand. Coefficients and attribution
of future inventory contributions remain separate implementation work.

Unit test: 8 versus 20 items, all activity profiles, same actual
worker census split between two nodes (40% production/60% travel).
Existing demand rows must be identical and all 20 independent.
Native R236G smoke reconstructs human local demand from actual
committed worker-time and individual multipliers for each of 29
closes in both deterministic runs. No new commodities in the actual
market yet. No reference hash replacement. Economic trajectory and
birth timing may change legitimately; test results pending.

Conditional draft based on #814 while its final economic workflow
was still in progress; dedicated mineral contract, kernel and R213
already green. No baseline promotion or merge before full CI.
