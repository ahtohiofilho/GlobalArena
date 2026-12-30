# CIV-FLAG-01 — Procedural civilization identity

## Scope and audit

This is a presentation-only cycle, stacked on ECON-GROWTH-26 (#2041).
The current SUEF new-game menu supports 2–7 civilizations. The previous
GaCivilizationVisualIdentity mapping supported only IDs 1–3; subsequent IDs
received the generic muted color and UNASSIGNED label. Preserve the original
three map colors and names and register four more explicit identity tokens.
The flag ink palette derives from those same identity tokens plus off-white
and near-black. The exact new hues and flag inks are calibration candidates,
not a final art approval.

Known integration points:
- SuefLab.ComposeShell: existing 60x36 color placeholder.
- SuefLab.RecomposedCivilian: identity label.
- SuefLab.Strategic: existing map ownership/presence tint.
- Main.GraphiteShell: legacy direct flag slot and native input contract.
- F8 founder diagnostics (tactical and strategic) explicitly use separate
  diagnostic HSV hues. Leave that diagnostic behavior unchanged in this
  increment; reconcile with canonical identity before final flag integration.

No flags are mounted yet. No changes to simulation state, save format,
economic rules, military rules, names, ownership or world generation.

## Generator design contract (next increments)

Civilization identity must be visibly represented by its own palette token
in every flag, whether background, field, stripe or symbol. It need not
dominate the composition. Use the complete registered civilization repertoire
plus white and black; do not create arbitrary RGBs. Keep strong colors,
not fluorescent and not washed out. A flag must be recognizable as a national
flag rather than a crest, logo or illustration. No text, coats of arms,
gradients or decorative effects.

Use a catalog of admissible recipes, not a Cartesian product of primitives.
Each recipe defines geometry, palette slots, permissible color repetitions,
symbol placement, count, relative size and contrast relationships. Start
with 1–4 distinct visible colors and a uniform 3:2 rectangle for the lab.
Both are calibration defaults; no fixed distribution has been approved.

| Family | Candidate structural vocabulary |
| --- | --- |
| Single field | Plain; centered or offset disk; one star; structured star groups |
| Bipartite | Horizontal, vertical, rising/falling diagonal; selected asymmetric cuts |
| Tripartite | Horizontal/vertical; repeated outer color; unequal widths |
| Compound fields | Hoist column plus 2/3 bands; hoist triangle; canton; quarters; diagonal band |
| Large geometry | Diamond, centered/offset cross, saltire, bordered field |
| Repeated bands | Alternating stripes alone, with hoist triangle, or with unified canton |
| Unequal bands | Spain-like 1:2:1; narrow center; symmetric five bands; Israel-like inset stripes; bordered bands |
| Extended | Counterchanged disk, layered crosses, opposing triangles, radial fields, Y-shaped division |

The Greece/USA/Liberia/Uruguay/Malaysia-style striped canton is ONE recipe
family, not separate national templates. Use Greek-like square cantons
aligned to stripe boundaries; initially test odd counts 5, 7 and 9.
For n equal horizontal stripes, a square with side (n+1)/(2n) times flag
height covers the upper (n+1)/2 stripes. Allowed canton complements:
cross, disk, single star or curated star arrangements; optional contrasting
canton color. Stripe count, exact geometry and symbol weights are lab
parameters, not hard product decisions. Cuba-like repeated stripes with a
hoist triangle remain distinct from a striped canton.

Stars and disks are the primary overlays. A disk may sit inside a suitable
uniform field but should not indiscriminately cross divisions. Multi-star
patterns must have bounded, curated positions. New symbols require aesthetic
review. Do not infer a real country or religion from a civilization's name
or linguistic matrix.

## Architecture / future gates

- CIV-FLAG-02: normalized geometry primitives and versioned recipe catalog.
- CIV-FLAG-03: deterministic generation with a domain-separated seed, visible
  identity, contrast/geometry constraints, bounded attempts and a safe fallback;
  prevent duplicate and near-duplicate flags within a roster.
- CIV-FLAG-04: Godot texture renderer; generate once and cache by descriptor,
  never regenerate per frame or turn.
- CIV-FLAG-05/06: standalone Flag Lab: seed, identity and recipe filters,
  full-size and HUD-size previews, aesthetic calibration.
- CIV-FLAG-07: opt-in production UI integration; preserve map tint and input
  contracts; define stable descriptor persistence before publishing to saves.

Do not claim deterministic persistence across versions until descriptor/version
handling has been implemented and tested. No new gameplay authority.

## Validation

Extend the existing site-color contract: preserve legacy IDs 1–3 and mixed
site color, seven distinct registered identities, complete nine-color flag
palette, unique ink colors, rejection of unregistered IDs in the flag API.
Compile and run existing scene smoke/CI and cross-platform state hash checks.
Manual inspection of the additional map colors is required. This increment
does not validate geometry, contrast or flag legibility because the generator
does not yet exist.
