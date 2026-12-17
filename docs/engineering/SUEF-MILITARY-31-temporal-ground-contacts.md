# MILITARY-31 — Concurrent ground itineraries and temporal contacts

Base #1467 homologated at 6d2c90c8671125cdbb3dfb36d57e0b48a6b62c30: all four workflows successful.

## Native contract

The military candidate opts into concurrent terrestrial itineraries in a batch containing at least one multi-crossing route. Within each unit's route, command sequence is significant; relative ordering of different units is not. All legs are prevalidated against opening units, owner-known geography, continuous surviving road capital and the full turn budget before resolving movement. No new command schema, map or unit attribute. Older policies and batches containing only single-hop orders retain their previous semantics.

A sparse priority queue groups completed crossings at the same micro-turn. The unit retains its departure tile until actual arrival, as in the worker presence convention. Equal-time arrivals use the existing simultaneous occupancy resolver; a completed departure releases its origin in that same batch. An earlier arrival can occupy a tile before another unit, or leave it before a later arrival. Opposite-direction flights of distinct owners with overlapping intervals stop both routes without completing the contested crossing. Hostility generates a canonical pair contact; neutral obstruction does not. A blocked arrival stops its route, and hostile contact also stops an opponent's unfinished route. No retry, automatic pursuit, or forced alternative route.

Only accepted arrivals are replayed through the authoritative runtime fork, including verified province changes. Presence demand is attributed by completed crossing duration and remaining time at the last accepted tile. A cancelled leg never transfers demand to its target. Existing economic close and one simultaneous damage budget resolve the collected contacts; no combat or economy recalculation at each timestamp. Temporal contacts do not receive post-victory advance yet, since doing so would require a consistent temporal rule. Explicit attacks remain subject to the existing stationary-unit contract.

## Verification and remaining decisions

Pure tests cover asynchronous reverse-edge overlap, neutral obstruction, simultaneous convergence, earlier arrival, movement through a tile vacated before a later arrival, and interruption of a unit still crossing. Native coverage extends the formation scenario with concurrent round trips, reordered route groups, demand conservation, hostile itinerary termination and deterministic replay. Malformed or overbudget orders still reject atomically.

This is a bounded ground-only event scheduler, not a final all-domain combat/movement system. Mixed ground/sea/air multi-hop batches, partial crossings spanning turns, dynamic detection during movement, unbounded friendly concentration, explicit temporal targeting and territorial transfer remain open. Same-time batch resolution currently reconstructs occupancy using the existing resolver; performance with many units and distinct arrival times is not yet benchmarked. No local compilation, full suite or merge. Owner review gate remains mandatory.
