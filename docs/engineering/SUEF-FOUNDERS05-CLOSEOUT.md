# FOUNDERS-05 — Scope closure and operator handoff

## Accepted checkpoint

2026-12-25. Stacked draft PR #1827, exact head 19b96e3465d051dab9c9e07dc1fb60c7214c0c85: 61/61 focused tests passed (run 51742630244); cross-platform hash workflow 51742630288 passed. Godot and depth workflows 51742630249 and 51742630222 succeeded with explicit skips. Previous #1825 actual Godot smoke and civilian exact replay passed; #1826 native opening/combat replay passed. No merge or default activation has been performed.

| Gate | PR | Accepted focused tests |
|---|---:|---:|
| Weighted founder placement | 1820 | 11/11 |
| Matched distribution calibration | 1821 | 11/11 |
| Geodesic circular ordering | 1822 | 15/15 |
| Mandatory bilateral war | 1823 | 67/67 |
| Survivor succession | 1824 | 72/72 |
| Civilian startup and replay | 1825 | 64/64 |
| Native military opening and replay | 1826 | 70/70 |
| Basic verified elimination | 1827 | 61/61 |

These are per-gate focused runs, not independent counts of unique tests or a claim of complete V1 regression coverage.

## Functional closure

* Natural agricultural productivity weights the opening distance; a deterministic random land reference selects the first eligible founder, then is discarded. Each subsequent founder maximizes minimum weighted distance to accepted founders. Existing viable-crop admission stays in force.
* The experimental catalogue exposes Continental (0.025), Dispersed (0.25), Mixed (0.5), Maritime (1), all with zero coast barrier, and Seeded (deterministic selection among those four). Other calibrated profiles stay available for research. Six matched worlds, 168 placement scenarios and 336 ring metric comparisons supported the selection; they are not exhaustive planet coverage.
* The opening geodesic ring is separate from agricultural distance and trade costs. The stable original order and historical roster are retained; adjacent active civilizations have locked bilateral Enemy relations. A confirmed elimination joins the surviving neighbors. The existing native conquest publication admits a provisional elimination only when the owner has neither workers nor living units, with no additional combat model.
* Civilian command replay and native economic replay verify the actual initial and successive states. Neither is a new standalone save format or final player continuation. Recomposed civilian gameplay has no new military authority.
* The opt-in feature has passed its defined automated gates. The default neutral startup remains unchanged. No production-wide activation, merge, user-local visual acceptance or hardware benchmark is implied.

## Operator inspection (Windows PowerShell)

Use the last validated feature branch, not an older camera or geography-only branch. Run from the existing repository root, with a clean working tree.

```powershell
git fetch origin rec/suef-founders04c3-basic-elimination
git switch rec/suef-founders04c3-basic-elimination
git pull --ff-only origin rec/suef-founders04c3-basic-elimination
dotnet build .\tools\GlobalArena.Godot\GlobalArena.Godot.csproj -c Debug
```

If the branch does not yet exist locally and Git cannot automatically resolve it, use `git switch -c rec/suef-founders04c3-basic-elimination --track origin/rec/suef-founders04c3-basic-elimination`. Do not reset or discard a dirty worktree.

Use a fresh PowerShell session without previously inherited GA smoke or preview flags. Select the same seed and morphology for each distribution comparison:

```powershell
$Godot = "C:\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64.exe"
$env:GA_SUEF_MILITARY_SEED = "104729"
$env:GA_SUEF_MORPHOLOGY_MODEL = "CurrentParent"
$env:GA_SUEF_CALIBRATED_SHORELINE = "1"
$env:GA_SUEF_CONSERVED_LAKES = "1"
$env:GA_SUEF_FOUNDER_STYLE = "Seeded"
& $Godot --headless --editor --path .\tools\GlobalArena.Godot --import --quit --rendering-method gl_compatibility
& $Godot --path .\tools\GlobalArena.Godot --rendering-method gl_compatibility res://Scenes/SuefRecomposedCivilian.tscn
```

Supply the real Godot executable path if the documented path differs. Inspect the `GA_SUEF_FOUNDER_STYLE` log for the resolved profile and mandatory wars. The existing civilian preview does not expose a full diplomatic panel. Compare Continental, Dispersed, Mixed and Maritime by restarting the same scene and changing only GA_SUEF_FOUNDER_STYLE. To recover historical neutral opening in this shell, remove the variable with `Remove-Item Env:GA_SUEF_FOUNDER_STYLE`. No new visual or local runtime execution is claimed by this documentation gate.

## Deferred boundaries

The operator requested no further military design in FOUNDERS. Close the cycle at the validated basic scope. Keep the provisional elimination rule replaceable by future military authority. Defer military integration into recomposed gameplay, final property/surrender/victory rules, retirement orchestration and standalone save admission to their owning cycles. Do not introduce new unit parameters or speculative military code here.

The earlier WORKER-NAMES/color/language cycle remains suspended, including draft #1816. Do not resume or merge it without the operator's explicit direction; a later design discussion may choose to reopen it. WORLDGEN-20 and CAMERA-UX are not reopened by this checkpoint. The next development domain requires the operator's direction rather than an invented roadmap.
