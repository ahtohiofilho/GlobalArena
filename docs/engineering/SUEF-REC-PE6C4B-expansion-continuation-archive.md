# REC-PE6C4B — Versioned expansion continuation

Baseline PR #1383, all CI passed. PE6C3D telemetry: Bare wins; stay-relative cash deltas (scaled) Bare 3912886829040000, Logistics 1829255281595000, Productive 637348222080000, Combined -2226581817475000. Funding and replay are valid; neither financed arm beats bare in this fixture. Do not alter the economic law to force a winner.

The player continuation payload now optionally stores the explicit expansion request, spending permission and compact funded identity. Legacy payloads retain the v1 writer and reader. v2 stores no forecast or authoritative cash; decoding is bounded and restoring requires the exact accepted opening, territorial profile and native funding history. Live commitments use the compact identity; scope remains fixed and manual priority unchanged. The normal candidate recipe is not changed.

Tests cover v2 request roundtrip, player restoration without a funded commitment, real funded identity roundtrip and verification against replay. A complete funded player save/load/advance regression and territorial candidate recipe remain follow-ups; no default activation.

CI: provincial expansion, combined colonization and experimental start configuration. Godot/depth/statehash skip gates because only the noncanonical player continuation payload changes.
