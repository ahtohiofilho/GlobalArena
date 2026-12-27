# PERF-04B — presentation-first cost concessions

Base #1925 a9fd5d3bd9d8a8807df07e43d42a1fe655b915ce: all four workflows green. Selective projection preserved exact retained polygons at all six sampled zoom/seed pairs, and both terrain, river vertex and tree witnesses passed. On reported seed 555555555 at zoom .4, projection allocations fell from 14356720 to 3876216 bytes (73.0%); this is a projection-only CI comparison, not total FPS.

## Product priority (operator, 27 December 2026)
Protect the physical map and economic simulation above visual sophistication. Optimize for low total computational cost, then attractive graphics where affordable. Discrete presentation updates, simpler transitions and visual LOD are valid concessions; do not simplify the simulation, fog authority, network, tile graph or economic model merely to improve camera motion.

## First experiment
In calibrated full-geography recomposed tactical review, default to deferred drag. Hold left button and drag: the current committed map stays fixed; the cursor indicates the drag after the existing six-pixel threshold. On release apply the net screen displacement through the existing bearing/latitude/longitude navigation and request one redraw. No rebuild, screen projection or picking is requested per held motion. Small clicks remain selection; cancellation on lost capture, mouse exit, focus loss, wheel/right-click or keyboard interruption discards the uncommitted gesture. No animation, preload, extra mesh or image copy. F11 toggles continuous drag for comparison in tactical review. Strategic navigation, ordinary player view, wheel zoom and F10 deterministic replay remain unchanged. The experiment is limited to review before evaluating product UX; a long drag cannot reveal intermediate terrain and a release may still stall on a full rebuild.

## Qualification
Use existing two-world focused CI, without additional world startups. In actual canvas callbacks exercise 24 held motions and incidental presentation calls, require unchanged center and zero mesh builds/reuses while held, exactly one build or resident reuse on release, 25 coverage rays, cancellation without camera motion and continuous-mode immediate movement. Restore original settings. Retain all previous parity/authority gates. This does not prove natural mouse UX or frame times; manual comparison is needed after CI. Do not treat F10 as a mouse drag benchmark; its programmatic positions deliberately bypass pointer policy.

## Further cost hierarchy
Next evaluate simpler distant visual terrain and reduced decoration detail based on screen scale, with exact physical selection and explicit fallback. Consider optional cheap preview feedback or a short image-space transition only if it improves UX without extra synchronous geometry preparation. Do not broaden GPU sector architecture until justified by measured cost. No merge.
