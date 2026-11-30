# R238C.4 — Dispersed frontier labor

Baseline #805 3efedd32015984b72f738857ddead8cdae40f386.
R213 run 46527359900 passed normal demographic supply witnesses (9/9),
bounded trade, individual demand and births, and the 50-cycle stationary
profile with replay. Dispersed waves at cycles 51, 53, 55 moved 3, 2, 1
workers respectively, reaching seven sites at cycle 56. At cycle 57 the
test found no eligible adjacent expansion order. Historical reference
comparison and optimized build were not reached.

The QA planner requires one resident to remain at each site. A frontier
with only one resident is not an economic or routing failure. This
candidate distinguishes no geometric frontier (hard error) from a
frontier with no spare labor (real stationary close and retry). Births
must be committed and replayed; site counts must not change during the
wait and there must be no pending ground travel. No synthetic workers,
forced births, relocation, new movement rules, or seed changes. The
existing cycle-80 expansion horizon, seven move orders, eight occupied
sites, 201 workers at cycle 100, ten or more stationary closes, positive
dispersed trade, financial and cartographic checks remain mandatory.
Wait closes are recorded explicitly as part of the expansion phase.

Both managed builds must report the frontier completion witness. The
strict historical hash gate and candidate evidence policy from R238C.3
remain unchanged. The cause (singleton frontier versus geometric dead
end) is not proven by the previous logs; the new branch diagnoses it
explicitly. No runtime changes and no merge; CI pending.
