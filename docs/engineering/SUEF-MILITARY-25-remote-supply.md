# MILITARY-25 — Position-dependent remote supply

Base #1461 homologated at afb53552cd56822d08dae118d76a2af7b181c1c1: four successful workflows.

Optional remote supply derives bounded shortest-path distances from the accepted opening, grouped by owner, land anchor and air/sea mode. Sea delivery starts through any surviving own commissioned port at the recorded anchor and follows known unfrozen ocean tiles (no lakes). Hostile active surface warships with a surface target mask obstruct their occupied water tiles; detours are allowed. Submarine and aircraft interception are not modeled as supply blockades yet. Air delivery starts at surviving own aeronautical industry and traverses known adjacent physical tiles regardless of surface. No ownership or operational-access rules elsewhere are changed.

The provisional last-leg delivery fraction is floor(1e6 * 1e6 / (1e6 + hops * costPerHopMicro)); unavailable or beyond configured reach gives zero. Apply this factor only to the actual maintenance receipt at a remote unit's opening supply anchor. A landing destination's local share is not penalized. Newly embarked units begin remote adjustment next turn. Opening positions and surviving capital determine the entire cycle's last leg; damage or movement affects the next opening. No second integrity penalty, stockpile, separate market or fabricated purchase. Ordinary demand, market shares, civilian attribution and monetary debits remain unchanged. The factor represents effective delivered maintenance rather than a priced freight bill; undelivered goods are not rerouted or stored. No automatic rebasing, port substitution away from the recorded anchor, separate aircraft fuel or actual convoy simulation.

Policy identity includes explicit distance coefficients and bounded reach. No command or hash format change. Tests cover deterministic bounded detours, isolated routes, exact rational maintenance receipt adjustment, native sea/air delivery and replay. Native blockade between opposing fleets and destroyed-base scenarios remain untested end-to-end. Empty temporary transport persistence after landing remains a separate follow-up.

GA-CI-Base: afb53552cd56822d08dae118d76a2af7b181c1c1
GA-CI-Tests: GlobalArena.Tests.SuefMilitarySupplyTests,GlobalArena.Tests.SuefMilitaryCoastalTransportTests,GlobalArena.Tests.SuefMilitaryNativeCombatTests,GlobalArena.Tests.SuefMilitaryDetectionTests,GlobalArena.Tests.SuefAirCombatTests,GlobalArena.Tests.SuefSubmarineCombatTests,GlobalArena.Tests.SuefSurfaceNavalCombatTests
GA-CI-Godot: skip
GA-CI-Depth: skip
GA-CI-StateHash: run
GA-CI-Reason: Verify bounded supply delivery, receipt conservation and replay without viewer or full suite.
