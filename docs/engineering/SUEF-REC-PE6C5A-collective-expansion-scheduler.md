# REC-PE6C5A — Bounded collective provincial expansion scheduler

Baseline PR #1385, all workflows passed. Add an explicit trusted roster and opening-bound funded scope to the native collective turn boundary. At most one province is reviewed per accepted close, in deterministic owner/province rotation independent of input order. Manual scopes are excluded from fresh review. Explicit orders take precedence without consuming the cursor. Existing funded commitments keep their scope and take priority even when paused; removing that scope is rejected. Existing global stationary gate remains authoritative.

Scheduling state is a noncanonical receipt returned after a successful publication; the caller retains it. No change to market, spending permission, strategic expansion, production, or default gameplay. This is the native scheduling seam, not yet the player roster configuration or its persistence. A paused/deferred funded commitment can block fresh review under the current global gate; no automatic cancellation or parallel funding is introduced.

Tests exercise two scopes, rotation/wrap, disabled roster, explicit priority, rejected duplicate/removal, funded pause and resume, no new funding and one native close. CI: provincial expansion and combined colonization, Godot/depth/statehash skip gates.
