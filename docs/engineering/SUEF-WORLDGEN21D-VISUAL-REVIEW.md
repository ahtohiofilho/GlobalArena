# WORLDGEN-21D — Matched visual review in the permanent manual lab

Base #1909 exact head a6d1a53e29d6ea83de3c16feb6fadb41e6c77fc1: all five checks green, 17/17 focused. G96 seed 1618033, compact terrain with fault 300%: max wall 318426 -> 955279 raw; mean height 423724 -> 414261; median gradient .1251 -> .1246; rivers 1092 -> 1100, hydro 693 -> 689, cultivable area 29519777951 -> 29572558673. G48 seed 104729 fault 200%: wall 104941 -> 209882, median .1220 unchanged, rivers 456 -> 453, hydro 302 -> 295. Both native closes replayed. No global amplitude increase required by these measurements.

## Manual visual gate

The existing Windows launcher has four additional environments:
- Relevo A - Original: GeologicalHistory, original micro relief, fault 100%.
- Relevo B - Microrrelevo: compact micro relief, fault 100%.
- Relevo C - Escarpas 2x: compact micro relief, fault 200%.
- Relevo D - Penhascos 3x: compact micro relief, fault 300%.

All use G96/G12, global amplitude 100%, intermediate river density, calibrated shoreline, conserved lakes and the same normal renderer and camera. Choose the same seed, civilization count and founder style for all. Founder positions can differ because geography changes. Begin in global strategic review; M switches to tactical, mouse/zoom inspect freely, F8 returns to player view. The review is read-only and does not advance the turn. The chosen profile is visible in window title and Godot log. Older branches reject explicit relief mode rather than silently substituting terrain. Other modes remain unchanged.

From primary repository in PowerShell:

```powershell
git fetch origin rec/suef-worldgen21d-visual-review
$launcher = "$env:TEMP\GA-Manual-Lab.ps1"
git show FETCH_HEAD:tools/GlobalArena.Godot/Launchers/GA-Manual-Lab.ps1 | Set-Content -Encoding UTF8 $launcher
& $launcher -Repo (Get-Location).Path
```

Select branch rec/suef-worldgen21d-visual-review and seed 1618033 (then 104729 or another seed). Select each relief environment, synchronize/open, close game to change. No need to move or advance workers. Compare similar geographical regions and zoom, not necessarily the founder tile. Check local ruggedness versus broad plains, fault silhouettes, mountain variation, river mouths, lakes and frozen coasts. Prefer acceptable general coherence over cosmetic perfection; report screenshots/seed/profile and approximate region for concrete anomalies. Decide final profile only after user inspection. No default calibration, UI redesign or merge.

CI adds dedicated actual Godot G96 scene smoke for all four profiles, with existing strategic/tactical/founder read-only and geometry-cache assertions; Windows launcher parser and isolation self-test includes mapping. The CI is not subjective visual approval or hardware performance homologation. No new physical rules in this increment.
