# R238D.4C — Native mineral identity activation

Baseline #812 exact head 4f1b8c482240329f766fb52791fd0bde669d0177:
all 27 checks passed. No change to 119 foci or geological calibration.

The current signed fine-first purchased-demography profile defaults to
mineral-aware identity format 2 (runtime binding 1002) when starting
a fresh Godot session. Other existing QA profiles keep physical-only
identity 1 (binding 1001). Explicit GA_NEXT_R238_WORLD_IDENTITY values
physical/mineral select the corresponding format for fine-first openings;
invalid values are rejected. This is the existing interactive production
foundation profile, not an activation of every legacy or separately
configured startup. No new launcher required for the purchased profile.

The actual startup signs the Worldgen-owned geography, checks the
accepted session binding, and gives that same identity to the host
and tactical renderer. No second mineral generation, no map disclosure.
The integrated purchased-demography native smoke verifies the opening
binding against the complete mineral signature and retains the exact
binding throughout 29 committed turns with replay. Its existing two
deterministic runs must emit the same identity at startup and at turn 30.
The old singleton UI acceptance explicitly requests physical identity
to preserve the compatibility path. Historical 50/100-turn economic
references are untouched; no commodity or pricing change.

The native test remains in the full-map QA production foundation;
fog-of-war, actual save/load migration, mineral extraction, and UI
overlays are not implemented here. Existing V1 worlds are not upgraded
silently. CI pending; no merge.
