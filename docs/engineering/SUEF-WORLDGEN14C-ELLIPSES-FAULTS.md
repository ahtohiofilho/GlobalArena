# WORLDGEN-14C — Elliptical impacts and exceptional regional faults

Base #1599 corrected head 684329d13fe664571a2d00489a9beae0c15e6f85: 89/89 focused tests, all four workflows green. Manual highland color approval recorded. Do not retune the approved palette.

## Evidence

G48 six-seed fixed 35% land: IslandChains largest landmass share 12.96–35.65%, mean small/medium island share 14.58%, mean coast edges per land cell 0.604; CurrentParent 43.08–85.07%, 5.30%, 0.337 respectively. ArcBelts and Balanced retain broader continental sizes. With varied sea target, IslandChains largest share also reaches 94.19%. The models retain legitimate seed-specific differences; no winner based on one planet.

## Parallel experiments

1. EllipticalMultiscale is a sixth morphology. Keep BalancedMultiscale's original epicentres, counts, amplitudes and micro/local circles. Vary the macro/regional major/minor ratio continuously from 1:1 to 3:1, with independently oriented but congruent positive/negative footprints. Preserve tangent-plane area approximately; each congruent pair has exactly cancelling integrated signed continuous spherical weight. Separate shape RNG preserves existing model outputs. Test all six models at G18 and in the six-seed G48 full physical panel (72 individual cases).
2. RegionalFaultLab is a detached two-sided projection over the same immutable sampled parent. One to four seeded regional elliptical fault lenses have a smooth compact envelope, opposite signed offsets on either side of their major axis, and taper to zero toward their ends. The half-lenses have equal spherical integrated weights by reflection. No edge-wise random draw, no prescribed cliff density, no claim of exact zero after discrete sampling or nonlinear transforms.

Default continuity: ordinary edges have equal heights at both banks at all five positions (endpoints, quarter, midpoint, three-quarter, end). For a fault trace, store the two actual bank samples at the same physical edge ID. A tile's own corner remains identical on both of its incident edges. Both sides are explicit at shared junctions; one side must never borrow the other side's altitude. The detached experiment projects regional traces onto existing cell borders according to side of the cell centre; this approximates a geological line, not a sub-tile exact fault mesh. Test seed 104729/271828 at G18 and 314159265/987654321 at G48, across elliptical and island parents. Measure split-edge share, connected fault traces and maximum jump. Test disabled mode exactly reproduces original crossing variation and shared samples. Crossing witness includes approach to near bank, actual signed jump, and exit from far bank; no new movement rule.

## Integration gates

The experimental projection currently allocates both bank profiles for every edge, solely for comparison. In a canonical implementation preserve the existing single shared profile in ordinary terrain and store exceptional side-specific samples sparsely. Do not publish independently random altitudes or force every edge to split.

Do not activate this projection in physical preparation until drainage, water-level contact, port approach, ground crossing, terrain/production response, geography identity and renderer all agree on its meaning. Hydraulic flow along a fault must follow an actual continuous side or channel, not automatically jump across a vertical wall or average incompatible bank heights. A shoreline may have a water plane and a high rock bank without changing ocean level. The wall may be rendered explicitly only where the two profiles differ, using consistent per-bank endpoint geometry and a joined face; ordinary triangles remain unchanged. No separate cliff/canyon gameplay catalogue, automatic impassable flag, new balance coefficient or global mesh resolution increase.

Next evaluate the ellipse and regional trace evidence, then tapered directional strokes, regional stability and the coupled physical/visual fault contract. Enable matched model selection in a review-only launcher before user visual acceptance on multiple distinct seeds; keep the independent holdout unused for tuning. CI pending. No canonical generator switch, no merge.
