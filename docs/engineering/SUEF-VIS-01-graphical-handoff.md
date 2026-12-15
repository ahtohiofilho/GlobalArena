# VIS-01 — Actual graphical territorial handoff

CONS-05 (#1413, c7eb5d76) passed 11 focused startup tests and real Godot 4.7.2 headless execution: actual territorial G48 seven-civilization startup, six accepted turns, nine total workers, one human founder, native map and economy callbacks. This closes the experimental consolidation workstream, not all economy gameplay.

VIS-01 leaves the existing kernel, scene setup, default candidate and save recipe unchanged. Replace the territorial-only headless gate with one graphical GL Compatibility run under Xvfb (software graphics). Reuse the same six-turn smoke, verify neutral fixed side slots do not resize or overlap the map, and capture four actual viewport frames: tactical, strategic, turn six, and economy. Upload to the existing Godot artifact. No generated illustration, no new planner, no unrelated legacy graphical suite. Frame existence/layout assertions do not prove aesthetic quality, physical GPU performance or manual usability.

## Local Windows verification

From the checked-out VIS-01 branch at repository root:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\tools\GlobalArena.Godot\Launchers\GA-SUEF-Territorial-Abrir-Visual.ps1
```

Pass -Godot "full executable path" if the default existing launcher path differs. Script builds only the Godot client, imports and opens the interactive preview in GL Compatibility, clears inherited smoke flags for the child and restores caller environment. No test suite, no auto-advance, no save slot touched, no changes to the default scene. Select G48/G8 and seven civilizations first; inspect tactical/strategic transitions (M), selection/neutral widgets (Esc), End Turn (E), economy, and production choices. G96/G16 is optional. Actual Windows execution and human aesthetic review remain external to CI.

The next action after graphical evidence is local visual acceptance and correction of observed UI defects only, then the production rollout backlog from CONS-05. No merge.
