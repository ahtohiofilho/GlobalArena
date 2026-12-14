# Global Arena - Godot client

The client uses Godot .NET 4.7.2 and keeps authoritative simulation state in the World, Runtime and Simulation projects. The application default is now SUEF on the REC-J5 candidate stack; the economic calibration is still experimental.

## Entry points

| Scene | Purpose |
| --- | --- |
| `res://Scenes/SuefCandidate.tscn` | Default application entry: new game, continue local save, player session |
| `res://Scenes/Main.tscn` | Previous gameplay host; explicit legacy QA and optional fallback |
| `res://Scenes/SuefLab.tscn` | Explicit laboratory fixtures; not the normal player entry |

Open `project.godot` in Godot .NET 4.7.2 or run Godot with `--path` pointing to this directory. Normal launch uses the configured SUEF scene; historical visual or runtime QA commands must name their intended scene explicitly. Editor import commands do not need a scene argument.

From the project directory, for example:

```powershell
& $Godot --path . --rendering-method gl_compatibility
& $Godot --path . res://Scenes/Main.tscn --rendering-method gl_compatibility
```

Here `$Godot` is the path to the installed Mono executable. Do not reuse legacy GA_NEXT_* preview flags as SUEF configuration. The R243L and R244J current-checkout QA launchers explicitly select Main; older PR/branch-specific launchers may intentionally use their own historical checkout's default.

## Persistence and shared components

Candidate saves use the single local slot `user://saves/game.gasuef`. Continue loads the original recipe, accepted economic replay and pending orders; no autosave or compatibility guarantee across future rule versions. The legacy host is not a SUEF save consumer.

The SUEF scene owns its player controller independently of Main. Shared theme, HUD, entity art, operational slots and north-up navigation are intentionally retained, rather than copied or treated as removable legacy code. The project still compiles both hosts and references the existing simulation assemblies.

## REC-J5C scoped audit

The exact REC-J5A tree was inventoried (2,502 entries, 155 workflow files, 44 historical visual launchers). The main Godot workflow already pins its 28 legacy runtime commands to Main and exercises SUEF through the actual default entry. The separate R213 historical persistent-UI workflow had 24 implicit runtime invocations; those now explicitly select Main. Its long diagnostics are not re-executed merely to change scene routing. R180 compiles the client but does not launch it. The two audited current-checkout hydrology/logistics launchers are also pinned. Representative PR/branch-specific launchers obtain historical worktrees and retain their intended historical context.

This is a targeted dependency audit, not a proof that every workflow, historical launcher or external/local script was inspected. No legacy source or shared asset is removed. The legacy fallback remains available, and baseline balance certification is a separate gate.
