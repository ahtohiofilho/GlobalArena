# REC-PE6C1 — single-close host arbitration for provincial expansion

Provide an explicit host-facing kernel turn entry accepting the full native order batch. Explicit orders take precedence and execute unchanged. Manual mode and unsupported stationary forecast openings use ordinary native close. Otherwise run bounded discovery/ranking and at most one native admission, exactly one authoritative close. Both enabled modes currently use bare expansion only: funded scheduling and continuation must be hardened before wiring into the actual player/AI host. No persistent settings or default behavior change. Tests cover manual, explicit move and empty ranking parity with native hashes. Existing unsupported-input exceptions are not swallowed.

CI: SuefProvincialEconomicExpansionTests, SuefMatchedColonizationTests. Skip Godot, depth and cross-platform state hash execution; respective contracts unchanged. No merge.
