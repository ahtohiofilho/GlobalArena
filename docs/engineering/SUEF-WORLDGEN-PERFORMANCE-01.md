# WORLDGEN-PERFORMANCE-01 — Exact reuse of physical samples during maturation

Base #1559 corrected head cd376334d734cd8a856f7c532f9622009c72b937: all four workflow wrappers green, 8/8 focused tests and Godot smoke. Depth and cross-platform hash wrappers were explicitly skipped. Hydraulic candidate results reproduced: 156/163 overflowing basins reach an alternative topographic boundary; 131/163 have increased area proxy, zero additional candidate tiles under the isolated membership rule. The isolated rating cannot be activated as canonical geometry. Warm-climate evaporation plateau confirmed, no physical calibration changed.

## Priority

User approved progress and previously reported initialization increasing from roughly 10 to 60 seconds. Take a bounded performance gate before the more expensive connected-inundation/routing work. Keep all approved geography, including lake equilibrium, erosion, moisture and palette, exact. No startup time target claimed until measured on user's machine.

## Change

Extract the existing compact incision transform into a shared height-only function. The initial physical field already retains centers, shared vertices and three samples per boundary. Apply identical incision formula to those cached heights at identical spherical coordinates; no second evaluation of radial, independent-scale or volcanic procedural samplers. Reuse original boundary crossing angles; rebuild boundary only if its center, corner or edge sample changes. Recompute radial gradients and min/max only for affected cells, using original order and arithmetic. Reuse immutable unchanged records. Preserve incision metadata, even for zero cuts. Still visit all cached samples and compare notches; this is not a spatial index or a fully local drainage recomputation. Final climate recomposition and global drainage remain unchanged. No persistent cache, no new physical mode or coefficients, no identity format change. All previous matured and effective-moisture callers use this path by default; full resampling remains available via explicit audit flag for parity.

## Validation

Four matched G48 seeds compare both generation paths in alternating order, exact record equality for all tile relief (including double gradients), boundary crossings, vertices, incision plan, climate and terrain fields, raw routing, spill levels and runoff, retained geometry, equilibrium, canonical rivers, effective moisture and physical identity. Log number of avoided procedural samples and elapsed geography-generation times for both paths (not end-to-end game startup, not controlled hardware benchmark). G48 has 23042 cells, 46080 vertices and 69120 edges; eliminates 276482 procedural sample evaluations from the second relief pass. Run existing maturation and general Godot relief-player smoke regressions. Do not claim full cross-platform replay/hash test or real-machine speedup based solely on CI. No merge.

Next: verify exact-head CI and local startup telemetry (build/import/kernel/shell). If equivalent, proceed with connected lake expansion and conservative routing; the finite outlet law remains diagnostic, no new canonical lakes from this PR. Preserve 4/8/16M and current evaporation until physically justified revision. Avoid speculative above-spill activation or forcing lake sizes. Then independent holdout and LOGISTICS-PHYSICAL-01.
