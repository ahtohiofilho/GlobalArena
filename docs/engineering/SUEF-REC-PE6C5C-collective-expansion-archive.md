# REC-PE6C5C — Persist collective provincial expansion scheduling

Baseline PR #1387, all workflows passed. Version 3 of the noncanonical player continuation payload stores a bounded roster of explicit requests, rotation cursor, funded scope and compact funding identity. Preserve v1/v2 writer and reader layouts. Share the request and identity codecs; reject mixed modes, duplicate/empty roster and missing funded scope. Restore validates the cursor's actual owner and province (a removed roster entry can still be the ordering boundary) and rebinds the funded identity against accepted history before allowing any turn.

Tests cover rotation after roundtrip, funded pause/resume with native hash parity and no new funding, roster removal guard and legacy compatibility. No economic laws, recipe defaults, canonical schema or viewer changes. The paused commitment/global stationary gate remains a limitation to address next.

CI: provincial expansion, combined colonization, experimental startup. Godot/depth/statehash skip gates.
