# MILITARY-36 — Persistent physical conquest titles

Base #1472 (MILITARY-35) homologated at fa5667d1102389c0d5b34ceefc2c657b4f999fe1: all four workflows successful.

The experimental candidate now records a sparse physical tile title at accepted close after combat and verified victory advances. A surviving land garrison can establish a title on an unclaimed tile with hostile local economic interests (resident workers or fixed productive, industrial or electrical assets). Once a title exists, a subsequent hostile land occupier can replace its owner. Neutral presence does not transfer it, even when the neutral occupier is an enemy of the historical economic owner. Empty and merely friendly unclaimed tiles are not assigned titles by this first increment. No naval, submarine, air, embarked or inactive unit can acquire title. Withdrawal does not erase title. The title is not a strategic province claim and confers no automatic economic ownership yet.

The closing adoption boundary independently derives the title list from prior verified titles and accepted closing positions, diplomacy and economic evidence. No player-supplied title setter. Unit replacement preserves titles. Canonical hash version 71 adds physical title section 87; older recipes and snapshots without titles retain prior wire versions. Policy identity explicitly opts in. Replay derives the same titles from the existing command journal.

Scope is closing garrison evidence only, not transient passage along a multi-leg route. Initial civilian ownership, title transfer during traversals, UI/visibility of persistent title, worker affiliation and asset reassignment are not finalized here. The next increment must integrate ownership changes into economic ledgers while preserving historical purchase debits, worker integrity, geography knowledge, capital losses, and maintenance. No arbitrary penalty or treasury appropriation. Pairwise contact representation remains a deferred optimization, not a prerequisite to economic conquest. No local compilation, full suite, performance benchmark or merge.

Tests cover hostile conquest, withdrawal, recapture, neutral passage, inactive units, canonical title ordering, and native victory/withdrawal with unchanged economic ownership and replay hashes. Mandatory military-cycle review gate remains.

## CI correction

Initial focused and cross-platform hash jobs failed at compilation, CS0136 in the native test: the local withdrawal variable conflicted with another declaration in the enclosing method. Renamed the new local to `conquestWithdrawal`, with no production logic change. Re-run the original focused contracts and hash validation before using this branch as the next base.
