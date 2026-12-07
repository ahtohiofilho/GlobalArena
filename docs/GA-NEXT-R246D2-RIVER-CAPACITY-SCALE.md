# R246D2 — longitudinal capacity scale comparison

Parent R246D1 (#994); same signed G(3) geometry, same fixed longitudinal
witness, same endpoints, same zero capital, same exogenous cargo and zero
prior surcharge. Add 10x and 100x reference cargo hypotheses to the
existing 1x control, in the same test. No live policy change.

Reference flow remains 1,000,000 raw. Reference longitudinal cargo is
500,000 / 5,000,000 / 50,000,000 micro respectively. Recompute individual
reach capacities from actual raw flow using the existing capacity function
rather than multiplying rounded capacities. Keep bank, sea, ground,
directional cost, transverse resistance, autonomy, consolidation, quartic
exponent, sensitivity and smoothing unchanged.

For five cargo points 0, 0.25, 0.5, 1, 2 whole cargo units, verify that
each non-river profile and surcharge is identical, river surcharge is
nonincreasing, the unchanged no-river optimum is identical, and the
unrestricted optimum is nonincreasing. No preference for any winner
asserted. The ten additional R246D2 rows compare with five R246D1 cargo
rows. These are one-step lagged congestion counterfactuals, not stationary
traffic or measured turn-81 history. Same snapshot hash required.

Rationale: on the GA planetary scale, major rivers may have naturally far
greater capacity than primitive bank access. Hypotheses 10x/100x explore
order of magnitude, not a physical conversion of Amazon or Plata tonnage.
Do not infer final coefficient from a single small-world path or require
the river to win. If fixed-route penalty falls but best route does not
change, check bank access and zero-history geometry before any calibration.
The actual operator's turn 81 and production-scale representativeness
remain pending. No change to the game or to production defaults.
