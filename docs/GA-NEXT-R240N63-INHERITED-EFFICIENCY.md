# R240N.6.3 — Population-origin efficiency inheritance

User-approved direction: a newborn worker represents expansion of its source population, not an independent population with a reset productive condition. Inherit the selected origin's H from the economic close immediately preceding the birth (the same close in which the child is appended). Founders retain H=1. No averaging, floor, cap or new nutrition coefficient. The child's first own economic close replaces inherited H with its observed diet; no permanent H coupling.

## Evidence for the change

Base #894 HEAD 0317c5d: all 17 retrieved workflows green. Job 144299056930 / run 47119402366. Legacy neutral newborn bootstrap in the isolated recipient produced food 1817274 micro at close 9 and raised the three original workers' H sum to 2022093 micro, with no imports. Close 12: food 13625742 micro, original H sum 5015730. The fixed-census comparison stayed at zero. This is the historical behavior to preserve as a comparison, not the approved new behavior.

## Canonical contract

- Explicit genesis inheritance policy on the existing live efficiency QA configuration; historical opt-out paths retain v36/v37 behavior and tests.
- Canonical v38 hashes the policy and sorted inherited records (child, owner, actual selected origin, exact H). The observed ledger remains strictly the opening workforce of the previous close. Inherited entries are separate, last one economic cycle, and are replaced by observed rows at the child's first settlement.
- Atomic birth append creates the worker, empty queue and inherited efficiency from the settled origin. Missing/foreign origin, duplicate or conflicting evidence is rejected; no fallback H=1 after genesis when inheritance is enabled. Automatic/individual births use the actual selected origin for the existing technical worker template too. Origin association remains in the birth journal. No invented future attributes, permanent genealogy ledger or save migration.
- Birth timing, probability, waiting weights, natal node and existing automatic birth rules are unchanged. No inheritance of orders, work queue or waiting counter. Other historical birth modes without selected origins are not enabled for this live inheritance profile; purchased demography is not part of this gate.
- Independent production projection checks inherited H against the independently observed origin diet, not merely the live ledger. Godot smoke verifies parent/child alignment and exact H, and the 99-close gate requires all 99 inheritance telemetry rows for each live profile.
- Controlled replay gate repeats the isolated regional collapse from R240N62. It expects zero inheritance in the isolated region and above-one inheritance in the productive donor, no invented output/imports, first-own-diet replacement, and rejection of forged parent association. It preserves the prior comparison test. Those are hypotheses awaiting CI.

## Boundaries

No changes to the food formula, market clearing, fertility weights, mortality, capital or travel rules. No claim that births should continue at zero H; this is an independent future demographic-design decision. The live QA configuration now exercises inheritance, while legacy fixtures explicitly retain their previous default. No general save round-trip/migration or inheritance of unimplemented cultural/social attributes is certified. No local compilation or merge; CI pending.
