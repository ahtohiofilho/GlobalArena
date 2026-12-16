# MILITARY-22 — Air operations on the shared physical topology

Base #1458 homologated at d7a57fa51ba95b4752543a74fa199f482e012dbf: four successful workflows.

## Native contract

Optional air operations require the existing simultaneous movement and ranged combat contract. An Air catalogue profile uses commissioned surviving Aeronautics industry at a known land site. The unit is purchased at that site, which becomes its persistent procurement base; no separate airfield capital or fuel commodity is introduced. Air deployment, movement, and combat do not confer land control.

The air band admits one active aircraft per physical tile, independently of surface and submerged occupancy. The same deterministic resolver processes all three bands, with no collision contact between bands. Aircraft may move one adjacent known physical tile per turn over land or water, regardless of terrestrial barriers. Travel duration uses the existing Mobility contract; no extra movement attribute. The base anchor and administrative province remain unchanged during flight. Unknown territory is not revealed or admitted by flight.

Aircraft can engage air, land and surface naval targets only if their catalogue mask permits. Ground and surface naval units can engage aircraft if their masks permit. Embarked land units cannot fire, and submarine-air engagements are not yet admitted. Same-tile cross-band attacks or adjacent known tile attacks use the same simultaneous damage budget and directional retaliation. Terrain protection remains applicable to land targets but not airborne targets. No air attack on infrastructure, post-victory aerial advance, or automatic cross-band attack.

## Economy and replay

Ordinary unit demand is procured at the fixed land base throughout flight. There is no separate economic market; distance-dependent delivery, endurance, resupply, rebasing and airfield vulnerability remain unresolved. The air position is an abstract operational position, not a literal aircraft continuously airborne for years. Hash format 68 includes the base anchor and any maritime/submerged metadata; preceding formats remain unchanged for states without aircraft. Existing purchase, movement and engagement commands remain replayable under the matching policy identity.

## Verification and limits

Native coastal fixture adds aeronautics commissioning, rejected premature purchase, debit, air deployment, independent occupancy, flight over water, three-band coexistence and replay. Pure tests cover enemy overflight, same-band collision, anti-air masks, cross-band attack and simultaneous damage. No complete native opposing-air-force combat scenario yet. Air range and movement are currently limited to one adjacency per order; range greater than one and operational reach will be integrated later. One aircraft per tile and the industrial-site-as-base rule are provisional. Detection and exploration are explicitly the next integration stage. No local compilation, full suite or merge.
