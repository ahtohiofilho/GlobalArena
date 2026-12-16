# MILITARY-21 — Submerged domain on the existing physical map

Base #1457: all four workflows successful at 93eee680710d7b43ea980417298aca1f18a023ef.

## Native contract

Optional submarine mode extends permanent naval deployment. A submarine is a naval-industry unit with the Submarine catalogue domain, acquired at a known commissioned shipyard with a surviving own launch port. Its real position is a known ocean tile; its land procurement anchor, launch capital and submerged identity persist through movement and integrity loss. Permanent naval movement uses catalogue Mobility. No additional unit attribute or independent world topology.

The surface and submerged bands share the same tiles but have independent occupancy and collision arbitration. A submarine can coexist with a surface ship or embarked passenger, including a hostile one, without automatic blocking or contact across bands. Surface capacity follows the prior configuration; submerged capacity is experimentally one active unit per tile. Same-band blocked hostile movements retain the existing contact resolver. A submarine cannot land or exercise land control.

A stationary submarine may engage a hostile surface target or another submarine if its target mask permits it. Surface units may engage submarines only when their target mask permits the Submarine domain. An embarked land unit remains an unarmed surface target. Existing simultaneous attack/protection damage and independent retaliation apply. Same-tile cross-band engagements are admissible; otherwise naval range remains a known adjacent ocean crossing. No automatic cross-band collision attack. No terrain protection bonus at sea.

## Determinism and economy

Existing move, purchase and engagement orders are replayed without a new command schema. Hash format 67 is used when submerged metadata is present, retaining earlier hash encodings for other states. The policy digest contains an optional submarine marker. The existing port-staged military demand remains provisional: it does not model the actual sea delivery cost, blockade or rerouting.

## Limits and verification

The initial model assumes a valid target is known for explicit engagement; the target-domain mask is a capability gate, not a detection system. Actual submarine concealment, detection, reconnaissance and visibility must be integrated before final gameplay balance. No dive/surface toggle, separate depth map, torpedo inventory, new weapon attribute or long-range naval attack. Submerged occupation is not a land territorial claim.

Tests: native submarine purchase at the same water tile as a surface ship, separate capacity, simultaneous joint navigation, port-staged demand and archive replay; pure cross-band collision, same-band blocking, same-tile attack admission, anti-submarine mask and simultaneous return fire. Native opposing submarine combat remains untested end-to-end; resolver-level coverage is included. Focused CI plus cross-platform hashes; no local compilation, full suite or merge.
