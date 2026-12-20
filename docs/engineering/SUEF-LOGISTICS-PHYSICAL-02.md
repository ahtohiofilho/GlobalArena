# LOGISTICS-PHYSICAL-02 — Independent whole-unit transport load

Base #1566 exact head 4d84b4a86a210e49c8907291a466603f8ffe9282: all four workflow wrappers green, 16/16 focused tests; Godot/depth/hash explicitly skipped. The matched territorial forecast reproduced all four native sale lines and their goods, freight and tolls, four buyer checks. No further commodity calibration.

## One additional catalogue parameter

TransportLoadMicro is the whole-unit abstract payload, not the unit's own propulsion effort, combat strength, purchase cost, nautical draft or per-turn supply basket. One reference unit = 1,000,000 micro-cargo. It is invariant for a unit type when embarked; do not also charge the full payload as consumable supply every turn. Provisional differentiated loads:

| Type | Whole-unit load |
|---|---:|
| Infantry | 1 |
| Mounted | 2 |
| Artillery | 3 |
| Mechanized | 4 |
| Air defense | 3 |
| Surface warship | 8 |
| Escort | 5 |
| Submarine | 5 |
| Fighter | 2 |
| Reconnaissance | 1 |

These are relative game-unit hypotheses, not physical tonnes or final calibration. Different mobility is preserved (mechanized moves faster than infantry under equal travel resistance despite a heavier payload). All existing catalogue combat attributes, domain, needs, prices and industry requirements remain unchanged. Existing -DifferentiatedCargo startup flag activates both experimental physical load catalogues; without it, old neutral unit definitions are unchanged. Explicit positive load validated at policy construction; resolve actual runtime unit against its configured definition, never infer from sale price or LossWeight. Replay identity includes differentiated loads with a versioned marker, leaves neutral encoding unchanged.

The requested remote supply workload has a new policy-aware calculation in cargo-hop units (convert requested commodity goods, then multiply by hops). Legacy unit-cargo diagnostic stays for existing callers. Requested cargo is not delivered cargo or a monetary charge; existing maritime receipt accounting already converts actual goods. No airborne charge or new supply constraint.

## Validation and scope

Catalogue test compares all existing attributes and maintenance, validates positive load, deterministic policy identity and native sparse-world startup/replay. Cross-domain lifecycle fixture checks actual purchased units and stability across embarkation, without changing tactical resolution. Test converted requested cargo with non-unit commodity multiplier. Existing commodity settlement regression. Kernel-only; no Godot/depth/hash run needed. CI pending.

This increment establishes the parameter and authoritative lookup only: does not yet consume it in movement, crossing admission, freight or congestion, and does not add a unit transport service or change the existing temporary vessel. Next implement shared flow-dependent river crossing resistance, then capacity and transport load consumption; separate nautical compatibility from aggregate capacity. Avoid automatic movement penalty for heavier units or double charging supply. No merge.
