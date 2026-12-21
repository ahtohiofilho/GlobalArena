# WORLDGEN-14A — Planet morphology screening

Base #1597 exact head fca551cbcb91a5702b416ccf611fbe9415dd26b0: 17/17 focused tests and all four workflows green; actual Godot river order pick/draft contract passed (detached river geometry, not a manual river voyage).

## Highland color

Keep the same brown, the existing onset 500000 relative height units and the 70% maximum blend. Stretch the smooth transition so the maximum is reached at 1800000 instead of 1300000. The 50% point of the blend moves from 900000 to 1150000. At 900000 the brown contribution is about 16% rather than 35%. No terrain elevation, soil, productivity, hydrology, fog or geography change. The existing four review seeds report old/new coverage of the strong color and Godot validates the palette.

## Compare models, do not replace the canonical generator yet

- CurrentParent: the existing dense historical radial parent (36 centers plus current medium/micro details), sampled before volcanic amplification, sea calibration and erosion.
- BalancedMultiscale: four independent bands of symmetric positive/negative spherical kernels. Counts, radii, amplitudes and band intensities vary continuously by seed.
- RiftedMultiscale: same paired field, stronger regional-scale perturbation and a wider continental skeleton. Hypothesis: more fractured land, straits, peninsulas and unequal continental size.
- ArcBelts: paired multiscale field with curved chains of local uplift and matched depression chains at independent spherical positions. Hypothesis: more island arcs and archipelago-like coastal systems without predefined coordinates.

Equal positive/negative amplitudes, radii and rotationally invariant kernel guarantee zero integrated raw deformation in each pair on the continuous sphere (not exact zero over discrete samples or after nonlinear amplification, sea threshold and erosion). No per-tile zero-height constraint, landmass count quota or categorical planet selection. Existing macro/medium/micro code remains unchanged.

Screen the original 16 calibration seeds at G18, comparing all four models first with the same 35% land target, then with a common independently seeded 20–55% target for each seed. Report land components, largest share, concentration, top sizes, island size groups, coast/land proxy, water components, largest water share, sampled raw mean and time. No aesthetic pass/fail target or selective seed omission. Counts are cell proxies, not exact spherical areas; micro islands below this mesh may be missed. The baseline is the actual parent field, not a full production-world comparison.

Next use the measurements to select candidates for actual G48 shared relief, climate, volcanic, connected ocean and hydrological preparation, and the independent 16-seed holdout. Include river head-drop, direction, travel cost and continuous routes to ocean; do not retune river resistance prematurely. Only after these physical and visual comparisons consider a canonical generator change. No new gameplay rules, no production morphology selection yet. CI pending; no merge.
