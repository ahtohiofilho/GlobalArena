# MILITARY-19 — Persistent abstract embarkation and port supply

Base #1455: all four workflows successful at 5ae7c4b8f8c8b6aa17b8518a60413ffd40e485e0.

## Implemented native contract

Optional persistent embarkation extends the previous coastal policy, reusing the same move orders and physical topology. An active ground unit may launch onto an adjacent known ocean tile through its own commissioned surviving port on that crossing. No lake, frozen water, unknown tile, new scout observation or vessel purchase. The transport persists as the passenger's physical water position plus a launch land anchor and frozen launch capital. Subsequent turns permit one adjacent known ocean step, waiting at sea, or landing on adjacent known land, with natural shore permitted. The previous direct coastal shortcut remains available. Duration uses the existing port-quality function; later port damage does not retroactively change the launched transport's quality.

Occupancy uses the existing simultaneous resolver and atomic relocation boundary. Opposed maritime destinations are not admitted; naval interception is not simulated and maritime contacts do not resolve as ground combat. While embarked, a passenger cannot execute ground combat, attack ground infrastructure, or confer land control. Landing clears embarkation without restoring integrity, and normal land control resumes. The physical verifier reconstructs each maritime step and checks the exact embarkation metadata. No extra population, treasury debit or independent transport HP.

## Economic integration

The launch anchor is the existing terrestrial delivery point for the unit's ordinary demand while afloat. The administrative province remains that of launch until landing. Launch and ocean-to-ocean moves keep a single full basket at that anchor; landing splits demand between launch anchor and actual destination by the accepted travel duration, with exact conservation. Waiting has the ordinary maintenance/shortfall response. This is port-staged procurement, NOT a completed sea-supply route or a claim that cargo has been physically delivered to the vessel. There is no added sea-leg freight charge, fuel requirement, range limit, resupply rerouting, or port blockade response yet. Destruction of the launch port does not erase the anchor or stop procurement. These are explicit limitations before economic and naval balance, not a new transport law.

State hashing adds format 66 only when embarkation metadata exists, retaining prior encodings for other states. Hash includes launch port and capital. Ordinary integrity loss preserves the metadata. The policy digest distinguishes persistent mode; economic replay reconstructs all steps using the existing archive command layout.

## Verification and scope

Native coastal fixture includes launch, idle afloat, sailing, replay from an embarked close, return sail, natural landing, control and conserved demand, alongside previous direct coastal transfer. Pure tests check quality duration and metadata/monotone-loss invariants. Focused CI and cross-platform state hashes only. No local compile or merge.

Next integrate naval permanent units, detection and interception with a verified maritime supply/transport service. Remaining decisions: sea-leg costs, allowed access to other owners' ports, temporary vessels waiting after disembarkation, embarked discovery, multi-step movement and opposed landing. No extra permanent transport entity is introduced in this increment.
