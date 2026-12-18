# VISUAL-PERSPECTIVE-01 — Bounded aerial projection experiment

Base #1544: four workflows successful, 13 focused tests. On the stronger physical terrain the 4/8/16 cut reduced the same-field canonical mask from 1743 to 1294 (seed 20261013) and 1139 to 880 (20261014). Independent neighboring forest-edge pairs fell from 130 to 42 and 86 to 44 relative to the 13B mode. Direct lake-entry audit found zero canonical reaches with identified inlet discharge below the new local 4M cut in either seed, and seven reaches below 8M in each seed (three/two distinct inlets). Below the primary 16M threshold: 41/33 reaches, nine/five distinct inlets. These are local witnesses, not a contracted lake routing proof. Defer an additional lake-specific cutoff until visual evaluation; no mask change here.

## Perspective experiment

Default remains orthographic, F7 toggles perspective in tactical relief. Vertical FOV 18 degrees; camera distance = orthographic vertical span / (2 tan(FOV/2)); tilt remains 45 degrees. Match focal ground scale at the viewport center, not every pixel. Preserve the same local window, review index, faces, trees, texture anchors, picking geometry and navigation state. No distant geometry, new terrain, horizon curvature, LOD, per-tile culling pass or gameplay changes. A fixed bounded window can expose background at its far boundary; high relief/zoom and off-center panning need hardware review. The existing center-calibrated drag remains an approximation away from the center.

Godot player smoke toggles the mode, checks exact tile/face/tree budget and appearance vertex parity, texture anchors, changed projected centers, ray picking, orthographic round trip and unchanged accepted world hash/focus. F9 labels projection mode and records FPS, frame gaps, CPU mesh preparation/upload and submitted terrain triangles, tiles and tree instances. These are submitted workload counters, not GPU-visible triangles or all object draw calls; no hardware FPS claim. For local A/B use the same seed, resolution, zoom, F8 state, H amplitude and B vegetation state. Start/stop F9 separately in each mode and repeat the same drag/zoom path; assess top-edge coverage, selection and readability. Use existing logs. CI focuses on continuous-preview contracts and real viewer smoke; optional depth and hash executions skipped.

## Roadmap decision — approved LOGISTICS-PHYSICAL-01

After current geography/visual increments and integrated review, before final military balance, extend the existing cargo conversion and shared physical logistics instead of building a second system. This is an approved direction, not calibrated coefficients or implemented runtime behavior.

- One abstract logistics load per commodity quantity or entity; retain endogenous market price, so value/load emerges rather than being fixed. Use existing cargo conversion policy, capacity and congestion paths.
- Separate self-propelled mobility from logistics load (fifth physical unit attribute); avoid blanket double penalty on heavy units in normal land movement.
- Use the same canonical river and continuous discharge resistance for cargo and military crossing; account for load and crossing capability. Natural barriers may become impassable when capability is insufficient, not merely because a river exists. Keep noncanonical runoff internal, not invisible gameplay obstacles.
- Keep edge infrastructure abstract initially (bridge/ferry capability may be represented by capital/technology). Reuse surviving capital and existing bank access; avoid charging the same infrastructure twice.
- Stage shared crossing capacity and military movement congestion only after auditing current temporal movement, commercial load, infrastructure, native supply, last-leg cargo and replay identities. No simultaneous movement rewrite without evidence.
- First calibrate differentiated commodity load with neutral control; then physical unit load/crossing tests (light/heavy, low/high discharge, with/without infrastructure), then shared capacity if justified. Explicit CI per step. Preserve existing mode and no merge.

Remaining order: VISUAL-PERSPECTIVE-01; WORLDGEN-13D effective soil moisture near wetlands (no precipitation/runoff feedback); integrated geography/visual review; LOGISTICS-PHYSICAL-01 before final military catalogue/balance. Lake-entry recalibration only if observed evidence warrants it.
