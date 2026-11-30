# GA-Next R238B — Planetary mineral calibration audit

Baseline: R238A, PR #800, 06d6a4140b272f5235f4db5ada1526d8ca129c23. At preparation, six baseline workflows succeeded and the physical-worker economic turn was still running. This draft is conditional on baseline CI acceptance. No merge or production activation.

## Audit matrix

The actual Godot startup contract (GaGoldbergStartupConfiguration) uses G(3,0)/G(18,0) by default and G(2,0)/G(12,0) as an explicit alternative. The current startup seed is 20261012. Run both profiles with seeds 20261012 through 20261015 using canonical world generation and fine geography, without replacing the land mask.

Report for each mineral: occupied fine tiles, coverage basis points relative to land, connected components (not necessarily individual deposits, because deposits can touch), singleton components, largest component, mean grade on occupied tiles, and maximum grade. Report land count, absent minerals, land without minerals, land with multiple minerals, and a complete multiplicity histogram. The paired scales measure sensitivity across canonical world requests, not a controlled resampling of identical terrain.

All-water mineral grades must be zero; grades must stay in bounds, and component and histogram counts must conserve their respective populations. The dedicated CI publishes raw logs and TRX with eight world rows and 96 mineral rows. Missing output fails the audit. No coefficients are changed in this increment.

## Calibration risk and subsequent decision

V1 center density is per 10,000 land tiles. G18 has only 3,242 total tiles and G12 only 1,442. For uranium (5 centers per 10,000 land tiles), any planet with fewer than 2,000 land tiles has an expected center count below one. Even a large relative difference in density can round to zero on the active profiles. A missing mineral on a whole planet is therefore possible under the current contract. This is a mathematical risk, not yet a measured absence on the canonical seed.

Before activation, review the measured rows, decide whether global availability of all twelve is a production invariant, and then calibrate frequency/radius/retention accordingly. An all-mineral minimum, if adopted, must be explicit and versioned; do not silently force equal access by civilization or continent. Preserve regional scarcity and permit multiple mineral types in one tile. No offshore extraction, demand, mining orders, world signature or UI changes here.
