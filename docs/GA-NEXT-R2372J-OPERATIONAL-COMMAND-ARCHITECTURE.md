# R237.2J — Operational Command Architecture (approved 2026-11-30)

Baseline #791 / 95ef8a5: four workflows, five checks successful. Windows Test 1 items 1–6 accepted by the user; manual Wood remains unaccepted because the existing Work targeting is confusing. Remaining Windows tests deferred until the new flow is available.

## Frozen design
- Permanent Unit and Context slots, identical bounds across selection/neutral states. Context displays terrain, Settlement/City, connection, logistics or productive infrastructure. No permanent geographic diagram or connection-picker button. Planet occupies the remaining vertical space, aspect-preserving; no false selection or stale content.
- Move retains map targeting; distinct cursor is a future enhancement. Cancel and Details retain existing semantics.
- Build opens one contextual planning window from selected worker(s). Reuse canonical geographic diagram and monetary/workforce controls; logistics corridors or Agriculture/Forestry/Mining (general). Preserve workerless funding only if existing administrative entry remains; no special new path. Selecting is read-only; explicit confirmation stages canonical orders, E closes.
- Work opens a separate window with logistics corridors and directly visible local crops, Wood and Stone. No accidental dependency on previously selected corridor. Clear work restores automatic local production. Retain all existing eligibility, authority and privacy.
- Esc closes the active window or cancels prepared Move, then clears selection slots, leaving them visible and keeping the column open in neutral state. No command deletion on Esc.
- No change to economic parameters, project timing, queue, replay, hash, map topology or mineral distribution. Minerals remain first priority following UI acceptance.

## Delivery sequence
J.1A native fixed-slot layout foundation and geographic surface extraction; J.1B activate new column atomically with viable window entry points (J.2 Build / J.3 Work); J.4 integration of selections, group actions, stamps and Esc; J.5 Windows acceptance. Splitting J.1 is an implementation sequencing decision, not a new product design. Until the cutover the existing production dock remains accessible and its previous CI contract remains mandatory.

## J.1A
GaOperationalColumnLayout implements native fixed Unit/Context hosts and elastic Planet host. Selection height 116 logical pixels, gap 6, planet minimum 112; initial calibration subject to Windows visual review. Hosts isolate minimum-size propagation and clip overflow; activation must validate real content fits without clipping actionable information. Existing diagram construction extracted to a single mountable surface, no duplicate event handlers. Native Godot smoke exercises 480/640/960px, neutral/single/group/terrain/connection/productive view switches, oversized content, planet fill, and state/queue/funding/camera invariants. This tests the component with representative controls, not yet the real integrated production cards. No runtime cutover, no local compile or merge. CI pending.
