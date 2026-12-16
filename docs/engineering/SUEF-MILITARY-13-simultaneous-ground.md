# MILITARY-13 — Simultaneous ground movement

Base #1449: all four workflows successful at 398c6e6a310a05facdd51d9786e7b8a49941896b.

## Native rule
Opt-in for an explicit tactical catalogue with ground movement enabled. Legacy configurations retain the conservative reservation rule and original identity bytes. Each order proposes one known adjacent crossing within the unit's mobility budget. Invalid orders fail the private turn proposal. The planner reads a common opening (including stationary new purchases), tentatively accepts legal intents, blocks different-owner reverse crossings and cancels all arrivals at incompatible or saturated destinations. Every cancellation restores one opening occupant and queues its origin; no combinatorial search or selection by unit id. Compatible swaps, rotations and simultaneous withdrawal/entry are admitted. Opposed convergence, reverse crossings and attempts to enter an occupied foreign tile are blocked if incompatible. There is no winner chosen by submission order. Neutral and allied owners remain incompatible for ground co-location, without automatic hostility.

Atomic relocation publishes only the final compatible state. Demand follows accepted moves, with exact per-unit integer conservation; blocked units retain their origin demand. Purchases do not move in their acquisition turn. The phase is discrete: crossing duration allocates economic presence, not sub-turn military interception.

Canonical opening diplomacy classifies blocked enemy encounters as sorted, deduplicated unit-pair contacts. These are derived evidence in the verified close witness and digest, reconstructed by replay; no new mutable state ledger or archive command layout. They do not yet cause automatic damage, and may include stationary newly purchased units; the next combat increment must explicitly decide eligibility at the combat phase. Existing explicit stationary combat and infrastructure actions remain separate and unchanged. No automatic territory annexation.

## Validation
Pure tests cover friendly swaps and rotations, hostile reverse crossings/convergence/stationary opposition, neutral blocking, withdrawal and capacity cancellation cascades. Native scenario exercises formation movement, hostile reverse crossing, contact witness, same-hash reversed submission order, simultaneous withdrawal/entry, control and replay. Legacy single-slot native scenario retained. Policy identity separates simultaneous and conservative configurations.

## Scope
No continuous timeline, multi-hop, ranged combat, automatic contact damage, mixed-owner occupation, naval/air/submarine deployment or viewer. The conservative all-arrivals-blocked tie rule is provisional. Next integrate contacts into simultaneous damage with attack/protection and target eligibility, without a second combat ledger.

Focused CI plus state hashes; no full suite, local build or merge.
