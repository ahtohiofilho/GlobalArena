# LAB-06B — Activated construction project capital projection (2026-12-11)

Base #1061 / f232019dbaa87d24bc7beb8ffcc42f950c28bcd8: all three triggered workflows green; focused job 149779288849, 111/111, 66.3s tests, approximately 143s full focused job, 24 classes, zero extensive economic cases. Actual two crossing assets retained 175 capital in forward, reverse and loop footprints.

## Reuse existing contracts

Existing FoundationConstructionRuntimeState distinguishes funded money, completed work and IsActivated; FoundationConstructionWorkPolicy and FoundationConstructionProgress already define work requirements and unused residual effort. Existing FoundationInfrastructureCapitalResponse gives Cref/sqrt(s^2+I/K) using integer arithmetic. Do not introduce duplicate funding, work, activation, freight, or construction response functions.

Add a detached read-only diagnostic in Simulation: project the subtotal of activated project money by distinct physical edge IDs in the known footprint. Funded, partial and work-complete but unactivated projects contribute zero. Activated upgrades on a physical edge sum once per unique existing runtime project identity; route direction or repeated references do not duplicate capital. No mutation of treasury, worker state, projects or experimental stock. Use checked unsigned arithmetic consistent with existing project records. This is NOT total transport capital (preexisting/legacy investment may be outside construction projects), not an activation mechanism and not a replacement for authoritative transport runtime state. Caller must supply matching world snapshot and physical footprint; qualified topology IDs alone do not prove world provenance. Actual runtime binding and world identity remain to validate.

## Verification

Reuse the G48 regional crossing fixture. Construct synthetic successive existing runtime project records on actual edge IDs, using existing work quote and Apply; verify zero subtotal before activation including completed work, residual work, activated increments, pending exclusion, reverse and repeated footprint parity, uninitialized/invalid footprint rejection, unchanged detached ledger. Invoke existing capital response on explicit test vector (Cref=1,000,000, K=100, I=125 => 666666; no capital => 1,000,000). These are not calibrated geographic costs or actual funding/activation events. No duplicate monetary accounting or movement benefit. Next investigate actual physical transport cost/capacity binding and maritime distinctions without changing canonical funding rules.

## CI preflight

Only new isolated diagnostic type, existing LAB-04/05/06 test class and docs. No edits to canonical construction, response, economy, geometry, CI or Godot. No new world generation; expect 24-class floor plus genuine consumers, no extensive economic sweep. No full authorization trailer. Existing full integration and economic baseline gates remain. No local C# compilation; selected scope and runtime pending. Draft, no merge.
