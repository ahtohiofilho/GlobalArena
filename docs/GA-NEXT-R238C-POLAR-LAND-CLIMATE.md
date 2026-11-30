# GA-Next R238C — Polar land climate and agriculture

Baseline: #801 9420399360e500a588d8ba74f42fb8cd0b3cf8b2, CI 3/3.
User decision: absence of one or more minerals from emerged land is valid.
No minimum deposit count, redistribution, or relocation of deposits out of icy
land. The existing R238A land mask includes frozen geological land and excludes
sea ice and open water. Offshore resource distribution/extraction remains outside
this increment. Mineral integration into authoritative world identity is still pending.

## Diagnosis
The production signed palette used smoothstep from -550000 to -700000 raw
temperature. Crop suitability has a 12% ordinary-land floor and the simulation
bridge used a separate binary gate at FirmSeaIceTemperatureRaw (-570000).
A maritime movement threshold is not a land fertility rule.

## Contract
- Shared fixed-point land climate response in GlobalArena.World, using the
  already signed temperature including altitude cooling.
- Snow coverage S = smoothstep(clamp((-550000-T)/150000, 0, 1)).
- All six crop yields and the legacy crop-less agricultural output (when the
  signed crop policy is present) are multiplied by (1-S). The underlying
  ordinary-land suitability, crop identities and infrastructure response remain.
- At T <= -700000, agricultural output is zero regardless of moisture, slope,
  or capital. Transitional terrain can support limited cultivation. In the
  previous -570000 cutoff band some previously zero values may now be positive;
  no maritime cutoff governs land crops anymore.
- Strategic and tactical signed palette read the same S. Fully snow-covered
  land is not reclassified as ocean. High elevation alone retains relief color.
- No new surface kind, travel ban, direct population penalty, wood/stone change,
  depletion, change to sea ice, or mine accessibility policy. Frozen land may
  support settlements, but must not produce crops without natural potential.
  Explicit cold living costs, forestry climate and ice extraction access are
  separate policy decisions; they are not silently imposed here.
- Existing unconfigured legacy scenario paths remain unchanged. This is a
  change to active signed agricultural policy, not activation of a new save
  version or a claim of old replay equivalence for changed production.
- CI checks synthetic boundaries, monotonicity, actual six-crop policy across
  three canonical world requests, and signed native terrain palette witness.
  Regressions and old golden fixtures must be reviewed rather than waived.

## Mineral calibration result
R238B observed absent counts 1,2,6,3 at G12 for seeds 20261012–20261015.
Accept these as valid; no coefficient changes. The mineral audit is not a
guarantee of every mineral or extraction accessibility.
