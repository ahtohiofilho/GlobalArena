# R237.2E — Owner-approved operational refinement

Baseline: PR #760 / ea78ed9, five triggered checks passed; visual direction accepted, not final manual acceptance.

## E.1 — Identity
Direct flag slot (60 × 36 logical px, full color surface with no inner border/padding/icon); separate civilization proper name, both access the canonical Civilization window. Future procedural flag replaces the placeholder only. Maintain header height budget, existing metrics and End Turn. Do not treat the English proper name as a color legend or a language/ethnic category.

## E.2 — Independent selections
An active actor slot above a geographic target slot. Preserve selected actor(s) while selecting tiles with left click, including during an armed action. No new command mechanics in this structural slice. Preserve privacy and canonical selection references; avoid inventing mutually exclusive state where coexistence is required.

## E.3 — Geographic connection targeting
Render actual selected tile and actual incident neighbors, with consistent orientation and distinguishable shared geographic connection regions, not merely abstract lines. Resolve regions to canonical physical edge and endpoint IDs. Clear hover, focused selection, legality and confirmation feedback. One infrastructure command, derive land/coastal/sea eligibility from edge rules. No invented graph or changes to topology.

## E.4 — Funding and project entry
Worker-first: arm infrastructure, select tile before or after arming, right-click the target connection region to open funding confirmation. Edge-first: select connection, create project, assign workers later. Editable amount and +1/+10/+100 increments, confirm/cancel. Confirm explicitly if no workers designated. Use existing authoritative funding and persistent order APIs; no mutation on cancel, no recalibration. Respect turn-close semantics.

## E.5 — Assignment
Support later assignment of workers, plan Ctrl multi-selection and overlapping card presentation. Validate exact gesture, batch queue and financing semantics against existing contracts before coding. No unapproved kernel changes.

## Gate
Manual Windows validation after each relevant milestone and integrated review before GA-Explorer. Keep CI and replay/hash/privacy/camera/command contracts; no merge without owner authorization.
