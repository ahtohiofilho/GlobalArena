# MILITARY-14 — Simultaneous combat and contact damage

Base #1450: all four workflows successful at ba87ae8444a9dc4ab25429042779695f6b59fd8c.

## Native rule
Opt-in on the explicit tactical catalogue with simultaneous ground movement and canonical diplomacy. A single post-maintenance snapshot supplies integrity for both explicit adjacent engagements and verified hostile movement contacts. Only units active at the opening and still active after maintenance participate. New purchases cannot cause or receive combat damage in their acquisition cycle (but still occupy slots). Same-owner pairs and ineligible directional target domains do not exchange damage. Multiple stationary attackers can designate the same defender; each attacker can submit one explicit order. The same unordered pair from multiple sources never duplicates damage. A unit performing the existing explicit infrastructure action can receive contact damage but does not fire in this phase.

Each unit distributes one outgoing budget equally over its distinct eligible targets. For attacker integrity I, reference exchange rate k, attack A, target protection P and N eligible targets, damage contribution is floor(I * k * 2A / ((A+P)*N)), using integer micro-units and UInt128 intermediates. Equal attack and protection preserve the reference magnitude; the multiplier is bounded below 2 and increases with diminishing returns. Sub-micro contributions round down. Accumulated losses saturate at opening combat integrity and publish together; a unit destroyed in this phase can still deal its computed damage. No extra integrity ledger or economic debit, no extra penalty for shortages.

Orders are canonicalized in explicit simultaneous mode. The existing contacts witness and policy digest bind replay to the new opt-in rule, with no new command layout or state hash format. Legacy engagement and mobility policies are unchanged. Blocked units do not advance after combat even if the opposing unit is destroyed; a fresh order is needed next turn.

## Validation
Pure tests cover differentiated attack/protection, shared budget, duplicate pair deduplication, order independence, mutual elimination, target eligibility, inactive/new units, infrastructure reservation and explicit shared defenders. Native two-owner test verifies automatic contact damage against an otherwise identical no-contact economic close, reversed order hashes and subsequent withdrawal/entry. Existing legacy regressions remain.

## Limits
The damage function, equal budget split, rounding and infrastructure reservation are provisional gameplay decisions. Range remains an attribute without quantitative distance admission beyond adjacent land; terrain, formation positioning, actual advance after victory, naval/air/submarine deployment and UI remain future increments. No continuous-time battle. Focused CI and cross-platform hashes, no full suite or local compile, no merge.
