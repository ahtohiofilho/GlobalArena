# R237.2I.4 — Operational dock and command stamps

Baseline: PR #788, HEAD 40d0e4d, both PR workflows passed. Tracks #747.

- Corridor guidance is a tooltip, not a persistent row. Map hit testing and canonical Connection access are unchanged.
- Product icon uses only the final positive-duration producing slice of the replay-matched, last closed timeline for the human owner's worker. No new allocation, no inference from staged base activity. Before evidence exists or when a specific crop is unavailable, retain the activity label. A multi-activity interval is not represented as total output; the icon describes the last production interval.
- Existing shared command stamp (pending amber, committed neutral) is reused in the card and map; move glyph is now a right-facing arrow throughout. Distinguish command from product.
- Fixed globe budget: round(0.24 × dock height − 10), clamped 112–200 px; geography budget unchanged. This calibration needs actual Windows visual acceptance.
- Live Godot smoke checks automatic production, pending manual Wood override without changing the product evidence, committed Wood and command stamp states, plus previous geometry, state hash, queue, and replay gates. No merge; no local compile claimed.
